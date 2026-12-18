using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NewWebEpi.Application;
using NewWebEpi.Domain;
using NewWebEpi.Infrastructure.Identity;
using NewWebEpi.Infrastructure.Persistence;
using NewWebEpi.Infrastructure.Services;
using NewWebEpi.Web.Services;
using Xunit;

namespace NewWebEpi.Tests.Integration;

[Collection("SqlServer")]
public sealed class AnaliseWebSonnetTests
{
    private readonly SqlServerFixture _fx;
    public AnaliseWebSonnetTests(SqlServerFixture fx) => _fx = fx;

    private (IServiceScope Scope, TesteCurrentUser User, AppDbContext Db) Abrir(Guid empresaId, string slug = "empresa-a")
    {
        var scope = _fx.CriarEscopo();
        var tenant = (TesteTenantContext)scope.ServiceProvider.GetRequiredService<ITenantContext>();
        tenant.DefinirEmpresa(empresaId, slug, slug, null);
        var user = (TesteCurrentUser)scope.ServiceProvider.GetRequiredService<ICurrentUser>();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return (scope, user, db);
    }

    [Fact]
    public async Task TempoUso_inclui_retirada_com_mais_de_6_meses_e_marca_vencido()
    {
        var empresaId = _fx.EmpresaIdPorSlug("empresa-a");
        using var scope = _fx.CriarEscopo();
        var tenant = (TesteTenantContext)scope.ServiceProvider.GetRequiredService<ITenantContext>();
        tenant.DefinirEmpresa(empresaId, "empresa-a", "Empresa A", null);
        var transacao = scope.ServiceProvider.GetRequiredService<ITransacaoService>();

        var total = await transacao.RecalcularTempoUsoAsync(empresaId);
        Assert.True(total > 0);

        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var snapshot = await db.TempoUsoEpiSnapshots.AsNoTracking()
            .Where(s => s.EmpresaId == empresaId && s.Funcionario!.Matricula == "1002" && s.Produto!.Nome.StartsWith("Óculos"))
            .Select(s => new { s.Status, s.UltimaRetiradaProdutoEmUtc })
            .FirstOrDefaultAsync();

        Assert.NotNull(snapshot);
        Assert.Equal(StatusUsoEpi.Vencido, snapshot!.Status);
        Assert.True(snapshot.UltimaRetiradaProdutoEmUtc < DateTimeOffset.UtcNow.AddMonths(-6));
    }

