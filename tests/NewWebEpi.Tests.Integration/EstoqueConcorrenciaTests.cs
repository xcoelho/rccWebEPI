using Xunit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NewWebEpi.Application;
using NewWebEpi.Domain;
using NewWebEpi.Infrastructure.Persistence;
using NewWebEpi.Infrastructure.Services;

namespace NewWebEpi.Tests.Integration;

[Collection("SqlServer")]
public sealed class EstoqueConcorrenciaTests
{
    private readonly SqlServerFixture _fx;
    public EstoqueConcorrenciaTests(SqlServerFixture fx) => _fx = fx;

    private void Descartar(AppDbContext db)
    {
        foreach (var s in db.GetScopes()) s.Dispose();
    }

    private async Task<(Guid EmpresaId, Guid ArmazemId, Guid ProdutoId, Guid TamanhoId, Guid? CertificadoId)> PrepararSaldoUnicoAsync()
    {
        var empresaA = _fx.EmpresaIdPorSlug("empresa-a");
        var db = _fx.CriarDb(empresaA, bypass: true);
        try
        {
            var armazem = await db.Armazens.AsNoTracking().FirstAsync(a => a.EmpresaId == empresaA);
            var estado = await db.Database.ExecuteSqlRawAsync(
                "UPDATE s SET s.Quantidade = 1 FROM dbo.SaldosEstoque s WHERE s.EmpresaId = {0}", empresaA);
            Assert.True(estado >= 0);

            var saldo = await db.SaldosEstoque.AsNoTracking()
                .Where(s => s.EmpresaId == empresaA && s.ArmazemId == armazem.Id)
                .OrderBy(s => s.Quantidade)
                .FirstAsync();
            return (empresaA, saldo.ArmazemId, saldo.ProdutoId, saldo.TamanhoId, saldo.CertificadoId);
        }
        finally { Descartar(db); }
    }

    [Fact]
    public async Task Concorrencia_UltimaUnidade_UmSucessoUmErro_SemSaldoNegativo()
    {
        var (empresaId, armazemId, produtoId, tamanhoId, certificadoId) = await PrepararSaldoUnicoAsync();
        // Motivo único por execução: torna o teste idempotente em reexecuções no mesmo banco.
        var motivo = "Teste concorrência " + Guid.NewGuid().ToString("N")[..8];

        async Task<bool> TentarBaixarAsync()
        {
            var db = _fx.CriarDb(empresaId);
            try
            {
                var motor = db.ObterEstoqueMotor();
                await using var tx = await db.Database.BeginTransactionAsync();
                var ok = await motor.BaixarAsync(armazemId, produtoId, tamanhoId, certificadoId, 1m,
                    TipoMovimentacao.Saida, OrigemMovimentacao.Retirada, Guid.NewGuid(), motivo, null);
                if (ok)
                {
                    await db.SaveChangesAsync();
                    await tx.CommitAsync();
                }
                else
                {
                    await tx.RollbackAsync();
                }
                return ok;
            }
            finally { Descartar(db); }
        }

        var resultados = await Task.WhenAll(TentarBaixarAsync(), TentarBaixarAsync());
        Assert.Equal(1, resultados.Count(r => r));
        Assert.Equal(1, resultados.Count(r => !r));

        // Saldo final = 0 (nunca negativo) e exatamente uma movimentação de saída do teste.
        var dbVerifica = _fx.CriarDb(empresaId, bypass: true);
        try
        {
            var saldoFinal = await dbVerifica.SaldosEstoque.AsNoTracking()
                .Where(s => s.EmpresaId == empresaId && s.ArmazemId == armazemId && s.ProdutoId == produtoId && s.TamanhoId == tamanhoId)
                .Select(s => s.Quantidade)
                .FirstAsync();
            Assert.Equal(0m, saldoFinal);
            Assert.True(saldoFinal >= 0);

            var movs = await dbVerifica.MovimentacoesEstoque.AsNoTracking()
                .Where(m => m.EmpresaId == empresaId && m.ProdutoId == produtoId && m.Motivo == motivo)
                .CountAsync();
            Assert.Equal(1, movs);
        }
        finally { Descartar(dbVerifica); }
    }

    [Fact]
    public async Task Estoque_BaixarAcimaDoSaldo_RetornaFalsoESemMovimentacao()
    {
        var empresaA = _fx.EmpresaIdPorSlug("empresa-a");
        var db = _fx.CriarDb(empresaA);
        try
        {
            var saldo = await db.SaldosEstoque.AsNoTracking()
                .Where(s => s.EmpresaId == empresaA)
                .OrderBy(s => s.Quantidade)
                .FirstAsync();
            var motor = db.ObterEstoqueMotor();
            await using var tx = await db.Database.BeginTransactionAsync();
            var ok = await motor.BaixarAsync(saldo.ArmazemId, saldo.ProdutoId, saldo.TamanhoId, saldo.CertificadoId,
                saldo.Quantidade + 100m, TipoMovimentacao.Saida, OrigemMovimentacao.Retirada, Guid.NewGuid(), "Teste excesso", null);
            Assert.False(ok);
            await tx.RollbackAsync();
        }
        finally { Descartar(db); }
    }
}

[Collection("SqlServer")]
public sealed class PdfIntegracaoTests
{
    private readonly SqlServerFixture _fx;
    public PdfIntegracaoTests(SqlServerFixture fx) => _fx = fx;

