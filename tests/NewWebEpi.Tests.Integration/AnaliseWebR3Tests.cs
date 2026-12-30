using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NewWebEpi.Application;
using NewWebEpi.Domain;
using NewWebEpi.Infrastructure.Identity;
using NewWebEpi.Infrastructure.Jobs;
using NewWebEpi.Infrastructure.Persistence;
using NewWebEpi.Infrastructure.Services;
using NewWebEpi.Web.Controllers;
using NewWebEpi.Web.Services;
using Xunit;

namespace NewWebEpi.Tests.Integration;

/// <summary>Rodada 3 da análise web IA (BUG-117..130 aprovados: 117, 118, 121, 122, 123, 128, 129).</summary>
[Collection("SqlServer")]
public sealed class AnaliseWebR3Tests
{
    private readonly SqlServerFixture _fx;
    public AnaliseWebR3Tests(SqlServerFixture fx) => _fx = fx;

    private (IServiceScope Scope, TesteTenantContext Tenant, TesteCurrentUser User, AppDbContext Db) Abrir(Guid empresaId, string slug = "empresa-a")
    {
        var scope = _fx.CriarEscopo();
        var tenant = (TesteTenantContext)scope.ServiceProvider.GetRequiredService<ITenantContext>();
        tenant.DefinirEmpresa(empresaId, slug, slug, null);
        var user = (TesteCurrentUser)scope.ServiceProvider.GetRequiredService<ICurrentUser>();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return (scope, tenant, user, db);
    }

    private static async Task GarantirSemConfirmacaoAsync(IServiceScope scope, Guid empresaId)
    {
        var bio = scope.ServiceProvider.GetRequiredService<IBiometriaService>();
        var cfg = await bio.ObterConfigAsync(empresaId);
        if (cfg.ExigirConfirmacao)
            await bio.SalvarConfigAsync(false, cfg.LimiarSimilaridade, cfg.ExigirVivacidade, cfg.PermitirFallbackSenha, cfg.PermitirFallbackSupervisor);
    }

    private static async Task<ApplicationUser> CriarSupervisorAsync(IServiceScope scope, AppDbContext db, Guid empresaId, string sufixo, string nome = "Supervisora R3 Teste")
    {
        var nivel = new NivelAcesso { EmpresaId = empresaId, Nome = $"NivelSupR3 {sufixo}", TodosSetores = true };
        nivel.Permissoes.Add(new NivelAcessoPermissao { EmpresaId = empresaId, NivelAcessoId = nivel.Id, Entidade = "ponto_entrega", Visualizar = true, Editar = true });
        db.NiveisAcesso.Add(nivel);
        await db.SaveChangesAsync();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var sup = new ApplicationUser
        {
            Id = Guid.CreateVersion7(), EmpresaId = empresaId, UserName = $"supr3{sufixo}", Email = $"supr3{sufixo}@local",
            NomeExibicao = nome, TipoEscopo = TipoEscopoUsuario.Empresa, NivelAcessoId = nivel.Id, Ativo = true
        };
        var criado = await users.CreateAsync(sup, "SupSenha@2026!");
        Assert.True(criado.Succeeded, string.Join(" ", criado.Errors.Select(e => e.Description)));
        return sup;
    }

    private FuncionariosController CriarFuncionariosController(IServiceScope scope, TesteTenantContext tenant, TesteCurrentUser user, AppDbContext db)
    {
        var cfg = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        var dt = scope.ServiceProvider.GetRequiredService<IDateTimeProvider>();
        var audit = scope.ServiceProvider.GetRequiredService<IAuditService>();
        var httpCtx = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        var perm = new PermissionService(db, user, new HttpContextAccessor { HttpContext = httpCtx });
        var export = scope.ServiceProvider.GetRequiredService<ExportacaoDadosService>();
        var controller = new FuncionariosController(db, tenant, user, dt, audit, perm, cfg, new ImportService(), export)
        {
            ControllerContext = new ControllerContext { HttpContext = httpCtx },
            TempData = new TempDataDictionary(httpCtx, new TempDataVazio())
        };
        return controller;
    }

