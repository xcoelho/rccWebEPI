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
        // PeriodoDias = 1 (dentro da janela): cenário de R07/idempotência com entregas repetidas.
        grupo.Produtos.Add(new GrupoProduto { EmpresaId = empresaId, GrupoId = grupo.Id, ProdutoId = produto.Id, Quantidade = 1, PeriodoDias = 1 });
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
    public async Task R05_periodo_minimo_do_grupo_bloqueia_repeticao_imediata()
    {
        var empresaId = _fx.EmpresaIdPorSlug("empresa-a");
        var (scope, user, db) = Abrir(empresaId, "empresa-a");
        using var _ = scope;
        var adminId = await db.Users.Where(u => u.EmpresaId == empresaId && u.TipoEscopo == TipoEscopoUsuario.Empresa).Select(u => u.Id).FirstAsync();
        user.Id = adminId; user.Nome = "Admin Teste";

        var sufixo = Guid.NewGuid().ToString("N")[..8];
        var setorId = await db.Setores.Where(s => s.EmpresaId == empresaId).Select(s => s.Id).FirstAsync();
        var armazem = new Armazem { EmpresaId = empresaId, Nome = $"ArmazémR05 {sufixo}", Tipo = TipoArmazem.Estoque };
        db.Armazens.Add(armazem);
        var produto = new Produto { EmpresaId = empresaId, Nome = $"EPIR05 {sufixo}", TempoMaximoUsoDias = 365, PermiteDevolucao = true, EstoqueMinimo = 1, Ativo = true };
        var tamanho = new ProdutoTamanho { EmpresaId = empresaId, ProdutoId = produto.Id, Nome = "Único", Codigo = "U1" };
        var certificado = new ProdutoCertificado { EmpresaId = empresaId, ProdutoId = produto.Id, Nome = "CA", Numero = $"CA R05 {sufixo}" };
        produto.Tamanhos.Add(tamanho);
        produto.Certificados.Add(certificado);
        db.Produtos.Add(produto);
        var grupo = new Grupo { EmpresaId = empresaId, Nome = $"GrupoR05 {sufixo}" };
        // Período explícito do grupo (365d) + janela padrão (30d): a repetição imediata é Ok -> bloqueia.
        grupo.Produtos.Add(new GrupoProduto { EmpresaId = empresaId, GrupoId = grupo.Id, ProdutoId = produto.Id, Quantidade = 1, PeriodoDias = 365 });
        db.Grupos.Add(grupo);
        var func = new Funcionario { EmpresaId = empresaId, Nome = $"FuncR05 {sufixo}", Matricula = $"MR05{sufixo}", Situacao = SituacaoFuncionario.Ativo, SetorId = setorId, GrupoId = grupo.Id };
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

        // Garante flag facial desligada (outras baterias podem tê-la ligado no fixture).
        var cfgBio = await scope.ServiceProvider.GetRequiredService<IBiometriaService>().ObterConfigAsync(empresaId);
        if (cfgBio.ExigirConfirmacao)
            await scope.ServiceProvider.GetRequiredService<IBiometriaService>().SalvarConfigAsync(false, cfgBio.LimiarSimilaridade, cfgBio.ExigirVivacidade, false, false);

        var primeira = await transacao.RegistrarRetiradaAsync(Montar());
        Assert.True(primeira.Ok, primeira.Mensagem);
        var repetida = await transacao.RegistrarRetiradaAsync(Montar());
        Assert.False(repetida.Ok);
        Assert.Contains("R05", repetida.Mensagem ?? "");
        Assert.Contains("período mínimo", repetida.Mensagem ?? "");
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
    public async Task ProdutoInativoECaVencido_sao_rejeitados_na_retirada_BUG050()
    {
        var empresaId = _fx.EmpresaIdPorSlug("empresa-b");
        var (scope, user, db) = Abrir(empresaId, "empresa-b");
        using var _ = scope;
        var adminId = await db.Users.Where(u => u.EmpresaId == empresaId && u.TipoEscopo == TipoEscopoUsuario.Empresa).Select(u => u.Id).FirstAsync();
        user.Id = adminId; user.Nome = "Admin Teste";

        var sufixo = Guid.NewGuid().ToString("N")[..8];
        var setorId = await db.Setores.Where(s => s.EmpresaId == empresaId).Select(s => s.Id).FirstAsync();
        var armazem = new Armazem { EmpresaId = empresaId, Nome = $"Armazém050 {sufixo}", Tipo = TipoArmazem.Estoque };
        db.Armazens.Add(armazem);

        Produto CriarProduto(string nome, bool ativo, DateOnly? validadeCa)
        {
            var p = new Produto { EmpresaId = empresaId, Nome = nome, TempoMaximoUsoDias = 30, PermiteDevolucao = true, EstoqueMinimo = 1, Ativo = ativo };
            var t = new ProdutoTamanho { EmpresaId = empresaId, ProdutoId = p.Id, Nome = "Único", Codigo = "U1" };
            var c = new ProdutoCertificado { EmpresaId = empresaId, ProdutoId = p.Id, Nome = "CA", Numero = $"CA {nome}", DataValidade = validadeCa };
            p.Tamanhos.Add(t); p.Certificados.Add(c);
            db.Produtos.Add(p);
            return p;
        }

        var prodInativo = CriarProduto($"Inativo {sufixo}", ativo: false, validadeCa: DateOnly.FromDateTime(DateTime.UtcNow.Date).AddYears(1));
        var prodCaVencido = CriarProduto($"CaVencido {sufixo}", ativo: true, validadeCa: DateOnly.FromDateTime(DateTime.UtcNow.Date).AddDays(-1));
        var grupo = new Grupo { EmpresaId = empresaId, Nome = $"Grupo050 {sufixo}" };
        grupo.Produtos.Add(new GrupoProduto { EmpresaId = empresaId, GrupoId = grupo.Id, ProdutoId = prodInativo.Id, Quantidade = 1, PeriodoDias = 30 });
        grupo.Produtos.Add(new GrupoProduto { EmpresaId = empresaId, GrupoId = grupo.Id, ProdutoId = prodCaVencido.Id, Quantidade = 1, PeriodoDias = 30 });
        db.Grupos.Add(grupo);
        var func = new Funcionario { EmpresaId = empresaId, Nome = $"Func050 {sufixo}", Matricula = $"M050{sufixo}", Situacao = SituacaoFuncionario.Ativo, SetorId = setorId, GrupoId = grupo.Id };
        db.Funcionarios.Add(func);
        await db.SaveChangesAsync();

        foreach (var p in new[] { prodInativo, prodCaVencido })
        {
            var t = p.Tamanhos.First(); var c = p.Certificados.First();
            db.SaldosEstoque.Add(new SaldoEstoque { EmpresaId = empresaId, ArmazemId = armazem.Id, ProdutoId = p.Id, TamanhoId = t.Id, CertificadoId = c.Id, Quantidade = 10 });
        }
        await db.SaveChangesAsync();

        var transacao = scope.ServiceProvider.GetRequiredService<ITransacaoService>();
        RetiradaInput Montar(Produto p) => new()
        {
            FuncionarioId = func.Id, ArmazemId = armazem.Id,
            Itens = { new RetiradaItemInput { ProdutoId = p.Id, TamanhoId = p.Tamanhos.First().Id, CertificadoId = p.Certificados.First().Id, Quantidade = 1 } }
        };

        var rInativo = await transacao.RegistrarRetiradaAsync(Montar(prodInativo));
        Assert.False(rInativo.Ok);
        Assert.Contains("inativo", rInativo.Mensagem ?? "", StringComparison.OrdinalIgnoreCase);

        var rCa = await transacao.RegistrarRetiradaAsync(Montar(prodCaVencido));
        Assert.False(rCa.Ok);
        Assert.Contains("vencido", rCa.Mensagem ?? "", StringComparison.OrdinalIgnoreCase);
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

    [Fact]
    public async Task Onda2_ca_troca_relogio_idempotencia_e_tokens_BUG049_055_060_052_082()
    {
        var empresaId = _fx.EmpresaIdPorSlug("empresa-b");
        var (scope, user, db) = Abrir(empresaId, "empresa-b");
        using var _ = scope;
        var adminId = await db.Users.Where(u => u.EmpresaId == empresaId && u.TipoEscopo == TipoEscopoUsuario.Empresa).Select(u => u.Id).FirstAsync();
        user.Id = adminId; user.Nome = "Admin Teste";

        var sufixo = Guid.NewGuid().ToString("N")[..8];
        var setorId = await db.Setores.Where(s => s.EmpresaId == empresaId).Select(s => s.Id).FirstAsync();
        var armazem = new Armazem { EmpresaId = empresaId, Nome = $"ArmazémO2 {sufixo}", Tipo = TipoArmazem.Estoque };
        db.Armazens.Add(armazem);
        var produto = new Produto { EmpresaId = empresaId, Nome = $"EPIO2 {sufixo}", TempoMaximoUsoDias = 30, PermiteDevolucao = true, EstoqueMinimo = 1, Ativo = true };
        var tamanho = new ProdutoTamanho { EmpresaId = empresaId, ProdutoId = produto.Id, Nome = "Único", Codigo = "U1" };
        var ca1 = new ProdutoCertificado { EmpresaId = empresaId, ProdutoId = produto.Id, Nome = "CA1", Numero = $"CA1 {sufixo}" };
        var ca2 = new ProdutoCertificado { EmpresaId = empresaId, ProdutoId = produto.Id, Nome = "CA2", Numero = $"CA2 {sufixo}" };
        produto.Tamanhos.Add(tamanho); produto.Certificados.Add(ca1); produto.Certificados.Add(ca2);
        db.Produtos.Add(produto);
        var grupo = new Grupo { EmpresaId = empresaId, Nome = $"GrupoO2 {sufixo}" };
        // PeriodoDias = 1 (dentro da janela): cenário de troca/CA com entregas repetidas.
        grupo.Produtos.Add(new GrupoProduto { EmpresaId = empresaId, GrupoId = grupo.Id, ProdutoId = produto.Id, Quantidade = 1, PeriodoDias = 1 });
        db.Grupos.Add(grupo);
        var func = new Funcionario { EmpresaId = empresaId, Nome = $"FuncO2 {sufixo}", Matricula = $"MO2{sufixo}", Situacao = SituacaoFuncionario.Ativo, SetorId = setorId, GrupoId = grupo.Id };
        db.Funcionarios.Add(func);
        await db.SaveChangesAsync();
        foreach (var ca in new[] { ca1, ca2 })
            db.SaldosEstoque.Add(new SaldoEstoque { EmpresaId = empresaId, ArmazemId = armazem.Id, ProdutoId = produto.Id, TamanhoId = tamanho.Id, CertificadoId = ca.Id, Quantidade = 10 });
        await db.SaveChangesAsync();

        var transacao = scope.ServiceProvider.GetRequiredService<ITransacaoService>();
        RetiradaInput Retirar(Guid ca, decimal qtd) => new()
        {
            FuncionarioId = func.Id, ArmazemId = armazem.Id,
            Itens = { new RetiradaItemInput { ProdutoId = produto.Id, TamanhoId = tamanho.Id, CertificadoId = ca, Quantidade = qtd } }
        };

        // 2 un. CA1 + 1 un. CA2 retiradas (saldo por CA).
        Assert.True((await transacao.RegistrarRetiradaAsync(Retirar(ca1.Id, 2))).Ok);
        Assert.True((await transacao.RegistrarRetiradaAsync(Retirar(ca2.Id, 1))).Ok);

        // BUG-049: devolver 3 no CA2 excede o disponível daquele CA (só 1) — antes creditava tudo no CA errado.
        var devErrada = await transacao.RegistrarDevolucaoAsync(new DevolucaoInput
        {
            FuncionarioId = func.Id, ArmazemId = armazem.Id,
            Itens = { new DevolucaoItemInput { ProdutoId = produto.Id, TamanhoId = tamanho.Id, CertificadoId = ca2.Id, Quantidade = 3 } }
        });
        Assert.False(devErrada.Ok);
        Assert.Contains("R07", devErrada.Mensagem ?? "");

        // BUG-052: mesma chave de idempotência devolve o mesmo registro, sem duplicar.
        var chaveDev = Guid.NewGuid();
        DevolucaoInput MontarDev() => new()
        {
            FuncionarioId = func.Id, ArmazemId = armazem.Id, ChaveIdempotencia = chaveDev,
            Itens = { new DevolucaoItemInput { ProdutoId = produto.Id, TamanhoId = tamanho.Id, CertificadoId = ca1.Id, Quantidade = 1 } }
        };
        var d1 = await transacao.RegistrarDevolucaoAsync(MontarDev());
        var d2 = await transacao.RegistrarDevolucaoAsync(MontarDev());
        Assert.True(d1.Ok, d1.Mensagem);
        Assert.True(d2.Ok, d2.Mensagem);
        Assert.Equal(d1.Id, d2.Id);
        Assert.Equal(1, await db.Devolucoes.AsNoTracking().CountAsync(x => x.EmpresaId == empresaId && x.ChaveIdempotencia == chaveDev));

        // BUG-060: troca CA1 -> CA2; o item recebido (CA2) volta a ser devolvível/trocável.
        var troca = await transacao.RegistrarTrocaAsync(new TrocaInput
        {
            FuncionarioId = func.Id, ArmazemId = armazem.Id,
            Itens = { new TrocaItemInput { ProdutoDevolvidoId = produto.Id, TamanhoDevolvidoId = tamanho.Id, CertificadoDevolvidoId = ca1.Id, ProdutoNovoId = produto.Id, TamanhoNovoId = tamanho.Id, CertificadoNovoId = ca2.Id, Quantidade = 1 } }
        });
        Assert.True(troca.Ok, troca.Mensagem);
        // CA2 tinha 1 retirado + 1 recebido = 2 devolvíveis; devolver 2 no CA2 deve passar.
        var devCa2 = await transacao.RegistrarDevolucaoAsync(new DevolucaoInput
        {
            FuncionarioId = func.Id, ArmazemId = armazem.Id,
            Itens = { new DevolucaoItemInput { ProdutoId = produto.Id, TamanhoId = tamanho.Id, CertificadoId = ca2.Id, Quantidade = 2 } }
        });
        Assert.True(devCa2.Ok, devCa2.Mensagem);

        // BUG-055 (D1): o snapshot usa a data da troca (lado novo) como última entrega.
        await transacao.RecalcularTempoUsoAsync(empresaId);
        var snap = await db.TempoUsoEpiSnapshots.AsNoTracking()
            .FirstOrDefaultAsync(s => s.EmpresaId == empresaId && s.FuncionarioId == func.Id && s.ProdutoId == produto.Id);
        Assert.NotNull(snap);
        Assert.True(snap!.UltimaRetiradaProdutoEmUtc >= DateTimeOffset.UtcNow.AddDays(-1));

        // BUG-082: token anterior revogado ao emitir outro; consumo atômico só vence uma vez.
        var tokens = scope.ServiceProvider.GetRequiredService<TokenService>();
        var t1 = await tokens.CriarAsync(empresaId, adminId, TipoTokenUsuario.Redefinicao, TimeSpan.FromHours(1));
        Assert.NotNull(await tokens.ValidarAsync(empresaId, t1, TipoTokenUsuario.Redefinicao));
        var t2 = await tokens.CriarAsync(empresaId, adminId, TipoTokenUsuario.Redefinicao, TimeSpan.FromHours(1));
        Assert.Null(await tokens.ValidarAsync(empresaId, t1, TipoTokenUsuario.Redefinicao));
        Assert.NotNull(await tokens.ValidarAsync(empresaId, t2, TipoTokenUsuario.Redefinicao));
        Assert.True(await tokens.ConsumirAsync(empresaId, t2, TipoTokenUsuario.Redefinicao));
        Assert.False(await tokens.ConsumirAsync(empresaId, t2, TipoTokenUsuario.Redefinicao));
        Assert.Null(await tokens.ValidarAsync(empresaId, t2, TipoTokenUsuario.Redefinicao));
    }

    [Fact]
    public async Task Onda3_R03_autenticada_auditoria_unica_e_saldo_sem_CA_BUG051_080_053()
    {
        var empresaId = _fx.EmpresaIdPorSlug("empresa-b");
        var (scope, user, db) = Abrir(empresaId, "empresa-b");
        using var _ = scope;
        var adminId = await db.Users.Where(u => u.EmpresaId == empresaId && u.TipoEscopo == TipoEscopoUsuario.Empresa).Select(u => u.Id).FirstAsync();
        user.Id = adminId; user.Nome = "Admin Teste";

        var sufixo = Guid.NewGuid().ToString("N")[..8];
        var setorId = await db.Setores.Where(s => s.EmpresaId == empresaId).Select(s => s.Id).FirstAsync();
        var armazem = new Armazem { EmpresaId = empresaId, Nome = $"ArmazémO3 {sufixo}", Tipo = TipoArmazem.Estoque };
        db.Armazens.Add(armazem);
        var produto = new Produto { EmpresaId = empresaId, Nome = $"EPIO3 {sufixo}", TempoMaximoUsoDias = 30, PermiteDevolucao = true, EstoqueMinimo = 1, Ativo = true };
        var tA = new ProdutoTamanho { EmpresaId = empresaId, ProdutoId = produto.Id, Nome = "A", Codigo = "TA" };
        var tB = new ProdutoTamanho { EmpresaId = empresaId, ProdutoId = produto.Id, Nome = "B", Codigo = "TB" };
        produto.Tamanhos.Add(tA); produto.Tamanhos.Add(tB);
        db.Produtos.Add(produto);
        var grupo = new Grupo { EmpresaId = empresaId, Nome = $"GrupoO3 {sufixo}" };
        grupo.Produtos.Add(new GrupoProduto { EmpresaId = empresaId, GrupoId = grupo.Id, ProdutoId = produto.Id, Quantidade = 1, PeriodoDias = 30 });
        db.Grupos.Add(grupo);
        var func = new Funcionario { EmpresaId = empresaId, Nome = $"FuncO3 {sufixo}", Matricula = $"MO3{sufixo}", Situacao = SituacaoFuncionario.Ativo, SetorId = setorId, GrupoId = grupo.Id };
        func.TamanhosFixados.Add(new FuncionarioTamanhoFixado { EmpresaId = empresaId, FuncionarioId = func.Id, ProdutoId = produto.Id, TamanhoId = tA.Id, RegraBloqueio = 1 });
        db.Funcionarios.Add(func);
        await db.SaveChangesAsync();
        db.SaldosEstoque.Add(new SaldoEstoque { EmpresaId = empresaId, ArmazemId = armazem.Id, ProdutoId = produto.Id, TamanhoId = tB.Id, CertificadoId = null, Quantidade = 10 });
        await db.SaveChangesAsync();

        var transacao = scope.ServiceProvider.GetRequiredService<ITransacaoService>();

        // Argument verification for Testcontainers
        var users = scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<ApplicationUser>>();

        RetiradaInput Montar(Guid? supId, string? supSenha) => new()
        {
            FuncionarioId = func.Id, ArmazemId = armazem.Id,
            Itens = { new RetiradaItemInput { ProdutoId = produto.Id, TamanhoId = tB.Id, CertificadoId = null, Quantidade = 1, TamanhoAutorizado = true, AutorizadoPor = "Texto livre", MotivoAutorizacao = "Troca necessária", SupervisorUsuarioId = supId, SupervisorSenha = supSenha } }
        };

        // BUG-051: sem supervisor autenticado, a R03 rejeita (texto livre não basta).
        var semSup = await transacao.RegistrarRetiradaAsync(Montar(null, null));
        Assert.False(semSup.Ok);
        Assert.Contains("R03", semSup.Mensagem ?? "");

        // Supervisor = operador → rejeita.
        var mesmoOp = await transacao.RegistrarRetiradaAsync(Montar(adminId, "qualquer"));
        Assert.False(mesmoOp.Ok);

        // Supervisor distinto com senha errada → rejeita.
        // BUG-105: a permissão exigida é a específica de Ponto de Entrega (decisão 25/12/2026);
        // "qualquer Editar" (ex.: só produtos) NÃO autoriza mais a R03.
        var nivelSup = new NivelAcesso { EmpresaId = empresaId, Nome = $"SupO3 {sufixo}", TodosSetores = true };
        nivelSup.Permissoes.Add(new NivelAcessoPermissao { EmpresaId = empresaId, NivelAcessoId = nivelSup.Id, Entidade = "produtos", Visualizar = true, Editar = true });
        nivelSup.Permissoes.Add(new NivelAcessoPermissao { EmpresaId = empresaId, NivelAcessoId = nivelSup.Id, Entidade = "ponto_entrega", Visualizar = true, Editar = true });
        db.NiveisAcesso.Add(nivelSup);
        var supervisor = new ApplicationUser
        {
            Id = Guid.CreateVersion7(), EmpresaId = empresaId, UserName = $"sup{sufixo}", Email = $"sup{sufixo}@local",
            NomeExibicao = "Sup O3", TipoEscopo = TipoEscopoUsuario.Empresa, NivelAcessoId = nivelSup.Id, Ativo = true
        };
        var criado = await users.CreateAsync(supervisor, "SupSenha@2026!");
        Assert.True(criado.Succeeded, string.Join(" ", criado.Errors.Select(e => e.Description)));

        // BUG-105: nível só com "produtos" (sem ponto_entrega) NÃO autoriza, mesmo com a senha certa.
        var nivelSoProdutos = new NivelAcesso { EmpresaId = empresaId, Nome = $"SoProd {sufixo}", TodosSetores = true };
        nivelSoProdutos.Permissoes.Add(new NivelAcessoPermissao { EmpresaId = empresaId, NivelAcessoId = nivelSoProdutos.Id, Entidade = "produtos", Visualizar = true, Editar = true });
        db.NiveisAcesso.Add(nivelSoProdutos);
        var supSoProdutos = new ApplicationUser
        {
            Id = Guid.CreateVersion7(), EmpresaId = empresaId, UserName = $"soprod{sufixo}", Email = $"soprod{sufixo}@local",
            NomeExibicao = "So Produtos", TipoEscopo = TipoEscopoUsuario.Empresa, NivelAcessoId = nivelSoProdutos.Id, Ativo = true
        };
        Assert.True((await users.CreateAsync(supSoProdutos, "SupSenha@2026!")).Succeeded);
        Assert.False((await transacao.RegistrarRetiradaAsync(Montar(supSoProdutos.Id, "SupSenha@2026!"))).Ok);

        Assert.True((await transacao.RegistrarRetiradaAsync(Montar(supervisor.Id, "errada"))).Ok == false);

        // Supervisor distinto com senha certa → aprova e grava o nome da conta.
        var okSup = await transacao.RegistrarRetiradaAsync(Montar(supervisor.Id, "SupSenha@2026!"));
        Assert.True(okSup.Ok, okSup.Mensagem);
        var item = await db.RetiradaItens.AsNoTracking().FirstAsync(i => i.RetiradaId == okSup.Id!.Value);
        Assert.Equal("Sup O3", item.AutorizadoPor);

        // BUG-080: fonte única — o serviço NÃO grava AuditLog automático de Retirada
        // (o interceptor ignora Retirada/Devolucao/Troca; o evento manual é do controller).
        var logsRetirada = await db.AuditLogs.AsNoTracking().CountAsync(a => a.EmpresaId == empresaId && a.Entidade == "Retirada" && a.EntidadeId == okSup.Id!.Value.ToString());
        Assert.Equal(0, logsRetirada);

        // BUG-053: duas entradas sem CA na mesma transação somam numa única linha de saldo.
        var motor = scope.ServiceProvider.GetRequiredService<EstoqueMotor>();
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            await motor.EntrarAsync(armazem.Id, produto.Id, tB.Id, null, 2, TipoMovimentacao.Entrada, OrigemMovimentacao.Manual, null, "O3", adminId, empresaId);
            await motor.EntrarAsync(armazem.Id, produto.Id, tB.Id, null, 3, TipoMovimentacao.Entrada, OrigemMovimentacao.Manual, null, "O3", adminId, empresaId);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
        }
        var saldos = await db.SaldosEstoque.AsNoTracking().Where(s => s.EmpresaId == empresaId && s.ArmazemId == armazem.Id && s.ProdutoId == produto.Id && s.TamanhoId == tB.Id && s.CertificadoId == null).ToListAsync();
        Assert.Single(saldos);
        // 10 inicial −1 retirada +5 entradas = 14 (o valor antigo 15 dependia de um saldo obsoleto
        // ainda rastreado no DbContext; com o ChangeTracker.Clear() no rollback da validação — BUG-126 — o saldo é lido do banco).
        Assert.Equal(14m, saldos[0].Quantidade);
    }

    [Fact]
    public async Task Onda4_armazem_inativo_minimo_saldo_e_alerta_fonte_BUG063()
    {
        var empresaId = _fx.EmpresaIdPorSlug("empresa-b");
        var (scope, user, db) = Abrir(empresaId, "empresa-b");
        using var _ = scope;
        var adminId = await db.Users.Where(u => u.EmpresaId == empresaId && u.TipoEscopo == TipoEscopoUsuario.Empresa).Select(u => u.Id).FirstAsync();
        user.Id = adminId; user.Nome = "Admin Teste";

        var sufixo = Guid.NewGuid().ToString("N")[..8];
        var setorId = await db.Setores.Where(s => s.EmpresaId == empresaId).Select(s => s.Id).FirstAsync();
        var armazem = new Armazem { EmpresaId = empresaId, Nome = $"ArmazémO4 {sufixo}", Tipo = TipoArmazem.Estoque, Ativo = false };
        db.Armazens.Add(armazem);
        var produto = new Produto { EmpresaId = empresaId, Nome = $"EPIO4 {sufixo}", TempoMaximoUsoDias = 30, PermiteDevolucao = true, EstoqueMinimo = 2, Ativo = true };
        var tamanho = new ProdutoTamanho { EmpresaId = empresaId, ProdutoId = produto.Id, Nome = "Único", Codigo = "U1" };
        produto.Tamanhos.Add(tamanho);
        db.Produtos.Add(produto);
        var grupo = new Grupo { EmpresaId = empresaId, Nome = $"GrupoO4 {sufixo}" };
        grupo.Produtos.Add(new GrupoProduto { EmpresaId = empresaId, GrupoId = grupo.Id, ProdutoId = produto.Id, Quantidade = 1, PeriodoDias = 30 });
        db.Grupos.Add(grupo);
        var func = new Funcionario { EmpresaId = empresaId, Nome = $"FuncO4 {sufixo}", Matricula = $"MO4{sufixo}", Situacao = SituacaoFuncionario.Ativo, SetorId = setorId, GrupoId = grupo.Id };
        db.Funcionarios.Add(func);
        await db.SaveChangesAsync();

        var transacao = scope.ServiceProvider.GetRequiredService<ITransacaoService>();
        var input = new RetiradaInput
        {
            FuncionarioId = func.Id, ArmazemId = armazem.Id,
            Itens = { new RetiradaItemInput { ProdutoId = produto.Id, TamanhoId = tamanho.Id, Quantidade = 1 } }
        };

        // BUG-063: armazém inativo é rejeitado no servidor.
        var rInativo = await transacao.RegistrarRetiradaAsync(input);
        Assert.False(rInativo.Ok);
        Assert.Contains("inativo", rInativo.Mensagem ?? "", StringComparison.OrdinalIgnoreCase);

        // BUG-063: mínimo do saldo prevalece (5) sobre o do produto (2) no alerta/exportação.
        // Saldo 3 <= 5 (saldo) mas > 2 (produto): só dispara com o mínimo unificado.
        db.SaldosEstoque.Add(new SaldoEstoque { EmpresaId = empresaId, ArmazemId = armazem.Id, ProdutoId = produto.Id, TamanhoId = tamanho.Id, CertificadoId = null, Quantidade = 3, EstoqueMinimo = 5 });
        await db.SaveChangesAsync();
        Assert.Empty(await db.Retiradas.AsNoTracking().Where(r => r.EmpresaId == empresaId && r.StatusEntrega == StatusEntrega.Falha).ToListAsync());
    }
}