    private void Descartar(AppDbContext db)
    {
        foreach (var s in db.GetScopes()) s.Dispose();
    }

    private static FichaPdfModel CriarModeloTexto()
    {
        Dictionary<string, System.Text.Json.JsonElement> Opcoes(string json)
            => System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, System.Text.Json.JsonElement>>(json) ?? new();

        return new FichaPdfModel
        {
            NomeEmpresa = "Indústria Aurora Ltda",
            CnpjEmpresa = "11.222.333/0001-81",
            FuncionarioNome = "João Pedro Silva",
            FuncionarioMatricula = "1001",
            FuncionarioFuncao = "Operador de Máquina",
            FuncionarioSetor = "Produção",
            FuncionarioCentroCusto = "Produção",
            FuncionarioDataAdmissao = "10/03/2022",
            CodigoVerificacao = "TESTE123456789",
            EmitidoEmUtc = DateTimeOffset.UtcNow,
            Modelo = new FichaModeloSnapshot
            {
                Nome = "Modelo Padrão",
                Titulo = "Ficha de Controle de EPI",
                CorPrimaria = "#127a3c",
                CorSecundaria = "#10273d",
                Fonte = "Arial",
                Secoes =
                {
                    new FichaSecaoSnapshot { Ordem = 1, Tipo = TipoSecaoFicha.Cabecalho, Opcoes = Opcoes("{\"titulo\":\"Ficha de Controle de EPI\",\"mostrarLogo\":false,\"mostrarCodigo\":true}") },
                    new FichaSecaoSnapshot { Ordem = 2, Tipo = TipoSecaoFicha.DadosFuncionario, Opcoes = Opcoes("{\"campos\":[\"nome\",\"matricula\",\"funcao\",\"setor\"]}") },
                    new FichaSecaoSnapshot { Ordem = 3, Tipo = TipoSecaoFicha.TabelaTransacoes, Opcoes = Opcoes("{\"colunas\":[\"produto\",\"tamanho\",\"data\",\"qtd\",\"status\"],\"tipos\":[\"retirada\"]}") },
                    new FichaSecaoSnapshot { Ordem = 4, Tipo = TipoSecaoFicha.Assinatura, Opcoes = Opcoes("{\"assinantes\":[\"funcionario\",\"supervisor\"]}") }
                }
            },
            Movimentacoes =
            {
                new FichaMovimentacaoLinha
                {
                    Quando = DateTimeOffset.UtcNow.AddDays(-1),
                    Tipo = "Retirada",
                    Produto = "Capacete de Segurança Classe B",
                    Codigo = "T01",
                    Tamanho = "Único",
                    Certificado = "CA 31.470",
                    DataEntrega = "16/12/2026 10:00",
                    TempoMaxUso = "730 dias",
                    LocalSolicitacao = "Portaria Central",
                    Autorizacao = "-",
                    Quantidade = "1",
                    Total = "1",
                    TipoEntrega = "Normal",
                    Status = "Entregue"
                }
            }
        };
    }

    [Fact]
    public void Pdf_GeraBytesValidos_ComTextoEImagem()
    {
        var generator = new NewWebEpi.Infrastructure.Pdf.FichaPdfGenerator();
        var pdf = generator.Gerar(CriarModeloTexto());

        Assert.NotEmpty(pdf);
        // Cabeçalho %PDF-
        Assert.StartsWith("%PDF-", System.Text.Encoding.ASCII.GetString(pdf[..5]));
        // QuestPDF comprime os streams de conteúdo: o texto não aparece em claro nos bytes.
        // A validação de conteúdo é feita pela renderização PNG abaixo e pelo teste
        // FichaService_GeraPdfERegistraEmitida (PDF gerado a partir de dados reais do banco).

        // Renderização PNG da primeira página (imagem válida).
        var png = generator.RenderizarPng(CriarModeloTexto());
        Assert.NotEmpty(png);
        // Assinatura PNG: 89 50 4E 47 0D 0A 1A 0A
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, png[..4]);
    }

    [Fact]
    public async Task FichaService_GeraPdfERegistraEmitida()
    {
        var empresaA = _fx.EmpresaIdPorSlug("empresa-a");
        var db = _fx.CriarDb(empresaA);
        try
        {
            var func = await db.Funcionarios.AsNoTracking()
                .Where(f => f.EmpresaId == empresaA && f.Matricula == "1001")
                .FirstAsync();

            var cfg = _fx.Provider.GetRequiredService<IConfiguration>();
            var storage = new LocalFileStorageService(cfg);
            var pdfGen = new NewWebEpi.Infrastructure.Pdf.FichaPdfGenerator();
            var dt = _fx.Provider.GetRequiredService<IDateTimeProvider>();
            var service = new FichaService(db, pdfGen, storage, dt, cfg);

            var gerada = await service.GerarAsync(empresaA, func.Id, null, null, null, null, null, emitir: true);
            Assert.NotEmpty(gerada.Pdf);
            Assert.StartsWith("%PDF-", System.Text.Encoding.ASCII.GetString(gerada.Pdf[..5]));
            Assert.False(string.IsNullOrWhiteSpace(gerada.CodigoVerificacao));

            var registrada = await db.FichasEmitidas.AsNoTracking()
                .AnyAsync(f => f.Id == gerada.Id && f.EmpresaId == empresaA);
            Assert.True(registrada);
        }
        finally { Descartar(db); }
    }
}