    private sealed class TempDataVazio : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }

    private static IFormFile Csv(string conteudo, string nome = "funcionarios.csv")
    {
        var bytes = Encoding.UTF8.GetBytes(conteudo);
        return new FormFile(new MemoryStream(bytes), 0, bytes.Length, "arquivo", nome);
    }

    // ------------------------------------------------------------------ BUG-117
    private sealed class PdfCaptura : IPdfFichaGenerator
    {
        public FichaPdfModel? Modelo { get; private set; }
        public byte[] Gerar(FichaPdfModel modelo) { Modelo = modelo; return new byte[] { 1, 2, 3 }; }
        public byte[] RenderizarPng(FichaPdfModel modelo, int pagina = 1) => new byte[] { 1 };
    }

    [Fact]
    public async Task Ficha_nao_lista_retirada_cancelada_como_entrega()
    {
        var empresaId = _fx.EmpresaIdPorSlug("empresa-a");
        var (scope, _, _, db) = Abrir(empresaId);
        using var _ = scope;
        var sufixo = Guid.NewGuid().ToString("N")[..8];
        var setorId = await db.Setores.Where(s => s.EmpresaId == empresaId).Select(s => s.Id).FirstAsync();
        var armazem = new Armazem { EmpresaId = empresaId, Nome = $"ArmazémFicha {sufixo}", Tipo = TipoArmazem.Estoque };
        db.Armazens.Add(armazem);
        var pEntregue = new Produto { EmpresaId = empresaId, Nome = $"EPI Entregue {sufixo}", TempoMaximoUsoDias = 30, Ativo = true };
        pEntregue.Tamanhos.Add(new ProdutoTamanho { EmpresaId = empresaId, ProdutoId = pEntregue.Id, Nome = "Único", Codigo = "U1" });
        var pCancelado = new Produto { EmpresaId = empresaId, Nome = $"EPI Cancelado {sufixo}", TempoMaximoUsoDias = 30, Ativo = true };
        pCancelado.Tamanhos.Add(new ProdutoTamanho { EmpresaId = empresaId, ProdutoId = pCancelado.Id, Nome = "Único", Codigo = "U1" });
        db.Produtos.AddRange(pEntregue, pCancelado);
        var func = new Funcionario { EmpresaId = empresaId, Nome = $"FuncFicha {sufixo}", Matricula = $"MF{sufixo}", Situacao = SituacaoFuncionario.Ativo, SetorId = setorId };
        db.Funcionarios.Add(func);
        await db.SaveChangesAsync();

        db.Retiradas.Add(new Retirada
        {
            EmpresaId = empresaId, FuncionarioId = func.Id, ArmazemId = armazem.Id, Status = StatusRetirada.Entregue,
            Origem = OrigemTransacao.Web, DataEntrega = DateTimeOffset.UtcNow.AddDays(-2),
            Itens = { new RetiradaItem { EmpresaId = empresaId, ProdutoId = pEntregue.Id, TamanhoId = pEntregue.Tamanhos[0].Id, Quantidade = 1, TotalUnidades = 1, TempoMaxUsoDias = 30, CodigoTamanho = "U1" } }
        });
        db.Retiradas.Add(new Retirada
        {
            EmpresaId = empresaId, FuncionarioId = func.Id, ArmazemId = armazem.Id, Status = StatusRetirada.Cancelada,
            Origem = OrigemTransacao.PontoEntrega, StatusEntrega = StatusEntrega.Falha, StatusAprovacao = "Recusada",
            Observacao = "Senha do dispositivo inválida.", DataEntrega = DateTimeOffset.UtcNow.AddDays(-1),
            Itens = { new RetiradaItem { EmpresaId = empresaId, ProdutoId = pCancelado.Id, TamanhoId = pCancelado.Tamanhos[0].Id, Quantidade = 1, TotalUnidades = 1, TempoMaxUsoDias = 30, CodigoTamanho = "U1" } }
        });
        await db.SaveChangesAsync();

        var pdf = new PdfCaptura();
        var ficha = new FichaService(db, pdf, scope.ServiceProvider.GetRequiredService<IFileStorageService>(),
            scope.ServiceProvider.GetRequiredService<IDateTimeProvider>(), scope.ServiceProvider.GetRequiredService<IConfiguration>());
        var gerada = await ficha.GerarAsync(empresaId, func.Id, null, null, null, null, null, emitir: false);

        Assert.NotEmpty(gerada.Pdf);
        Assert.NotNull(pdf.Modelo);
        Assert.Contains(pdf.Modelo!.Movimentacoes, l => l.Tipo == "Retirada" && l.Produto == pEntregue.Nome);
        Assert.DoesNotContain(pdf.Modelo.Movimentacoes, l => l.Produto == pCancelado.Nome);
    }

    // ------------------------------------------------------------------ BUG-118
    [Fact]
    public async Task Troca_mesmo_produto_ignora_R05_e_exige_autorizacao_R03_autenticada()
    {
        var empresaId = _fx.EmpresaIdPorSlug("empresa-a");
        var (scope, _, user, db) = Abrir(empresaId);
        using var _ = scope;
        await GarantirSemConfirmacaoAsync(scope, empresaId);
        var sufixo = Guid.NewGuid().ToString("N")[..8];
        // Conta com mais permissões de edição (admin da empresa) — estável com usuários criados por outras baterias.
        var adminId = await (from x in db.Users
                             where x.EmpresaId == empresaId && x.TipoEscopo == TipoEscopoUsuario.Empresa
                             orderby db.NiveisAcessoPermissoes.Count(p => p.NivelAcessoId == x.NivelAcessoId && p.Editar) descending
                             select x.Id).FirstAsync();
        user.Id = adminId; user.Nome = "Admin Teste";
        var setorId = await db.Setores.Where(s => s.EmpresaId == empresaId).Select(s => s.Id).FirstAsync();
        var armazem = new Armazem { EmpresaId = empresaId, Nome = $"ArmazémT118 {sufixo}", Tipo = TipoArmazem.Estoque, Ativo = true };
        db.Armazens.Add(armazem);
        var produto = new Produto { EmpresaId = empresaId, Nome = $"Botina118 {sufixo}", TempoMaximoUsoDias = 180, PermiteDevolucao = true, Ativo = true };
        var t41 = new ProdutoTamanho { EmpresaId = empresaId, ProdutoId = produto.Id, Nome = "41", Codigo = "T41" };
        var t42 = new ProdutoTamanho { EmpresaId = empresaId, ProdutoId = produto.Id, Nome = "42", Codigo = "T42" };
        var ca = new ProdutoCertificado { EmpresaId = empresaId, ProdutoId = produto.Id, Nome = "CA", Numero = $"CA118 {sufixo}" };
        produto.Tamanhos.Add(t41); produto.Tamanhos.Add(t42); produto.Certificados.Add(ca);
        db.Produtos.Add(produto);
        var grupo = new Grupo { EmpresaId = empresaId, Nome = $"Grupo118 {sufixo}" };
        // Período longo (180 dias): a troca do MESMO produto precisa ser isenta da R05.
        grupo.Produtos.Add(new GrupoProduto { EmpresaId = empresaId, GrupoId = grupo.Id, ProdutoId = produto.Id, Quantidade = 1, PeriodoDias = 180 });
        db.Grupos.Add(grupo);
        var func = new Funcionario { EmpresaId = empresaId, Nome = $"Func118 {sufixo}", Matricula = $"M118{sufixo}", Situacao = SituacaoFuncionario.Ativo, SetorId = setorId, GrupoId = grupo.Id };
        db.Funcionarios.Add(func);
        await db.SaveChangesAsync();
        db.SaldosEstoque.Add(new SaldoEstoque { EmpresaId = empresaId, ArmazemId = armazem.Id, ProdutoId = produto.Id, TamanhoId = t41.Id, CertificadoId = ca.Id, Quantidade = 10 });
        db.SaldosEstoque.Add(new SaldoEstoque { EmpresaId = empresaId, ArmazemId = armazem.Id, ProdutoId = produto.Id, TamanhoId = t42.Id, CertificadoId = ca.Id, Quantidade = 10 });
        await db.SaveChangesAsync();

        var transacao = scope.ServiceProvider.GetRequiredService<ITransacaoService>();
        var retirada = await transacao.RegistrarRetiradaAsync(new RetiradaInput
        {
            FuncionarioId = func.Id, ArmazemId = armazem.Id,
            Itens = { new RetiradaItemInput { ProdutoId = produto.Id, TamanhoId = t41.Id, CertificadoId = ca.Id, Quantidade = 1 } }
        });
        Assert.True(retirada.Ok, retirada.Mensagem);
        // R04 (captura automática) fixou o tamanho 41; com BloqueioTamanhoPorFuncionario=true, trocar para 42 exige R03.
        var fix = await db.FuncionarioTamanhosFixados.AsNoTracking().FirstOrDefaultAsync(f => f.FuncionarioId == func.Id && f.ProdutoId == produto.Id);
        Assert.NotNull(fix);
        Assert.Equal(t41.Id, fix!.TamanhoId);

        var supervisor = await CriarSupervisorAsync(scope, db, empresaId, sufixo);

        TrocaInput MontarTroca(bool autorizado) => new()
        {
            FuncionarioId = func.Id, ArmazemId = armazem.Id,
            Itens =
            {
                new TrocaItemInput
                {
                    ProdutoDevolvidoId = produto.Id, TamanhoDevolvidoId = t41.Id, CertificadoDevolvidoId = ca.Id,
                    ProdutoNovoId = produto.Id, TamanhoNovoId = t42.Id, CertificadoNovoId = ca.Id, Quantidade = 1,
                    TamanhoAutorizado = autorizado, AutorizadoPor = "Texto Digitado Falso", MotivoAutorizacao = "tamanho errado",
                    SupervisorUsuarioId = autorizado ? supervisor.Id : null, SupervisorSenha = autorizado ? "SupSenha@2026!" : null,
                    FixarTamanho = true
                }
            }
        };

        // Sem autorização: R03 continua bloqueando (agora com supervisor disponível no fluxo).
        var semAuth = await transacao.RegistrarTrocaAsync(MontarTroca(false));
        Assert.False(semAuth.Ok);
        Assert.Contains("R03", semAuth.Mensagem ?? "");

        // Com autorização: R05 não bloqueia o MESMO produto; supervisor autenticado é persistido; tamanho fixado atualiza.
        var comAuth = await transacao.RegistrarTrocaAsync(MontarTroca(true));
        Assert.True(comAuth.Ok, comAuth.Mensagem);

        db.ChangeTracker.Clear();
        var trocaId = comAuth.Id!.Value;
        var item = await db.TrocaItens.AsNoTracking().FirstAsync(i => i.TrocaId == trocaId);
        Assert.True(item.TamanhoAutorizado);
        Assert.Equal("Supervisora R3 Teste", item.AutorizadoPor);
        Assert.Equal("tamanho errado", item.MotivoAutorizacao);
        var fixDepois = await db.FuncionarioTamanhosFixados.AsNoTracking().FirstOrDefaultAsync(f => f.FuncionarioId == func.Id && f.ProdutoId == produto.Id);
        Assert.NotNull(fixDepois);
        Assert.Equal(t42.Id, fixDepois!.TamanhoId);
    }

    [Fact]
    public async Task Troca_para_outro_produto_recem_entregue_continua_bloqueada_pela_R05()
    {
        var empresaId = _fx.EmpresaIdPorSlug("empresa-a");
        var (scope, _, user, db) = Abrir(empresaId);
        using var _ = scope;
        await GarantirSemConfirmacaoAsync(scope, empresaId);
        var sufixo = Guid.NewGuid().ToString("N")[..8];
        // Conta com mais permissões de edição (admin da empresa) — estável com usuários criados por outras baterias.
        var adminId = await (from x in db.Users
                             where x.EmpresaId == empresaId && x.TipoEscopo == TipoEscopoUsuario.Empresa
                             orderby db.NiveisAcessoPermissoes.Count(p => p.NivelAcessoId == x.NivelAcessoId && p.Editar) descending
                             select x.Id).FirstAsync();
        user.Id = adminId; user.Nome = "Admin Teste";
        var setorId = await db.Setores.Where(s => s.EmpresaId == empresaId).Select(s => s.Id).FirstAsync();
        var armazem = new Armazem { EmpresaId = empresaId, Nome = $"ArmazémT118b {sufixo}", Tipo = TipoArmazem.Estoque, Ativo = true };
        db.Armazens.Add(armazem);
        var prodA = new Produto { EmpresaId = empresaId, Nome = $"EPI A {sufixo}", TempoMaximoUsoDias = 180, PermiteDevolucao = true, Ativo = true };
        prodA.Tamanhos.Add(new ProdutoTamanho { EmpresaId = empresaId, ProdutoId = prodA.Id, Nome = "Único", Codigo = "U1" });
        var prodB = new Produto { EmpresaId = empresaId, Nome = $"EPI B {sufixo}", TempoMaximoUsoDias = 180, PermiteDevolucao = true, Ativo = true };
        prodB.Tamanhos.Add(new ProdutoTamanho { EmpresaId = empresaId, ProdutoId = prodB.Id, Nome = "Único", Codigo = "U1" });
        db.Produtos.AddRange(prodA, prodB);
        var grupo = new Grupo { EmpresaId = empresaId, Nome = $"Grupo118b {sufixo}" };
        grupo.Produtos.Add(new GrupoProduto { EmpresaId = empresaId, GrupoId = grupo.Id, ProdutoId = prodA.Id, Quantidade = 1, PeriodoDias = 180 });
        grupo.Produtos.Add(new GrupoProduto { EmpresaId = empresaId, GrupoId = grupo.Id, ProdutoId = prodB.Id, Quantidade = 1, PeriodoDias = 180 });
        db.Grupos.Add(grupo);
        var func = new Funcionario { EmpresaId = empresaId, Nome = $"Func118b {sufixo}", Matricula = $"M118b{sufixo}", Situacao = SituacaoFuncionario.Ativo, SetorId = setorId, GrupoId = grupo.Id };
        db.Funcionarios.Add(func);
        await db.SaveChangesAsync();
        db.SaldosEstoque.Add(new SaldoEstoque { EmpresaId = empresaId, ArmazemId = armazem.Id, ProdutoId = prodA.Id, TamanhoId = prodA.Tamanhos[0].Id, Quantidade = 10 });
        db.SaldosEstoque.Add(new SaldoEstoque { EmpresaId = empresaId, ArmazemId = armazem.Id, ProdutoId = prodB.Id, TamanhoId = prodB.Tamanhos[0].Id, Quantidade = 10 });
        await db.SaveChangesAsync();

        var transacao = scope.ServiceProvider.GetRequiredService<ITransacaoService>();
        foreach (var p in new[] { prodA, prodB })
        {
            var r = await transacao.RegistrarRetiradaAsync(new RetiradaInput
            {
                FuncionarioId = func.Id, ArmazemId = armazem.Id,
                Itens = { new RetiradaItemInput { ProdutoId = p.Id, TamanhoId = p.Tamanhos[0].Id, Quantidade = 1 } }
            });
            Assert.True(r.Ok, r.Mensagem);
        }

        // Troca A -> B (produtos diferentes): B foi entregue hoje com período 180d → R05 continua bloqueando.
        var troca = await transacao.RegistrarTrocaAsync(new TrocaInput
        {
            FuncionarioId = func.Id, ArmazemId = armazem.Id,
            Itens =
            {
                new TrocaItemInput
                {
                    ProdutoDevolvidoId = prodA.Id, TamanhoDevolvidoId = prodA.Tamanhos[0].Id,
                    ProdutoNovoId = prodB.Id, TamanhoNovoId = prodB.Tamanhos[0].Id, Quantidade = 1
                }
            }
        });
        Assert.False(troca.Ok);
        Assert.Contains("período mínimo", troca.Mensagem ?? "");
    }

    // ------------------------------------------------------------------ BUG-121 / BUG-122
    [Fact]
    public async Task Importacao_atualizar_preserva_campos_ausentes_e_situacao_vazia_mantem()
    {
        var empresaId = _fx.EmpresaIdPorSlug("empresa-a");
        var (scope, tenant, user, db) = Abrir(empresaId);
        using var _ = scope;
        // Conta com mais permissões de edição (admin da empresa) — estável com usuários criados por outras baterias.
        var adminId = await (from x in db.Users
                             where x.EmpresaId == empresaId && x.TipoEscopo == TipoEscopoUsuario.Empresa
                             orderby db.NiveisAcessoPermissoes.Count(p => p.NivelAcessoId == x.NivelAcessoId && p.Editar) descending
                             select x.Id).FirstAsync();
        user.Id = adminId; user.Nome = "Admin Teste";

        var sufixo = Guid.NewGuid().ToString("N")[..8];
        var setor = await db.Setores.FirstAsync(s => s.EmpresaId == empresaId);
        var funcao = await db.Funcoes.FirstAsync(s => s.EmpresaId == empresaId);
        var cc = await db.CentrosCusto.FirstAsync(s => s.EmpresaId == empresaId);
        var cc2 = await db.CentrosCusto.Where(s => s.EmpresaId == empresaId && s.Id != cc.Id).FirstAsync();
        var grupo = new Grupo { EmpresaId = empresaId, Nome = $"GrupoImp {sufixo}" };
        db.Grupos.Add(grupo);
        var func = new Funcionario
        {
            EmpresaId = empresaId, Nome = $"FuncImp {sufixo}", Matricula = $"IMP{sufixo}",
            Email = $"imp{sufixo}@empresa.com", DataAdmissao = new DateOnly(2024, 3, 15),
            Situacao = SituacaoFuncionario.Desligado, SetorId = setor.Id, FuncaoId = funcao.Id,
            CentroCustoId = cc.Id, CentroCusto2Id = cc2.Id, GrupoId = grupo.Id
        };
        db.Funcionarios.Add(func);
        await db.SaveChangesAsync();
        var matricula = func.Matricula;

        var controller = CriarFuncionariosController(scope, tenant, user, db);

        // CSV só com Nome e Matrícula: não pode apagar e-mail, admissão, setor, função, centros de custo, grupo nem reativar.
        var r1 = await controller.Importar(Csv($"Nome;Matricula\nFuncImp Atualizado {sufixo};{matricula}\n"), "atualizar", false, default);
        Assert.IsType<RedirectResult>(r1);

        db.ChangeTracker.Clear();
        var depois1 = await db.Funcionarios.AsNoTracking().FirstAsync(f => f.Id == func.Id);
        Assert.Equal($"FuncImp Atualizado {sufixo}", depois1.Nome);
        Assert.Equal($"imp{sufixo}@empresa.com", depois1.Email);
        Assert.Equal(new DateOnly(2024, 3, 15), depois1.DataAdmissao);
        Assert.Equal(SituacaoFuncionario.Desligado, depois1.Situacao);
        Assert.Equal(setor.Id, depois1.SetorId);
        Assert.Equal(funcao.Id, depois1.FuncaoId);
        Assert.Equal(cc.Id, depois1.CentroCustoId);
        Assert.Equal(cc2.Id, depois1.CentroCusto2Id);
        Assert.Equal(grupo.Id, depois1.GrupoId);

        // Coluna Situacao presente porém vazia: mantém a atual (não vira Ativo).
        var r2 = await controller.Importar(Csv($"Nome;Matricula;Situacao\nFuncImp Atualizado {sufixo};{matricula};\n"), "atualizar", false, default);
        Assert.IsType<RedirectResult>(r2);
        db.ChangeTracker.Clear();
        var depois2 = await db.Funcionarios.AsNoTracking().FirstAsync(f => f.Id == func.Id);
        Assert.Equal(SituacaoFuncionario.Desligado, depois2.Situacao);

        // Situacao explícita continua atualizando.
        var r3 = await controller.Importar(Csv($"Nome;Matricula;Situacao\nFuncImp Atualizado {sufixo};{matricula};Ativo\n"), "atualizar", false, default);
        Assert.IsType<RedirectResult>(r3);
        db.ChangeTracker.Clear();
        var depois3 = await db.Funcionarios.AsNoTracking().FirstAsync(f => f.Id == func.Id);
        Assert.Equal(SituacaoFuncionario.Ativo, depois3.Situacao);
    }

    [Fact]
    public async Task Desligar_desativa_usuario_revoga_biometria_e_remove_senha_do_dispositivo()
    {
        var empresaId = _fx.EmpresaIdPorSlug("empresa-a");
        var (scope, tenant, user, db) = Abrir(empresaId);
        using var _ = scope;
        // Conta com mais permissões de edição (admin da empresa) — estável com usuários criados por outras baterias.
        var adminId = await (from x in db.Users
                             where x.EmpresaId == empresaId && x.TipoEscopo == TipoEscopoUsuario.Empresa
                             orderby db.NiveisAcessoPermissoes.Count(p => p.NivelAcessoId == x.NivelAcessoId && p.Editar) descending
                             select x.Id).FirstAsync();
        user.Id = adminId; user.Nome = "Admin Teste";

        var sufixo = Guid.NewGuid().ToString("N")[..8];
        var setor = await db.Setores.FirstAsync(s => s.EmpresaId == empresaId);
        var func = new Funcionario
        {
            EmpresaId = empresaId, Nome = $"FuncDesl {sufixo}", Matricula = $"DESL{sufixo}", Situacao = SituacaoFuncionario.Ativo,
            SetorId = setor.Id, SenhaDispositivoHash = "pbkdf2$100000$salt$hash", AcessoWeb = true
        };
        db.Funcionarios.Add(func);
        var usuarioVinculado = new ApplicationUser
        {
            Id = Guid.CreateVersion7(), EmpresaId = empresaId, UserName = $"desl{sufixo}", Email = $"desl{sufixo}@empresa.com",
            NomeExibicao = "Func Desligado", TipoEscopo = TipoEscopoUsuario.Empresa, FuncionarioId = func.Id,
            Ativo = true, SecurityStamp = "stamp-original"
        };
        db.Users.Add(usuarioVinculado);
        db.FuncionarioBiometrias.Add(new FuncionarioBiometria
        {
            EmpresaId = empresaId, FuncionarioId = func.Id, TemplateProtegido = "template-protegido",
            Engine = "Teste", ModeloVersao = "v1", Qualidade = 90, Status = StatusBiometria.Ativa,
            ConsentimentoVersao = RegrasBiometria.VersaoConsentimentoAtual, ConsentimentoAceitoEmUtc = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();

        var controller = CriarFuncionariosController(scope, tenant, user, db);
        var res = await controller.SalvarBasico(func.Id, func.Nome, func.Matricula, null, null,
            SituacaoFuncionario.Desligado, func.SetorId, null, null, null, null, TipoAcessoFuncionario.Funcionario, default);
        Assert.IsType<RedirectResult>(res);

        db.ChangeTracker.Clear();
        var u = await db.Users.AsNoTracking().FirstAsync(x => x.Id == usuarioVinculado.Id);
        Assert.False(u.Ativo);
        Assert.NotEqual("stamp-original", u.SecurityStamp);
        var bio = await db.FuncionarioBiometrias.AsNoTracking().FirstAsync(b => b.FuncionarioId == func.Id);
        Assert.Equal(StatusBiometria.Revogada, bio.Status);
        Assert.Equal("", bio.TemplateProtegido);
        Assert.Contains("Desligamento", bio.RevogadoMotivo ?? "");
        var f = await db.Funcionarios.AsNoTracking().FirstAsync(x => x.Id == func.Id);
        Assert.Equal(SituacaoFuncionario.Desligado, f.Situacao);
        Assert.Null(f.SenhaDispositivoHash);
        // BUG-140: indicador "Acesso web" também é desligado.
        Assert.False(f.AcessoWeb);
    }

    [Fact]
    public async Task Importacao_desligado_desativa_acesso_e_revoga_biometria()
    {
        var empresaId = _fx.EmpresaIdPorSlug("empresa-a");
        var (scope, tenant, user, db) = Abrir(empresaId);
        using var _ = scope;
        // Conta com mais permissões de edição (admin da empresa) — estável com usuários criados por outras baterias.
        var adminId = await (from x in db.Users
                             where x.EmpresaId == empresaId && x.TipoEscopo == TipoEscopoUsuario.Empresa
                             orderby db.NiveisAcessoPermissoes.Count(p => p.NivelAcessoId == x.NivelAcessoId && p.Editar) descending
                             select x.Id).FirstAsync();
        user.Id = adminId; user.Nome = "Admin Teste";

        var sufixo = Guid.NewGuid().ToString("N")[..8];
        var setor = await db.Setores.FirstAsync(s => s.EmpresaId == empresaId);
        var func = new Funcionario
        {
            EmpresaId = empresaId, Nome = $"FuncImpDesl {sufixo}", Matricula = $"IDESL{sufixo}", Situacao = SituacaoFuncionario.Ativo,
            SetorId = setor.Id, SenhaDispositivoHash = "pbkdf2$100000$salt$hash"
        };
        db.Funcionarios.Add(func);
        var usuarioVinculado = new ApplicationUser
        {
            Id = Guid.CreateVersion7(), EmpresaId = empresaId, UserName = $"idesl{sufixo}", Email = $"idesl{sufixo}@empresa.com",
            NomeExibicao = "Func Import Desligado", TipoEscopo = TipoEscopoUsuario.Empresa, FuncionarioId = func.Id,
            Ativo = true, SecurityStamp = "stamp-import"
        };
        db.Users.Add(usuarioVinculado);
        db.FuncionarioBiometrias.Add(new FuncionarioBiometria
        {
            EmpresaId = empresaId, FuncionarioId = func.Id, TemplateProtegido = "template-protegido",
            Engine = "Teste", ModeloVersao = "v1", Qualidade = 90, Status = StatusBiometria.Ativa,
            ConsentimentoVersao = RegrasBiometria.VersaoConsentimentoAtual, ConsentimentoAceitoEmUtc = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();

        var controller = CriarFuncionariosController(scope, tenant, user, db);
        var res = await controller.Importar(Csv($"Nome;Matricula;Situacao\n{func.Nome};{func.Matricula};Desligado\n"), "atualizar", false, default);
        Assert.IsType<RedirectResult>(res);

        db.ChangeTracker.Clear();
        var u = await db.Users.AsNoTracking().FirstAsync(x => x.Id == usuarioVinculado.Id);
        Assert.False(u.Ativo);
        Assert.NotEqual("stamp-import", u.SecurityStamp);
        var bio = await db.FuncionarioBiometrias.AsNoTracking().FirstAsync(b => b.FuncionarioId == func.Id);
        Assert.Equal(StatusBiometria.Revogada, bio.Status);
        Assert.Equal("", bio.TemplateProtegido);
        var f = await db.Funcionarios.AsNoTracking().FirstAsync(x => x.Id == func.Id);
        Assert.Equal(SituacaoFuncionario.Desligado, f.Situacao);
        Assert.Null(f.SenhaDispositivoHash);
    }

    // ------------------------------------------------------------------ BUG-123
    [Fact]
    public async Task Retirada_nao_trava_quando_produto_obrigatorio_vencido_esta_inativo()
    {
        var empresaId = _fx.EmpresaIdPorSlug("empresa-a");
        var (scope, _, user, db) = Abrir(empresaId);
        using var _ = scope;
        await GarantirSemConfirmacaoAsync(scope, empresaId);
        var sufixo = Guid.NewGuid().ToString("N")[..8];
        // Conta com mais permissões de edição (admin da empresa) — estável com usuários criados por outras baterias.
        var adminId = await (from x in db.Users
                             where x.EmpresaId == empresaId && x.TipoEscopo == TipoEscopoUsuario.Empresa
                             orderby db.NiveisAcessoPermissoes.Count(p => p.NivelAcessoId == x.NivelAcessoId && p.Editar) descending
                             select x.Id).FirstAsync();
        user.Id = adminId; user.Nome = "Admin Teste";
        var setorId = await db.Setores.Where(s => s.EmpresaId == empresaId).Select(s => s.Id).FirstAsync();
        var armazem = new Armazem { EmpresaId = empresaId, Nome = $"Armazém123 {sufixo}", Tipo = TipoArmazem.Estoque, Ativo = true };
        db.Armazens.Add(armazem);
        var pVencido = new Produto { EmpresaId = empresaId, Nome = $"EPI Vencido {sufixo}", TempoMaximoUsoDias = 30, PermiteDevolucao = true, Ativo = true, RetiradaObrigatoria = 0 };
        pVencido.Tamanhos.Add(new ProdutoTamanho { EmpresaId = empresaId, ProdutoId = pVencido.Id, Nome = "Único", Codigo = "U1" });
        pVencido.Certificados.Add(new ProdutoCertificado { EmpresaId = empresaId, ProdutoId = pVencido.Id, Nome = "CA", Numero = $"CA123v {sufixo}" });
        var pOutro = new Produto { EmpresaId = empresaId, Nome = $"EPI Outro {sufixo}", TempoMaximoUsoDias = 30, PermiteDevolucao = true, Ativo = true, RetiradaObrigatoria = 0 };
        pOutro.Tamanhos.Add(new ProdutoTamanho { EmpresaId = empresaId, ProdutoId = pOutro.Id, Nome = "Único", Codigo = "U1" });
        pOutro.Certificados.Add(new ProdutoCertificado { EmpresaId = empresaId, ProdutoId = pOutro.Id, Nome = "CA", Numero = $"CA123o {sufixo}" });
        db.Produtos.AddRange(pVencido, pOutro);
        var grupo = new Grupo { EmpresaId = empresaId, Nome = $"Grupo123 {sufixo}" };
        grupo.Produtos.Add(new GrupoProduto { EmpresaId = empresaId, GrupoId = grupo.Id, ProdutoId = pVencido.Id, Quantidade = 1, PeriodoDias = 30 });
        grupo.Produtos.Add(new GrupoProduto { EmpresaId = empresaId, GrupoId = grupo.Id, ProdutoId = pOutro.Id, Quantidade = 1, PeriodoDias = 30 });
        db.Grupos.Add(grupo);
        var func = new Funcionario { EmpresaId = empresaId, Nome = $"Func123 {sufixo}", Matricula = $"M123{sufixo}", Situacao = SituacaoFuncionario.Ativo, SetorId = setorId, GrupoId = grupo.Id };
        db.Funcionarios.Add(func);
        await db.SaveChangesAsync();

        // Retirada vencida do produto obrigatório (60 dias atrás, período 30d) e depois o produto é inativado.
        db.Retiradas.Add(new Retirada
        {
            EmpresaId = empresaId, FuncionarioId = func.Id, ArmazemId = armazem.Id, Status = StatusRetirada.Entregue,
            Origem = OrigemTransacao.Web, DataEntrega = DateTimeOffset.UtcNow.AddDays(-60),
            Itens = { new RetiradaItem { EmpresaId = empresaId, ProdutoId = pVencido.Id, TamanhoId = pVencido.Tamanhos[0].Id, CertificadoId = pVencido.Certificados[0].Id, Quantidade = 1, TotalUnidades = 1, TempoMaxUsoDias = 30, CodigoTamanho = "U1" } }
        });
        pVencido.Ativo = false;
        db.SaldosEstoque.Add(new SaldoEstoque { EmpresaId = empresaId, ArmazemId = armazem.Id, ProdutoId = pOutro.Id, TamanhoId = pOutro.Tamanhos[0].Id, CertificadoId = pOutro.Certificados[0].Id, Quantidade = 10 });
        await db.SaveChangesAsync();

        var transacao = scope.ServiceProvider.GetRequiredService<ITransacaoService>();
        var r = await transacao.RegistrarRetiradaAsync(new RetiradaInput
        {
            FuncionarioId = func.Id, ArmazemId = armazem.Id,
            Itens = { new RetiradaItemInput { ProdutoId = pOutro.Id, TamanhoId = pOutro.Tamanhos[0].Id, CertificadoId = pOutro.Certificados[0].Id, Quantidade = 1 } }
        });
        Assert.True(r.Ok, r.Mensagem);
    }

    // ------------------------------------------------------------------ BUG-128
    [Fact]
    public async Task Diario_desliga_bypass_antes_do_laco_por_empresa()
    {
        using var scope = _fx.CriarEscopo();
        var tenant = (TesteTenantContext)scope.ServiceProvider.GetRequiredService<ITenantContext>();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var manut = new ManutencaoJobs(db, scope.ServiceProvider.GetRequiredService<ITransacaoService>(),
            scope.ServiceProvider.GetRequiredService<INotificacaoService>(),
            scope.ServiceProvider.GetRequiredService<IConfiguration>(),
            NullLogger<NewWebEpi.Infrastructure.Jobs.ManutencaoJobs>.Instance, tenant);

        await manut.ExecutarDiario();

        Assert.False(tenant.Bypass);
    }

    // ------------------------------------------------------------------ BUG-129
    [Fact]
    public async Task ValidarRetirada_propaga_supervisor_autenticado_ao_chamador()
    {
        var empresaId = _fx.EmpresaIdPorSlug("empresa-a");
        var (scope, _, user, db) = Abrir(empresaId);
        using var _ = scope;
        await GarantirSemConfirmacaoAsync(scope, empresaId);
        var sufixo = Guid.NewGuid().ToString("N")[..8];
        // Conta com mais permissões de edição (admin da empresa) — estável com usuários criados por outras baterias.
        var adminId = await (from x in db.Users
                             where x.EmpresaId == empresaId && x.TipoEscopo == TipoEscopoUsuario.Empresa
                             orderby db.NiveisAcessoPermissoes.Count(p => p.NivelAcessoId == x.NivelAcessoId && p.Editar) descending
                             select x.Id).FirstAsync();
        user.Id = adminId; user.Nome = "Admin Teste";
        var setorId = await db.Setores.Where(s => s.EmpresaId == empresaId).Select(s => s.Id).FirstAsync();
        var armazem = new Armazem { EmpresaId = empresaId, Nome = $"Armazém129 {sufixo}", Tipo = TipoArmazem.Estoque, Ativo = true };
        db.Armazens.Add(armazem);
        var produto = new Produto { EmpresaId = empresaId, Nome = $"EPI129 {sufixo}", TempoMaximoUsoDias = 30, PermiteDevolucao = true, Ativo = true };
        var t1 = new ProdutoTamanho { EmpresaId = empresaId, ProdutoId = produto.Id, Nome = "41", Codigo = "T41" };
        var t2 = new ProdutoTamanho { EmpresaId = empresaId, ProdutoId = produto.Id, Nome = "42", Codigo = "T42" };
        var ca = new ProdutoCertificado { EmpresaId = empresaId, ProdutoId = produto.Id, Nome = "CA", Numero = $"CA129 {sufixo}" };
        produto.Tamanhos.Add(t1); produto.Tamanhos.Add(t2); produto.Certificados.Add(ca);
        db.Produtos.Add(produto);
        var grupo = new Grupo { EmpresaId = empresaId, Nome = $"Grupo129 {sufixo}" };
        grupo.Produtos.Add(new GrupoProduto { EmpresaId = empresaId, GrupoId = grupo.Id, ProdutoId = produto.Id, Quantidade = 1, PeriodoDias = 30 });
        db.Grupos.Add(grupo);
        var func = new Funcionario
        {
            EmpresaId = empresaId, Nome = $"Func129 {sufixo}", Matricula = $"M129{sufixo}", Situacao = SituacaoFuncionario.Ativo, SetorId = setorId, GrupoId = grupo.Id
        };
        db.Funcionarios.Add(func);
        await db.SaveChangesAsync();
        db.FuncionarioTamanhosFixados.Add(new FuncionarioTamanhoFixado
        {
            EmpresaId = empresaId, FuncionarioId = func.Id, ProdutoId = produto.Id, TamanhoId = t1.Id, TamanhoSugeridoId = t1.Id, RegraBloqueio = 1
        });
        db.SaldosEstoque.Add(new SaldoEstoque { EmpresaId = empresaId, ArmazemId = armazem.Id, ProdutoId = produto.Id, TamanhoId = t2.Id, CertificadoId = ca.Id, Quantidade = 10 });
        await db.SaveChangesAsync();

        var supervisor = await CriarSupervisorAsync(scope, db, empresaId, sufixo);
        var transacao = scope.ServiceProvider.GetRequiredService<ITransacaoService>();
        var input = new RetiradaInput
        {
            FuncionarioId = func.Id, ArmazemId = armazem.Id,
            Itens =
            {
                new RetiradaItemInput
                {
                    ProdutoId = produto.Id, TamanhoId = t2.Id, CertificadoId = ca.Id, Quantidade = 1,
                    TamanhoAutorizado = true, AutorizadoPor = "Texto Digitado Falso", MotivoAutorizacao = "mudança de numeração",
                    SupervisorUsuarioId = supervisor.Id, SupervisorSenha = "SupSenha@2026!"
                }
            }
        };

        var r = await transacao.ValidarRetiradaAsync(input);
        Assert.True(r.Ok, r.Mensagem);
        // O nome do supervisor AUTENTICADO sobrescreve o texto livre do formulário (BUG-129).
        Assert.Equal("Supervisora R3 Teste", input.Itens[0].AutorizadoPor);
    }
}