    [Fact]
    public async Task Troca_rejeita_funcionario_inativo()
    {
        var empresaId = _fx.EmpresaIdPorSlug("empresa-a");
        var (scope, user, db) = Abrir(empresaId);
        using var _ = scope;
        user.Id = await db.Users.Where(u => u.EmpresaId == empresaId && u.TipoEscopo == TipoEscopoUsuario.Empresa).Select(u => u.Id).FirstAsync();

        var func = await db.Funcionarios.AsNoTracking().FirstAsync(f => f.EmpresaId == empresaId && f.Matricula == "1006");
        Assert.Equal(SituacaoFuncionario.Inativo, func.Situacao);
        var botina = await db.Produtos.AsNoTracking().Include(p => p.Tamanhos).FirstAsync(p => p.EmpresaId == empresaId && p.Nome.StartsWith("Botina"));
        var t41 = botina.Tamanhos.First(t => t.Nome == "41").Id;
        var t42 = botina.Tamanhos.First(t => t.Nome == "42").Id;
        var armazem = await db.Armazens.AsNoTracking().FirstAsync(a => a.EmpresaId == empresaId);

        var transacao = scope.ServiceProvider.GetRequiredService<ITransacaoService>();
        var input = new TrocaInput
        {
            FuncionarioId = func.Id, ArmazemId = armazem.Id,
            Itens = { new TrocaItemInput { ProdutoDevolvidoId = botina.Id, TamanhoDevolvidoId = t41, ProdutoNovoId = botina.Id, TamanhoNovoId = t42, Quantidade = 1 } }
        };
        var resultado = await transacao.RegistrarTrocaAsync(input);

        Assert.False(resultado.Ok);
        Assert.Contains("inativo", resultado.Mensagem ?? "", StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task R07_agregado_por_produto_tamanho_e_idempotencia_de_retirada()
    {
        var empresaId = _fx.EmpresaIdPorSlug("empresa-b");
        var (scope, user, db) = Abrir(empresaId, "empresa-b");
        using var _ = scope;
        var adminId = await db.Users.Where(u => u.EmpresaId == empresaId && u.TipoEscopo == TipoEscopoUsuario.Empresa).Select(u => u.Id).FirstAsync();
        user.Id = adminId; user.Nome = "Admin Teste";

        var sufixo = Guid.NewGuid().ToString("N")[..8];
        var setorId = await db.Setores.Where(s => s.EmpresaId == empresaId).Select(s => s.Id).FirstAsync();
        var armazem = new Armazem { EmpresaId = empresaId, Nome = $"Armazém {sufixo}", Tipo = TipoArmazem.Estoque };
        db.Armazens.Add(armazem);
        var produto = new Produto { EmpresaId = empresaId, Nome = $"EPI {sufixo}", TempoMaximoUsoDias = 30, PermiteDevolucao = true, EstoqueMinimo = 1, Ativo = true };
        var tamanho = new ProdutoTamanho { EmpresaId = empresaId, ProdutoId = produto.Id, Nome = "Único", Codigo = "U1" };
        var certificado = new ProdutoCertificado { EmpresaId = empresaId, ProdutoId = produto.Id, Nome = "CA", Numero = $"CA {sufixo}" };
        produto.Tamanhos.Add(tamanho);
        produto.Certificados.Add(certificado);
        db.Produtos.Add(produto);
        var grupo = new Grupo { EmpresaId = empresaId, Nome = $"Grupo {sufixo}" };
        grupo.Produtos.Add(new GrupoProduto { EmpresaId = empresaId, GrupoId = grupo.Id, ProdutoId = produto.Id, Quantidade = 1, PeriodoDias = 30 });
        db.Grupos.Add(grupo);
        var func = new Funcionario { EmpresaId = empresaId, Nome = $"Func {sufixo}", Matricula = $"M{sufixo}", Situacao = SituacaoFuncionario.Ativo, SetorId = setorId, GrupoId = grupo.Id };
        db.Funcionarios.Add(func);
        await db.SaveChangesAsync();

        db.SaldosEstoque.Add(new SaldoEstoque
        {
            EmpresaId = empresaId, ArmazemId = armazem.Id, ProdutoId = produto.Id, TamanhoId = tamanho.Id, CertificadoId = certificado.Id, Quantidade = 10
        });
        await db.SaveChangesAsync();

        var transacao = scope.ServiceProvider.GetRequiredService<ITransacaoService>();
        RetiradaInput Montar() => new()
        {
            FuncionarioId = func.Id, ArmazemId = armazem.Id,
            Itens = { new RetiradaItemInput { ProdutoId = produto.Id, TamanhoId = tamanho.Id, CertificadoId = certificado.Id, Quantidade = 1 } }
        };

        var r1 = await transacao.RegistrarRetiradaAsync(Montar());
        var r2 = await transacao.RegistrarRetiradaAsync(Montar());
        Assert.True(r1.Ok, r1.Mensagem);
        Assert.True(r2.Ok, r2.Mensagem);

        var item1 = await db.RetiradaItens.AsNoTracking().FirstAsync(i => i.EmpresaId == empresaId && i.RetiradaId == r1.Id!.Value);
        var item2 = await db.RetiradaItens.AsNoTracking().FirstAsync(i => i.EmpresaId == empresaId && i.RetiradaId == r2.Id!.Value);

        // Devolve a SEGUNDA retirada; a primeira continua disponível (antes o filtro por item dava 0).
        var devSegunda = await transacao.RegistrarDevolucaoAsync(new DevolucaoInput
        {
            FuncionarioId = func.Id, ArmazemId = armazem.Id,
            Itens = { new DevolucaoItemInput { RetiradaItemId = item2.Id, ProdutoId = produto.Id, TamanhoId = tamanho.Id, CertificadoId = certificado.Id, Quantidade = 1 } }
        });
        Assert.True(devSegunda.Ok, devSegunda.Mensagem);

        var devPrimeira = await transacao.RegistrarDevolucaoAsync(new DevolucaoInput
        {
            FuncionarioId = func.Id, ArmazemId = armazem.Id,
            Itens = { new DevolucaoItemInput { RetiradaItemId = item1.Id, ProdutoId = produto.Id, TamanhoId = tamanho.Id, CertificadoId = certificado.Id, Quantidade = 1 } }
        });
        Assert.True(devPrimeira.Ok, devPrimeira.Mensagem);

        var devExcedente = await transacao.RegistrarDevolucaoAsync(new DevolucaoInput
        {
            FuncionarioId = func.Id, ArmazemId = armazem.Id,
            Itens = { new DevolucaoItemInput { RetiradaItemId = item1.Id, ProdutoId = produto.Id, TamanhoId = tamanho.Id, CertificadoId = certificado.Id, Quantidade = 1 } }
        });
        Assert.False(devExcedente.Ok);
        Assert.Contains("R07", devExcedente.Mensagem ?? "");

        var chave = Guid.NewGuid();
        var comChave = Montar();
        comChave.ChaveIdempotencia = chave;
        var a = await transacao.RegistrarRetiradaAsync(comChave);
        var b = await transacao.RegistrarRetiradaAsync(comChave);
        Assert.True(a.Ok, a.Mensagem);
        Assert.True(b.Ok, b.Mensagem);
        Assert.Equal(a.Id, b.Id);
        var retiradasComChave = await db.Retiradas.AsNoTracking().CountAsync(x => x.EmpresaId == empresaId && x.ChaveIdempotencia == chave);
        Assert.Equal(1, retiradasComChave);
    }

    [Fact]
    public async Task Permissoes_leem_nivel_atual_no_banco_e_nao_o_claim_do_cookie()
    {
        var empresaId = _fx.EmpresaIdPorSlug("empresa-b");
        var (scope, user, db) = Abrir(empresaId, "empresa-b");
        using var _ = scope;
        var sufixo = Guid.NewGuid().ToString("N")[..8];

        var nivelA = new NivelAcesso { EmpresaId = empresaId, Nome = $"Nivel A {sufixo}", TodosSetores = true };
        nivelA.Permissoes.Add(new NivelAcessoPermissao { EmpresaId = empresaId, NivelAcessoId = nivelA.Id, Entidade = "produtos", Visualizar = true, Editar = true });
        var nivelB = new NivelAcesso { EmpresaId = empresaId, Nome = $"Nivel B {sufixo}", TodosSetores = true };
        nivelB.Permissoes.Add(new NivelAcessoPermissao { EmpresaId = empresaId, NivelAcessoId = nivelB.Id, Entidade = "produtos", Visualizar = true, Editar = false });
        db.NiveisAcesso.AddRange(nivelA, nivelB);
        var usuario = new ApplicationUser
        {
            Id = Guid.CreateVersion7(), EmpresaId = empresaId, UserName = $"u{sufixo}", Email = $"u{sufixo}@local",
            NomeExibicao = "Usuário Teste", TipoEscopo = TipoEscopoUsuario.Empresa, NivelAcessoId = nivelA.Id, Ativo = true
        };
        db.Users.Add(usuario);
        await db.SaveChangesAsync();

        // Simula o navegador: cookie antigo ainda tem nivelA; o banco passa a ter nivelB.
        user.Id = usuario.Id;
        user.NivelAcessoId = nivelA.Id;
        var permComClaimAntigo = new PermissionService(db, user, new HttpContextAccessor());
        Assert.True(await permComClaimAntigo.PodeEditarAsync("produtos"));

        usuario.NivelAcessoId = nivelB.Id;
        await db.SaveChangesAsync();

        var permAposMudanca = new PermissionService(db, user, new HttpContextAccessor());
        Assert.True(await permAposMudanca.PodeVerAsync("produtos"));
        Assert.False(await permAposMudanca.PodeEditarAsync("produtos"));
    }

    [Fact]
    public async Task Purga_de_auditoria_exige_flag_de_sessao_e_remove_somente_o_alvo()
    {
        var empresaId = _fx.EmpresaIdPorSlug("empresa-b");
        var (scope, _, db) = Abrir(empresaId, "empresa-b");
        using var _ = scope;

        var antigo = new AuditLog
        {
            EmpresaId = empresaId, UsuarioNome = "Teste", Acao = "PurgaTeste", Entidade = "Teste",
            CriadoEmUtc = DateTimeOffset.UtcNow.AddDays(-10)
        };
        db.AuditLogs.Add(antigo);
        await db.SaveChangesAsync();

        await using var tx = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync("EXEC sp_set_session_context @key=N'PermitirPurgaAuditoria', @value=1, @read_only=0");
        var removidos = await db.AuditLogs.Where(a => a.Id == antigo.Id).ExecuteDeleteAsync();
        await db.Database.ExecuteSqlRawAsync("EXEC sp_set_session_context @key=N'PermitirPurgaAuditoria', @value=0, @read_only=0");
        await tx.CommitAsync();

        Assert.Equal(1, removidos);
        Assert.False(await db.AuditLogs.AsNoTracking().AnyAsync(a => a.Id == antigo.Id));
    }
}
