using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using NewWebEpi.Application;
using NewWebEpi.Domain;
using NewWebEpi.Infrastructure.Identity;
using NewWebEpi.Infrastructure.Jobs;
using NewWebEpi.Infrastructure.Persistence;
using NewWebEpi.Infrastructure.Services;
using NewWebEpi.Web.Controllers;
using NewWebEpi.Web.Middleware;
using NewWebEpi.Web.Models;
using NewWebEpi.Web.Services;
using Xunit;

namespace NewWebEpi.Tests.Integration;

/// <summary>
/// Auditoria `plano_auditoria_correcoes.md` (BUG-131..148): testes de integração dos fixes da Fase 6.
/// </summary>
[Collection("SqlServer")]
public sealed class AuditoriaFase6Tests
{
    private readonly SqlServerFixture _fx;
    public AuditoriaFase6Tests(SqlServerFixture fx) => _fx = fx;

    private (IServiceScope Scope, TesteTenantContext Tenant, TesteCurrentUser User, AppDbContext Db) Abrir(Guid empresaId, string slug = "empresa-a")
    {
        var scope = _fx.CriarEscopo();
        var tenant = (TesteTenantContext)scope.ServiceProvider.GetRequiredService<ITenantContext>();
        tenant.DefinirEmpresa(empresaId, slug, slug, null);
        var user = (TesteCurrentUser)scope.ServiceProvider.GetRequiredService<ICurrentUser>();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return (scope, tenant, user, db);
    }

    private static async Task SetAdminAsync(AppDbContext db, TesteCurrentUser user, Guid empresaId)
    {
        // Escolhe a conta com mais permissões de edição (admin da empresa) — evita pegar usuário restrito criado por outro teste.
        user.Id = await (from u in db.Users
                         where u.EmpresaId == empresaId && u.TipoEscopo == TipoEscopoUsuario.Empresa && u.NivelAcessoId != null
                         orderby db.NiveisAcessoPermissoes.Count(p => p.NivelAcessoId == u.NivelAcessoId && p.Editar) descending
                         select u.Id).FirstAsync();
        user.Nome = "Admin Teste";
        user.IsAdminRC = false;
    }

    private static ExportacaoDadosService CriarExportDados(IServiceScope scope, AppDbContext db, ITenantContext tenant, ICurrentUser user)
        => new(db, new ExportService(), scope.ServiceProvider.GetRequiredService<IFileStorageService>(),
            scope.ServiceProvider.GetRequiredService<IDateTimeProvider>(), scope.ServiceProvider.GetRequiredService<FichaService>(),
            tenant, user, scope.ServiceProvider.GetRequiredService<WebhookDispatcher>(),
            NullLogger<ExportacaoDadosService>.Instance, scope.ServiceProvider.GetRequiredService<IConfiguration>());

    private sealed class TempDataVazio : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }

    private static DefaultHttpContext HttpCtx(IServiceScope scope)
        => new() { RequestServices = scope.ServiceProvider };

    private static PermissionService CriarPerm(AppDbContext db, TesteCurrentUser user, DefaultHttpContext http)
        => new(db, user, new HttpContextAccessor { HttpContext = http });

    private static void PrepararController(ControllerBase c, DefaultHttpContext http)
    {
        c.ControllerContext = new ControllerContext { HttpContext = http };
        if (c is Controller comTemp) comTemp.TempData = new TempDataDictionary(http, new TempDataVazio());
    }

    private static async Task<ApplicationUser> CriarUsuarioComNivelAsync(IServiceScope scope, AppDbContext db, Guid empresaId,
        string nomeNivel, (string Entidade, bool Ver, bool Editar)[] perms, Guid[]? setores = null, string? senha = null, bool requer2fa = false, bool doisFatores = false)
    {
        var nomeNivelFinal = $"{nomeNivel} {Guid.NewGuid():N}";
        if (nomeNivelFinal.Length > 80) nomeNivelFinal = nomeNivelFinal[..80];
        var nivel = new NivelAcesso { EmpresaId = empresaId, Nome = nomeNivelFinal, TodosSetores = setores == null };
        foreach (var p in perms)
            nivel.Permissoes.Add(new NivelAcessoPermissao { EmpresaId = empresaId, NivelAcessoId = nivel.Id, Entidade = p.Entidade, Visualizar = p.Ver, Editar = p.Editar });
        foreach (var s in setores ?? Array.Empty<Guid>())
            nivel.Setores.Add(new NivelAcessoSetor { EmpresaId = empresaId, NivelAcessoId = nivel.Id, SetorId = s });
        db.NiveisAcesso.Add(nivel);
        await db.SaveChangesAsync();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var login = $"u{Guid.NewGuid().ToString("N")[..10]}";
        var u = new ApplicationUser
        {
            Id = Guid.CreateVersion7(), EmpresaId = empresaId, UserName = $"{empresaId:N}:{login}", Email = $"{login}@test.local",
            EmailConfirmed = true, NomeExibicao = $"Usu {nomeNivel}", TipoEscopo = TipoEscopoUsuario.Empresa, NivelAcessoId = nivel.Id,
            Ativo = true, Requer2FA = requer2fa, TwoFactorEnabled = doisFatores
        };
        var res = await users.CreateAsync(u, senha ?? "Senha@2026!");
        Assert.True(res.Succeeded, string.Join(" ", res.Errors.Select(e => e.Description)));
        return u;
    }

    private sealed class EmailFake : IEmailSenderService
    {
        public List<string> Enviados { get; } = new();
        public Func<string, bool> DeveFalhar { get; set; } = _ => false;
        public Task EnviarAsync(EmailMessage mensagem, CancellationToken ct = default)
        {
            if (DeveFalhar(mensagem.Para)) throw new InvalidOperationException("SMTP fake falhou para " + mensagem.Para);
            Enviados.Add(mensagem.Para);
            return Task.CompletedTask;
        }
    }

    private sealed class RecNotificacao : INotificacaoService
    {
        public List<TipoAlerta> Chamadas { get; } = new();
        public Task<int> DispararAsync(Guid empresaId, TipoAlerta tipo, string? contexto = null, CancellationToken ct = default, Guid? alertaId = null, bool ignorarDedup = false)
        {
            Chamadas.Add(tipo);
            return Task.FromResult(0);
        }
    }

    private sealed class EnvFake : IWebHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Development";
        public string ApplicationName { get; set; } = "Tests";
        public string WebRootPath { get; set; } = "";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class PdfCaptura : IPdfFichaGenerator
    {
        public FichaPdfModel? Modelo { get; private set; }
        public byte[] Gerar(FichaPdfModel modelo) { Modelo = modelo; return new byte[] { 1, 2, 3 }; }
        public byte[] RenderizarPng(FichaPdfModel modelo, int pagina = 1) => new byte[] { 1 };
    }

    // ------------------------------------------------------------------ BUG-133
    [Fact]
    public async Task Webhook_entrega_rejeita_ipv6_mapeado_e_ula()
    {
        var empresaId = _fx.EmpresaIdPorSlug("empresa-a");
        var (scope, _, _, db) = Abrir(empresaId);
        using var _ = scope;
        var sufixo = Guid.NewGuid().ToString("N")[..8];
        foreach (var url in new[] { "http://[::ffff:169.254.169.254]/hook", "http://[fc00::1]/hook" })
        {
            var wh = new Webhook { EmpresaId = empresaId, Nome = $"Wh133 {sufixo}", Url = url, Eventos = "retirada.criada", SegredoCriptografado = "x", Ativo = true };
            db.Webhooks.Add(wh);
            var entrega = new WebhookEntrega { EmpresaId = empresaId, WebhookId = wh.Id, Evento = "retirada.criada", PayloadJson = "{}", Status = StatusEnvio.Pendente };
            db.WebhookEntregas.Add(entrega);
            await db.SaveChangesAsync();
            var svc = scope.ServiceProvider.GetRequiredService<WebhookService>();
            await svc.ExecutarEntregaAsync(entrega.Id);
            db.ChangeTracker.Clear();
            var e2 = await db.WebhookEntregas.AsNoTracking().FirstAsync(x => x.Id == entrega.Id);
            Assert.Equal(StatusEnvio.Falha, e2.Status);
            Assert.Contains("rejeitada", e2.RespostaHttp ?? "", StringComparison.OrdinalIgnoreCase);
        }
    }

    // ------------------------------------------------------------------ BUG-131 / BUG-140(f)
    private static string CookieDoCabecalho(HttpContext http, string nome)
    {
        var setCookie = http.Response.Headers.SetCookie.ToString();
        foreach (var parte in setCookie.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            // o header usa vírgula entre cookies quando há mais de um
            foreach (var c in parte.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var i = c.IndexOf('=');
                if (i > 0 && c[..i].Trim() == nome) return c[(i + 1)..];
            }
        }
        return "";
    }

    [Fact]
    public async Task AdminRc_dois_fatores_falho_incrementa_lockout_e_audita()
    {
        using var scope = _fx.CriarEscopo();
        var tenant = (TesteTenantContext)scope.ServiceProvider.GetRequiredService<ITenantContext>();
        tenant.DefinirBypass(true);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var signIn = scope.ServiceProvider.GetRequiredService<SignInManager<ApplicationUser>>();
        var accessor = scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>();
        var login = $"rc{Guid.NewGuid().ToString("N")[..8]}";
        var rc = new ApplicationUser
        {
            Id = Guid.CreateVersion7(), UserName = "RC:" + login, Email = login + "@adminrc.local", EmailConfirmed = true,
            NomeExibicao = "AdminRC 2FA Teste", TipoEscopo = TipoEscopoUsuario.AdminRC, Ativo = true, TwoFactorEnabled = true
        };
        var criado = await users.CreateAsync(rc, "Senha@2026!");
        Assert.True(criado.Succeeded, string.Join(" ", criado.Errors.Select(e => e.Description)));

        var http1 = HttpCtx(scope);
        accessor.HttpContext = http1;
        var pre = await signIn.PasswordSignInAsync(rc, "Senha@2026!", false, true);
        Assert.True(pre.RequiresTwoFactor);

        var cookie2fa = CookieDoCabecalho(http1, "Identity.TwoFactorUserId");
        Assert.False(string.IsNullOrEmpty(cookie2fa), "cookie TwoFactorUserId não emitido: " + http1.Response.Headers.SetCookie);

        var http2 = HttpCtx(scope);
        http2.Request.Headers.Cookie = $"Identity.TwoFactorUserId={cookie2fa}";
        accessor.HttpContext = http2;

        var userAtual = (TesteCurrentUser)scope.ServiceProvider.GetRequiredService<ICurrentUser>();
        userAtual.Id = null;
        var audit = scope.ServiceProvider.GetRequiredService<IAuditService>();
        var admin = new AdminController(db, users, signIn, audit, userAtual);
        PrepararController(admin, http2);

        // BUG-131: antes GetUserAsync(User) retornava null e nada disto executava.
        var res = await admin.TwoFactor(new LoginVm { Codigo = "000000" });
        Assert.IsType<ViewResult>(res);

        db.ChangeTracker.Clear();
        var depois = await db.Users.AsNoTracking().FirstAsync(u => u.Id == rc.Id);
        Assert.Equal(1, depois.AccessFailedCount);
        var log = await db.AuditLogs.AsNoTracking().FirstOrDefaultAsync(a => a.Entidade == "AdminRC" && a.EntidadeId == rc.Id.ToString() && a.Acao == "Login 2FA falhou");
        Assert.NotNull(log);
    }

    [Fact]
    public async Task Tenant_dois_fatores_falho_incrementa_lockout_e_audita()
    {
        var empresaId = _fx.EmpresaIdPorSlug("empresa-a");
        var (scope, tenant, user, db) = Abrir(empresaId);
        using var _ = scope;
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var signIn = scope.ServiceProvider.GetRequiredService<SignInManager<ApplicationUser>>();
        var accessor = scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>();
        var conta = await CriarUsuarioComNivelAsync(scope, db, empresaId, "2fa", new[] { ("funcionarios", true, false) }, senha: "Senha@2026!", doisFatores: true);

        var http1 = HttpCtx(scope);
        accessor.HttpContext = http1;
        var pre = await signIn.PasswordSignInAsync(conta, "Senha@2026!", false, true);
        Assert.True(pre.RequiresTwoFactor);
        var cookie2fa = CookieDoCabecalho(http1, "Identity.TwoFactorUserId");
        Assert.False(string.IsNullOrEmpty(cookie2fa));

        var http2 = HttpCtx(scope);
        http2.Request.Headers.Cookie = $"Identity.TwoFactorUserId={cookie2fa}";
        accessor.HttpContext = http2;

        var ctrl = new AccountController(db, users, signIn, tenant, scope.ServiceProvider.GetRequiredService<IAuditService>(),
            scope.ServiceProvider.GetRequiredService<TokenService>(), new EmailFake(),
            scope.ServiceProvider.GetRequiredService<IConfiguration>(), NullLogger<AccountController>.Instance);
        PrepararController(ctrl, http2);

        var res = await ctrl.TwoFactor(new LoginVm { Codigo = "000000" });
        Assert.IsType<ViewResult>(res);

        db.ChangeTracker.Clear();
        var depois = await db.Users.AsNoTracking().FirstAsync(u => u.Id == conta.Id);
        Assert.Equal(1, depois.AccessFailedCount);
        var log = await db.AuditLogs.AsNoTracking().FirstOrDefaultAsync(a => a.Entidade == "Conta" && a.EntidadeId == conta.Id.ToString() && a.Acao == "Login 2FA falhou");
        Assert.NotNull(log);
    }

    // ------------------------------------------------------------------ BUG-132 (middleware admin) + melhoria 7
    [Fact]
    public async Task AdminRC_com_requer2fa_pendente_e_redirecionado_para_ativar_2fa()
    {
        using var scope = _fx.CriarEscopo();
        var tenant = (TesteTenantContext)scope.ServiceProvider.GetRequiredService<ITenantContext>();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var signIn = scope.ServiceProvider.GetRequiredService<SignInManager<ApplicationUser>>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var login = $"rc2fa{Guid.NewGuid().ToString("N")[..6]}";
        var rc = new ApplicationUser
        {
            Id = Guid.CreateVersion7(), UserName = "RC:" + login, Email = login + "@adminrc.local", EmailConfirmed = true,
            NomeExibicao = "AdminRC Flag", TipoEscopo = TipoEscopoUsuario.AdminRC, Ativo = true, Requer2FA = true, TwoFactorEnabled = false
        };
        Assert.True((await users.CreateAsync(rc, "Senha@2026!")).Succeeded);

        var nextChamado = false;
        var mw = new TenantResolutionMiddleware(_ => { nextChamado = true; return Task.CompletedTask; },
            scope.ServiceProvider.GetRequiredService<IConfiguration>(), NullLogger<TenantResolutionMiddleware>.Instance);
        var ctx = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        ctx.Request.Host = new HostString("localhost");
        ctx.Request.Path = "/admin";
        ctx.User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, rc.Id.ToString()) }, IdentityConstants.ApplicationScheme));

        // BUG-132: no host admin os flags de sessão do AdminRC passam a ser aplicados.
        await mw.InvokeAsync(ctx, db, tenant, signIn);
        Assert.False(nextChamado);
        Assert.Equal(302, ctx.Response.StatusCode);
        Assert.Equal("/conta/ativar-2fa", ctx.Response.Headers.Location.ToString());
    }

    [Fact]
    public async Task Middleware_aceita_host_com_ponto_final_e_libera_staticos_sem_bloquear_por_troca_de_senha()
    {
        var empresaId = _fx.EmpresaIdPorSlug("empresa-a");
        var (scope, tenant, _, db) = Abrir(empresaId);
        using var _ = scope;
        var signIn = scope.ServiceProvider.GetRequiredService<SignInManager<ApplicationUser>>();
        var cfg = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        var conta = await CriarUsuarioComNivelAsync(scope, db, empresaId, "TrocaSenha", new[] { ("funcionarios", true, false) });
        var chamadas = 0;
        var mw = new TenantResolutionMiddleware(_ => { chamadas++; return Task.CompletedTask; }, cfg, NullLogger<TenantResolutionMiddleware>.Instance);

        // host com ponto final resolve o tenant
        var ctx = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        ctx.Request.Host = new HostString("empresa-a.localhost.");
        ctx.Request.Path = "/";
        ctx.User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, conta.Id.ToString()) }, IdentityConstants.ApplicationScheme));
        await mw.InvokeAsync(ctx, db, tenant, signIn);
        Assert.Equal(1, chamadas);
        Assert.Equal(empresaId, tenant.EmpresaId);

        var u = await db.Users.FirstAsync(x => x.Id == conta.Id);
        u.DeveTrocarSenha = true;
        await db.SaveChangesAsync();

        // /sw.js não é redirecionado mesmo com DeveTrocarSenha
        var ctx2 = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        ctx2.Request.Host = new HostString("empresa-a.localhost");
        ctx2.Request.Path = "/sw.js";
        await mw.InvokeAsync(ctx2, db, tenant, signIn);
        Assert.Equal(2, chamadas);
        Assert.False(ctx2.Response.Headers.Location.Count > 0);

        // rota normal continua redirecionando para trocar senha
        var ctx3 = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        ctx3.Request.Host = new HostString("empresa-a.localhost");
        ctx3.Request.Path = "/funcionarios";
        ctx3.User = new DefaultHttpContext().User;
        ctx3.User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, conta.Id.ToString()) }, IdentityConstants.ApplicationScheme));
        await mw.InvokeAsync(ctx3, db, tenant, signIn);
        Assert.Equal(2, chamadas);
        Assert.Equal("/conta/trocar-senha", ctx3.Response.Headers.Location.ToString());
    }

    // ------------------------------------------------------------------ BUG-134
    [Fact]
    public async Task PontoEntrega_respeita_setores_na_fila_e_no_cancelamento()
    {
        var empresaId = _fx.EmpresaIdPorSlug("empresa-a");
        var (scope, tenant, user, db) = Abrir(empresaId);
        using var _ = scope;
        var sufixo = Guid.NewGuid().ToString("N")[..8];
        var setor1 = new Setor { EmpresaId = empresaId, Nome = $"SetorPE1 {sufixo}" };
        var setor2 = new Setor { EmpresaId = empresaId, Nome = $"SetorPE2 {sufixo}" };
        db.Setores.AddRange(setor1, setor2);
        var armazem = new Armazem { EmpresaId = empresaId, Nome = $"ArmPE {sufixo}", Tipo = TipoArmazem.PontoEntrega, Ativo = true };
        db.Armazens.Add(armazem);
        var f1 = new Funcionario { EmpresaId = empresaId, Nome = $"FuncPE1 {sufixo}", Matricula = $"PE1{sufixo}", Situacao = SituacaoFuncionario.Ativo, SetorId = setor1.Id };
        var f2 = new Funcionario { EmpresaId = empresaId, Nome = $"FuncPE2 {sufixo}", Matricula = $"PE2{sufixo}", Situacao = SituacaoFuncionario.Ativo, SetorId = setor2.Id };
        db.Funcionarios.AddRange(f1, f2);
        await db.SaveChangesAsync();
        var ponto = new PontoEntrega { EmpresaId = empresaId, Nome = $"PontoPE {sufixo}", ArmazemId = armazem.Id, Ativo = true };
        db.PontosEntrega.Add(ponto);
        await db.SaveChangesAsync();
        EntregaPendente NovaEntrega(Funcionario f) => new()
        {
            EmpresaId = empresaId, FuncionarioId = f.Id, ArmazemId = armazem.Id, PontoEntregaId = ponto.Id,
            OperadorUsuarioId = Guid.NewGuid(), Status = StatusEntregaPendente.AguardandoConfirmacao, Origem = OrigemEntrega.Online,
            CriadaEmUtc = DateTimeOffset.UtcNow, ExpiraEmUtc = DateTimeOffset.UtcNow.AddMinutes(20)
        };
        var e1 = NovaEntrega(f1); var e2 = NovaEntrega(f2);
        db.EntregasPendentes.AddRange(e1, e2);
        await db.SaveChangesAsync();

        var operador = await CriarUsuarioComNivelAsync(scope, db, empresaId, "OperadorSetor1",
            new[] { ("ponto_entrega", true, true) }, setores: new[] { setor1.Id });
        user.Id = operador.Id; user.Nome = "Operador Setor1";
        tenant.DefinirSetoresPermitidos(new[] { setor1.Id });

        var http = HttpCtx(scope);
        http.Items["PontoEntrega"] = ponto;
        var ctrl = new PontoEntregaController(db, tenant, user,
            scope.ServiceProvider.GetRequiredService<IDateTimeProvider>(), scope.ServiceProvider.GetRequiredService<IAuditService>(),
            CriarPerm(db, user, http), scope.ServiceProvider.GetRequiredService<IConfiguration>(),
            scope.ServiceProvider.GetRequiredService<IBiometriaService>(), scope.ServiceProvider.GetRequiredService<ITransacaoService>(),
            scope.ServiceProvider.GetRequiredService<IFaceBiometriaService>(), scope.ServiceProvider.GetRequiredService<IBiometriaTemplateProtector>(),
            scope.ServiceProvider.GetRequiredService<RetiradaPreparoService>(), new EnvFake());
        PrepararController(ctrl, http);

        var res = await ctrl.Index(default);
        var vm = Assert.IsType<PontoEntregaFilaVm>(Assert.IsType<ViewResult>(res).Model);
        Assert.Contains(vm.Entregas, e => e.Id == e1.Id);
        Assert.DoesNotContain(vm.Entregas, e => e.Id == e2.Id);

        // confirmar/comprovante de entrega de outro setor: não encontrada (escopo aplicado no carregamento)
        var comp = await ctrl.Comprovante(e2.Id, default);
        Assert.IsType<NotFoundResult>(comp);

        // cancelar entrega de outro setor: 403 (Negar)
        var cancel = await ctrl.Cancelar(e2.Id, default);
        var viewNegar = Assert.IsType<ViewResult>(cancel);
        Assert.Equal(403, http.Response.StatusCode);
        Assert.Contains("AcessoNegado", viewNegar.ViewName ?? "");
        db.ChangeTracker.Clear();
        Assert.Equal(StatusEntregaPendente.AguardandoConfirmacao, (await db.EntregasPendentes.AsNoTracking().FirstAsync(x => x.Id == e2.Id)).Status);
    }

    [Fact]
    public async Task Fichas_emitir_e_treinamentos_respeitam_setor()
    {
        var empresaId = _fx.EmpresaIdPorSlug("empresa-a");
        var (scope, tenant, user, db) = Abrir(empresaId);
        using var _ = scope;
        var sufixo = Guid.NewGuid().ToString("N")[..8];
        var setor1 = new Setor { EmpresaId = empresaId, Nome = $"SetorF1 {sufixo}" };
        var setor2 = new Setor { EmpresaId = empresaId, Nome = $"SetorF2 {sufixo}" };
        db.Setores.AddRange(setor1, setor2);
        var f1 = new Funcionario { EmpresaId = empresaId, Nome = $"FuncF1 {sufixo}", Matricula = $"F1{sufixo}", Situacao = SituacaoFuncionario.Ativo, SetorId = setor1.Id };
        var f2 = new Funcionario { EmpresaId = empresaId, Nome = $"FuncF2 {sufixo}", Matricula = $"F2{sufixo}", Situacao = SituacaoFuncionario.Ativo, SetorId = setor2.Id };
        db.Funcionarios.AddRange(f1, f2);
        await db.SaveChangesAsync();
        var trein = new Treinamento { EmpresaId = empresaId, Nome = $"Trein {sufixo}" };
        db.Treinamentos.Add(trein);
        await db.SaveChangesAsync();
        var r1 = new TreinamentoRegistro { EmpresaId = empresaId, TreinamentoId = trein.Id, FuncionarioId = f1.Id, Status = StatusRegistroTreinamento.Concluido, Origem = OrigemTreinamento.Web, DataHora = DateTimeOffset.UtcNow };
        var r2 = new TreinamentoRegistro { EmpresaId = empresaId, TreinamentoId = trein.Id, FuncionarioId = f2.Id, Status = StatusRegistroTreinamento.Concluido, Origem = OrigemTreinamento.Web, DataHora = DateTimeOffset.UtcNow };
        db.TreinamentoRegistros.AddRange(r1, r2);
        var modeloId = await db.ModelosFicha.Where(m => m.EmpresaId == empresaId).Select(m => m.Id).FirstAsync();
        var fe1 = new FichaEmitida { EmpresaId = empresaId, FuncionarioId = f1.Id, ModeloId = modeloId, CodigoVerificacao = $"EPI-F1{sufixo}", StorageKey = "k1", HashSha256 = "h1", EmitidoEmUtc = DateTimeOffset.UtcNow };
        var fe2 = new FichaEmitida { EmpresaId = empresaId, FuncionarioId = f2.Id, ModeloId = modeloId, CodigoVerificacao = $"EPI-F2{sufixo}", StorageKey = "k2", HashSha256 = "h2", EmitidoEmUtc = DateTimeOffset.UtcNow.AddSeconds(1) };
        db.FichasEmitidas.AddRange(fe1, fe2);
        await db.SaveChangesAsync();

        var operador = await CriarUsuarioComNivelAsync(scope, db, empresaId, "Setor1",
            new[] { ("modelos_ficha", true, true), ("funcionarios", true, true), ("treinamentos", true, true), ("fichas_emitidas", true, false) }, setores: new[] { setor1.Id });
        user.Id = operador.Id; user.Nome = "Operador Setor1";
        tenant.DefinirSetoresPermitidos(new[] { setor1.Id });
        var http = HttpCtx(scope);
        var perm = CriarPerm(db, user, http);

        var fichasCtrl = new FichasController(db, tenant, user, scope.ServiceProvider.GetRequiredService<IDateTimeProvider>(),
            scope.ServiceProvider.GetRequiredService<IAuditService>(), perm, scope.ServiceProvider.GetRequiredService<IConfiguration>(),
            scope.ServiceProvider.GetRequiredService<FichaService>(), scope.ServiceProvider.GetRequiredService<IFileStorageService>(),
            scope.ServiceProvider.GetRequiredService<IJobScheduler>(), scope.ServiceProvider.GetRequiredService<WebhookDispatcher>());
        PrepararController(fichasCtrl, http);
        var viewF = await fichasCtrl.Emitir(default);
        Assert.IsType<ViewResult>(viewF);
        var emitidas = (fichasCtrl.ViewData["Emitidas"] as System.Collections.IEnumerable)!.Cast<FichaEmitida>().ToList();
        Assert.Contains(emitidas, x => x.Id == fe1.Id);
        Assert.DoesNotContain(emitidas, x => x.Id == fe2.Id);

        var treinCtrl = new TreinamentosController(db, tenant, user, scope.ServiceProvider.GetRequiredService<IDateTimeProvider>(),
            scope.ServiceProvider.GetRequiredService<IAuditService>(), perm, scope.ServiceProvider.GetRequiredService<IConfiguration>(),
            scope.ServiceProvider.GetRequiredService<IFileStorageService>());
        PrepararController(treinCtrl, http);
        var viewT = await treinCtrl.Detalhe(trein.Id);
        Assert.IsType<ViewResult>(viewT);
        var registros = (treinCtrl.ViewData["Registros"] as System.Collections.IEnumerable)!.Cast<TreinamentoRegistro>().ToList();
        Assert.Contains(registros, x => x.Id == r1.Id);
        Assert.DoesNotContain(registros, x => x.Id == r2.Id);
        // excluir registro de outro setor → negado e registro preservado
        var excluiOutro = await treinCtrl.ExcluirRegistro(trein.Id, r2.Id, default);
        Assert.IsType<ViewResult>(excluiOutro);
        Assert.Equal(403, http.Response.StatusCode);
        db.ChangeTracker.Clear();
        Assert.NotNull(await db.TreinamentoRegistros.AsNoTracking().FirstOrDefaultAsync(x => x.Id == r2.Id));
    }

    // ------------------------------------------------------------------ BUG-138 / BUG-139
    [Fact]
    public async Task Trocas_nova_get_bloqueia_com_exigir_confirmacao()
    {
        var empresaId = _fx.EmpresaIdPorSlug("empresa-b");
        var (scope, tenant, user, db) = Abrir(empresaId, "empresa-b");
        using var _ = scope;
        await SetAdminAsync(db, user, empresaId);
        var cfgBio = await db.ConfiguracoesBiometria.FirstAsync(c => c.EmpresaId == empresaId);
        var original = cfgBio.ExigirConfirmacao;
        try
        {
            cfgBio.ExigirConfirmacao = true;
            await db.SaveChangesAsync();
            var http = HttpCtx(scope);
            var ctrl = new TrocasController(db, tenant, user, scope.ServiceProvider.GetRequiredService<IDateTimeProvider>(),
                scope.ServiceProvider.GetRequiredService<IAuditService>(), CriarPerm(db, user, http),
                scope.ServiceProvider.GetRequiredService<IConfiguration>(), scope.ServiceProvider.GetRequiredService<ITransacaoService>(),
                scope.ServiceProvider.GetRequiredService<ExportacaoDadosService>());
            PrepararController(ctrl, http);
            var res = await ctrl.Nova(null, null, default);
            var redirect = Assert.IsType<RedirectResult>(res);
            Assert.Equal("/trocas", redirect.Url);

            cfgBio.ExigirConfirmacao = false;
            await db.SaveChangesAsync();
            var res2 = await ctrl.Nova(null, null, default);
            Assert.IsType<ViewResult>(res2);
        }
        finally
        {
            cfgBio.ExigirConfirmacao = original;
            await db.SaveChangesAsync();
        }
    }

    [Fact]
    public async Task Exportacao_funcionarios_filtra_por_funcao()
    {
        var empresaId = _fx.EmpresaIdPorSlug("empresa-a");
        var (scope, tenant, _, db) = Abrir(empresaId);
        using var _ = scope;
        var sufixo = Guid.NewGuid().ToString("N")[..8];
        var funcaoA = new Funcao { EmpresaId = empresaId, Nome = $"FuncaoA {sufixo}" };
        var funcaoB = new Funcao { EmpresaId = empresaId, Nome = $"FuncaoB {sufixo}" };
        db.Funcoes.AddRange(funcaoA, funcaoB);
        var fA = new Funcionario { EmpresaId = empresaId, Nome = $"FuncFuncaoA {sufixo}", Matricula = $"FA{sufixo}", Situacao = SituacaoFuncionario.Ativo, FuncaoId = funcaoA.Id };
        var fB = new Funcionario { EmpresaId = empresaId, Nome = $"FuncFuncaoB {sufixo}", Matricula = $"FB{sufixo}", Situacao = SituacaoFuncionario.Ativo, FuncaoId = funcaoB.Id };
        db.Funcionarios.AddRange(fA, fB);
        await db.SaveChangesAsync();
        // BUG-139: FuncaoId precisa ser aplicado no QueryFuncionarios (ExportService real — o stub do fixture devolve vazio).
        var export = CriarExportDados(scope, db, tenant, scope.ServiceProvider.GetRequiredService<ICurrentUser>());
        var arq = await export.ExportarAsync(empresaId, "funcionarios", new RelatorioFiltro { FuncaoId = funcaoA.Id, Formato = (int)TipoExportacao.CsvLegado });
        var csv = Encoding.UTF8.GetString(arq.Bytes);
        Assert.Contains($"FuncFuncaoA {sufixo}", csv);
        Assert.DoesNotContain($"FuncFuncaoB {sufixo}", csv);
    }

    // ------------------------------------------------------------------ BUG-136 / BUG-137
    [Fact]
    public async Task Preparo_considera_troca_no_historico_e_filtra_supervisores_por_ponto_entrega()
    {
        var empresaId = _fx.EmpresaIdPorSlug("empresa-a");
        var (scope, _, _, db) = Abrir(empresaId);
        using var _ = scope;
        var sufixo = Guid.NewGuid().ToString("N")[..8];
        var setor = await db.Setores.FirstAsync(s => s.EmpresaId == empresaId);
        var armazem = new Armazem { EmpresaId = empresaId, Nome = $"ArmPrep {sufixo}", Tipo = TipoArmazem.Estoque, Ativo = true };
        db.Armazens.Add(armazem);
        var produto = new Produto { EmpresaId = empresaId, Nome = $"ProdPrep {sufixo}", TempoMaximoUsoDias = 30, PermiteDevolucao = true, Ativo = true };
        var tam = new ProdutoTamanho { EmpresaId = empresaId, ProdutoId = produto.Id, Nome = "Único", Codigo = "U1" };
        produto.Tamanhos.Add(tam);
        db.Produtos.Add(produto);
        var grupo = new Grupo { EmpresaId = empresaId, Nome = $"GrupoPrep {sufixo}" };
        grupo.Produtos.Add(new GrupoProduto { EmpresaId = empresaId, GrupoId = grupo.Id, ProdutoId = produto.Id, Quantidade = 1, PeriodoDias = 30 });
        db.Grupos.Add(grupo);
        var func = new Funcionario { EmpresaId = empresaId, Nome = $"FuncPrep {sufixo}", Matricula = $"MP{sufixo}", Situacao = SituacaoFuncionario.Ativo, SetorId = setor.Id, GrupoId = grupo.Id };
        db.Funcionarios.Add(func);
        await db.SaveChangesAsync();
        // Troca entregue há 60 dias com o produto novo (período de 30 dias → vencido).
        var troca = new Troca { EmpresaId = empresaId, FuncionarioId = func.Id, ArmazemId = armazem.Id, Status = StatusRetirada.Entregue, DataHora = DateTimeOffset.UtcNow.AddDays(-60) };
        troca.Itens.Add(new TrocaItem
        {
            EmpresaId = empresaId, TrocaId = troca.Id, ProdutoDevolvidoId = produto.Id, TamanhoDevolvidoId = tam.Id,
            ProdutoNovoId = produto.Id, TamanhoNovoId = tam.Id, Quantidade = 1, TotalUnidades = 1
        });
        db.Trocas.Add(troca);
        await db.SaveChangesAsync();

        // BUG-137: usuário com permissão só em produtos não pode aparecer como supervisor; com ponto_entrega aparece.
        var naoSupervisor = await CriarUsuarioComNivelAsync(scope, db, empresaId, "SoProdutos", new[] { ("produtos", true, true) });
        var supervisor = await CriarUsuarioComNivelAsync(scope, db, empresaId, "PontoEntrega", new[] { ("ponto_entrega", true, true) });
        var preparo = scope.ServiceProvider.GetRequiredService<RetiradaPreparoService>();
        var r = await preparo.PrepararAsync(func.Id, armazem.Id);
        var item = Assert.Single(r.Itens, i => i.Produto.Id == produto.Id);
        // BUG-136: status de uso considera a troca (antes ficava nulo/em dia).
        Assert.NotNull(item.UltimaRetirada);
        Assert.True(item.StatusUso == StatusUsoEpi.Vencido, $"StatusUso esperado Vencido, obtido {item.StatusUso}");
        Assert.Contains(r.Supervisores, s => s.Id == supervisor.Id);
        Assert.DoesNotContain(r.Supervisores, s => s.Id == naoSupervisor.Id);
    }

    // ------------------------------------------------------------------ BUG-126
    [Fact]
    public async Task Retiradas_simultaneas_do_mesmo_funcionario_respeitam_R05()
    {
        var empresaId = _fx.EmpresaIdPorSlug("empresa-a");
        Guid funcId, produtoId, tamId, armazemId;
        {
            var (scope, _, user, db) = Abrir(empresaId);
            using var _ = scope;
            var bio = scope.ServiceProvider.GetRequiredService<IBiometriaService>();
            var cfg = await bio.ObterConfigAsync(empresaId);
            if (cfg.ExigirConfirmacao) await bio.SalvarConfigAsync(false, cfg.LimiarSimilaridade, cfg.ExigirVivacidade, cfg.PermitirFallbackSenha, cfg.PermitirFallbackSupervisor);
            await SetAdminAsync(db, user, empresaId);
            var sufixo = Guid.NewGuid().ToString("N")[..8];
            var setorId = await db.Setores.Where(s => s.EmpresaId == empresaId).Select(s => s.Id).FirstAsync();
            var armazem = new Armazem { EmpresaId = empresaId, Nome = $"Arm126 {sufixo}", Tipo = TipoArmazem.Estoque, Ativo = true };
            db.Armazens.Add(armazem);
            var produto = new Produto { EmpresaId = empresaId, Nome = $"Prod126 {sufixo}", TempoMaximoUsoDias = 180, PermiteDevolucao = true, Ativo = true };
            var tam = new ProdutoTamanho { EmpresaId = empresaId, ProdutoId = produto.Id, Nome = "Único", Codigo = "U1" };
            produto.Tamanhos.Add(tam);
            db.Produtos.Add(produto);
            var grupo = new Grupo { EmpresaId = empresaId, Nome = $"Grupo126 {sufixo}" };
            grupo.Produtos.Add(new GrupoProduto { EmpresaId = empresaId, GrupoId = grupo.Id, ProdutoId = produto.Id, Quantidade = 1, PeriodoDias = 180 });
            db.Grupos.Add(grupo);
            var func = new Funcionario { EmpresaId = empresaId, Nome = $"Func126 {sufixo}", Matricula = $"M126C{sufixo}", Situacao = SituacaoFuncionario.Ativo, SetorId = setorId, GrupoId = grupo.Id };
            db.Funcionarios.Add(func);
            await db.SaveChangesAsync();
            db.SaldosEstoque.Add(new SaldoEstoque { EmpresaId = empresaId, ArmazemId = armazem.Id, ProdutoId = produto.Id, TamanhoId = tam.Id, CertificadoId = null, Quantidade = 10 });
            await db.SaveChangesAsync();
            funcId = func.Id; produtoId = produto.Id; tamId = tam.Id; armazemId = armazem.Id;
        }

        async Task<OperacaoResultado> TentarAsync(IServiceScope s)
        {
            var tr = s.ServiceProvider.GetRequiredService<ITransacaoService>();
            var usr = (TesteCurrentUser)s.ServiceProvider.GetRequiredService<ICurrentUser>();
            usr.Id = null;
            return await tr.RegistrarRetiradaAsync(new RetiradaInput
            {
                FuncionarioId = funcId, ArmazemId = armazemId,
                Itens = { new RetiradaItemInput { ProdutoId = produtoId, TamanhoId = tamId, Quantidade = 1 } }
            });
        }

        using var s1 = _fx.CriarEscopo();
        using var s2 = _fx.CriarEscopo();
        ((TesteTenantContext)s1.ServiceProvider.GetRequiredService<ITenantContext>()).DefinirEmpresa(empresaId, "empresa-a", "A", null);
        ((TesteTenantContext)s2.ServiceProvider.GetRequiredService<ITenantContext>()).DefinirEmpresa(empresaId, "empresa-a", "A", null);
        ((TesteCurrentUser)s1.ServiceProvider.GetRequiredService<ICurrentUser>()).Id = null;
        ((TesteCurrentUser)s2.ServiceProvider.GetRequiredService<ICurrentUser>()).Id = null;

        var resultados = await Task.WhenAll(TentarAsync(s1), TentarAsync(s2));
        // BUG-126: lock por funcionário antes da validação → exatamente 1 passa; a outra vê a R05.
        Assert.Equal(1, resultados.Count(r => r.Ok));
        var falha = resultados.Single(r => !r.Ok);
        Assert.Contains("período mínimo", falha.Mensagem ?? "", StringComparison.OrdinalIgnoreCase);
    }

    // ------------------------------------------------------------------ BUG-124
    [Fact]
    public async Task Job_recalcular_tempo_uso_nao_dispara_alerta_e_diario_dispara()
    {
        var empresaId = _fx.EmpresaIdPorSlug("empresa-a");
        using var scope = _fx.CriarEscopo();
        var tenant = (TesteTenantContext)scope.ServiceProvider.GetRequiredService<ITenantContext>();
        tenant.DefinirEmpresa(empresaId, "empresa-a", "A", null);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var rec = new RecNotificacao();
        var cfg = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        var jobs = new ExportacaoJobs(db, scope.ServiceProvider.GetRequiredService<ExportacaoDadosService>(),
            scope.ServiceProvider.GetRequiredService<ITransacaoService>(), rec,
            scope.ServiceProvider.GetRequiredService<WebhookService>(), tenant, NullLogger<ExportacaoJobs>.Instance);

        await jobs.RecalcularTempoUso(empresaId);
        Assert.Empty(rec.Chamadas); // BUG-124: recálculo não envia alerta

        tenant.DefinirBypass(false);
        var manut = new ManutencaoJobs(db, scope.ServiceProvider.GetRequiredService<ITransacaoService>(), rec, cfg, NullLogger<ManutencaoJobs>.Instance, tenant);
        await manut.ExecutarDiario();
        Assert.Contains(TipoAlerta.TempoMaximoUso, rec.Chamadas); // o diário continua enviando
    }

    // ------------------------------------------------------------------ BUG-143
    [Fact]
    public async Task Webhook_auditoria_omite_segredo_criptografado()
    {
        var empresaId = _fx.EmpresaIdPorSlug("empresa-a");
        var (scope, _, _, db) = Abrir(empresaId);
        using var _ = scope;
        var sufixo = Guid.NewGuid().ToString("N")[..8];
        var wh = new Webhook { EmpresaId = empresaId, Nome = $"WhAud {sufixo}", Url = "https://93.184.216.34/h", Eventos = "retirada.criada", SegredoCriptografado = "CIFRA-SECRETA-143", Ativo = true };
        db.Webhooks.Add(wh);
        await db.SaveChangesAsync();
        var log = await db.AuditLogs.AsNoTracking().FirstOrDefaultAsync(a => a.Entidade == "Webhook" && a.EntidadeId == wh.Id.ToString() && a.Acao == "Criar");
        Assert.NotNull(log);
        Assert.DoesNotContain("SegredoCriptografado", log!.DadosDepois ?? "");
        Assert.DoesNotContain("CIFRA-SECRETA-143", log.DadosDepois ?? "");
    }

    // ------------------------------------------------------------------ BUG-140 (b/d) + rate-limit attributes
    [Fact]
    public async Task Usuarios_alternar_ativo_gira_security_stamp_e_zera_acesso_web()
    {
        var empresaId = _fx.EmpresaIdPorSlug("empresa-a");
        var (scope, tenant, user, db) = Abrir(empresaId);
        using var _ = scope;
        await SetAdminAsync(db, user, empresaId);
        var func = new Funcionario { EmpresaId = empresaId, Nome = $"FuncAlt {Guid.NewGuid():N}"[..30], Matricula = $"ALT{Guid.NewGuid():N}"[..16], Situacao = SituacaoFuncionario.Ativo, AcessoWeb = true };
        db.Funcionarios.Add(func);
        await db.SaveChangesAsync();
        var alvo = await CriarUsuarioComNivelAsync(scope, db, empresaId, "Alvo", new[] { ("funcionarios", true, false) });
        var u = await db.Users.FirstAsync(x => x.Id == alvo.Id);
        u.FuncionarioId = func.Id;
        await db.SaveChangesAsync();
        var stampAntes = u.SecurityStamp;

        var http = HttpCtx(scope);
        var ctrl = new UsuariosController(db, tenant, user, scope.ServiceProvider.GetRequiredService<IDateTimeProvider>(),
            scope.ServiceProvider.GetRequiredService<IAuditService>(), CriarPerm(db, user, http),
            scope.ServiceProvider.GetRequiredService<IConfiguration>(),
            scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>(),
            scope.ServiceProvider.GetRequiredService<SignInManager<ApplicationUser>>(),
            scope.ServiceProvider.GetRequiredService<TokenService>(), new EmailFake(), NullLogger<UsuariosController>.Instance);
        PrepararController(ctrl, http);
        var res = await ctrl.AlternarAtivo(alvo.Id, default);
        Assert.IsType<RedirectResult>(res);

        db.ChangeTracker.Clear();
        var depois = await db.Users.AsNoTracking().FirstAsync(x => x.Id == alvo.Id);
        Assert.False(depois.Ativo);
        Assert.NotEqual(stampAntes, depois.SecurityStamp);
        var f = await db.Funcionarios.AsNoTracking().FirstAsync(x => x.Id == func.Id);
        Assert.False(f.AcessoWeb);
    }

    [Fact]
    public async Task Redefinir_senha_recusa_conta_inativa()
    {
        var empresaId = _fx.EmpresaIdPorSlug("empresa-a");
        var (scope, tenant, _, db) = Abrir(empresaId);
        using var _ = scope;
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var conta = await CriarUsuarioComNivelAsync(scope, db, empresaId, "Inativo", new[] { ("funcionarios", true, false) }, senha: "Original@2026!");
        var ent = await db.Users.FirstAsync(x => x.Id == conta.Id);
        ent.Ativo = false;
        await db.SaveChangesAsync();
        var tokens = scope.ServiceProvider.GetRequiredService<TokenService>();
        var token = await tokens.CriarAsync(empresaId, conta.Id, TipoTokenUsuario.Redefinicao);

        var http = HttpCtx(scope);
        var ctrl = new AccountController(db, users, scope.ServiceProvider.GetRequiredService<SignInManager<ApplicationUser>>(), tenant,
            scope.ServiceProvider.GetRequiredService<IAuditService>(), tokens, new EmailFake(),
            scope.ServiceProvider.GetRequiredService<IConfiguration>(), NullLogger<AccountController>.Instance);
        PrepararController(ctrl, http);
        var res = await ctrl.RedefinirSenha(token, conta.Email!, "NovaSenha@2026!", "NovaSenha@2026!");
        Assert.IsType<ViewResult>(res);
        Assert.Contains("inativa", ctrl.ViewData["Erro"]?.ToString() ?? "", StringComparison.OrdinalIgnoreCase);
        db.ChangeTracker.Clear();
        var depois = await db.Users.AsNoTracking().FirstAsync(x => x.Id == conta.Id);
        Assert.True(await users.CheckPasswordAsync(depois, "Original@2026!"));
    }

    [Fact]
    public void Rate_limit_transacoes_e_redefinir_senha_tem_politicas_proprias()
    {
        // BUG-125: ações de transação usam "transacoes", não "login".
        foreach (var m in new[]
        {
            typeof(RetiradasController).GetMethod("Registrar", new[] { typeof(Guid), typeof(Guid), typeof(string), typeof(IFormCollection), typeof(CancellationToken) }),
            typeof(DevolucoesController).GetMethod("Registrar", new[] { typeof(Guid), typeof(Guid), typeof(string), typeof(IFormCollection), typeof(CancellationToken) }),
            typeof(TrocasController).GetMethod("Registrar", new[] { typeof(Guid), typeof(Guid), typeof(string), typeof(IFormCollection), typeof(CancellationToken) })
        })
        {
            Assert.NotNull(m);
            var attr = m!.GetCustomAttributes(typeof(EnableRateLimitingAttribute), false).OfType<EnableRateLimitingAttribute>().SingleOrDefault();
            Assert.NotNull(attr);
            Assert.Equal("transacoes", attr!.PolicyName);
        }
        // BUG-140(a): reset de senha e convite com rate-limit.
        foreach (var m in new[]
        {
            typeof(AccountController).GetMethod("RedefinirSenha", new[] { typeof(string), typeof(string), typeof(string), typeof(string) }),
            typeof(AccountController).GetMethod("Convite", new[] { typeof(string), typeof(string), typeof(string), typeof(string) })
        })
        {
            Assert.NotNull(m);
            var attr = m!.GetCustomAttributes(typeof(EnableRateLimitingAttribute), false).OfType<EnableRateLimitingAttribute>().SingleOrDefault();
            Assert.NotNull(attr);
            Assert.Equal("login", attr!.PolicyName);
        }
    }

    // ------------------------------------------------------------------ BUG-147 (notificações, bypass, CIDR)
    [Fact]
    public async Task Notificacao_dedup_por_destinatario_e_disparo_manual_do_alerta()
    {
        var empresaId = _fx.EmpresaIdPorSlug("empresa-a");
        var (scope, _, _, db) = Abrir(empresaId);
        using var _ = scope;
        var sufixo = Guid.NewGuid().ToString("N")[..8];
        var produto = new Produto { EmpresaId = empresaId, Nome = $"ProdNotif {sufixo}", TempoMaximoUsoDias = 30, EstoqueMinimo = 5, Ativo = true };
        produto.Tamanhos.Add(new ProdutoTamanho { EmpresaId = empresaId, ProdutoId = produto.Id, Nome = "Único", Codigo = "U1" });
        db.Produtos.Add(produto);
        var armazem = new Armazem { EmpresaId = empresaId, Nome = $"ArmNotif {sufixo}", Tipo = TipoArmazem.Estoque, Ativo = true };
        db.Armazens.Add(armazem);
        await db.SaveChangesAsync();
        db.SaldosEstoque.Add(new SaldoEstoque { EmpresaId = empresaId, ArmazemId = armazem.Id, ProdutoId = produto.Id, TamanhoId = produto.Tamanhos[0].Id, Quantidade = 0, EstoqueMinimo = 5 });
        var alerta = new AlertaNotificacao { EmpresaId = empresaId, Nome = $"AlertaNotif {sufixo}", Tipo = TipoAlerta.EstoqueBaixo, Ativo = true };
        alerta.Destinatarios.Add(new AlertaNotificacaoDestinatario { EmpresaId = empresaId, AlertaId = alerta.Id, Email = $"a{sufixo}@x.com" });
        alerta.Destinatarios.Add(new AlertaNotificacaoDestinatario { EmpresaId = empresaId, AlertaId = alerta.Id, Email = $"b{sufixo}@x.com" });
        db.AlertasNotificacao.Add(alerta);
        var alerta2 = new AlertaNotificacao { EmpresaId = empresaId, Nome = $"AlertaNotif2 {sufixo}", Tipo = TipoAlerta.EstoqueBaixo, Ativo = true };
        alerta2.Destinatarios.Add(new AlertaNotificacaoDestinatario { EmpresaId = empresaId, AlertaId = alerta2.Id, Email = $"c{sufixo}@x.com" });
        db.AlertasNotificacao.Add(alerta2);
        await db.SaveChangesAsync();

        var email = new EmailFake { DeveFalhar = para => para.StartsWith("b" + sufixo) };
        var svc = new NotificacaoService(db, email, scope.ServiceProvider.GetRequiredService<IDateTimeProvider>());

        var e1 = await svc.DispararAsync(empresaId, TipoAlerta.EstoqueBaixo, "ctx", default, alertaId: alerta.Id);
        Assert.Equal(1, e1);
        Assert.Contains($"a{sufixo}@x.com", email.Enviados);
        Assert.DoesNotContain($"b{sufixo}@x.com", email.Enviados);

        // retry: só reenvia ao destinatário que falhou (não reenvia ao 1º) — BUG-147
        email.DeveFalhar = _ => false;
        var e2 = await svc.DispararAsync(empresaId, TipoAlerta.EstoqueBaixo, "ctx", default, alertaId: alerta.Id);
        Assert.Equal(1, e2);
        Assert.Equal(1, email.Enviados.Count(x => x == $"a{sufixo}@x.com"));
        Assert.Equal(1, email.Enviados.Count(x => x == $"b{sufixo}@x.com"));
        // não disparou o outro alerta do mesmo tipo
        Assert.DoesNotContain($"c{sufixo}@x.com", email.Enviados);

        // disparo manual ignora dedup e restringe ao alerta escolhido
        var e3 = await svc.DispararAsync(empresaId, TipoAlerta.EstoqueBaixo, "manual", default, alertaId: alerta2.Id, ignorarDedup: true);
        Assert.Equal(1, e3);
        Assert.Contains($"c{sufixo}@x.com", email.Enviados);
        var e4 = await svc.DispararAsync(empresaId, TipoAlerta.EstoqueBaixo, "manual", default, alertaId: alerta2.Id, ignorarDedup: true);
        Assert.Equal(1, e4);
        Assert.Equal(2, email.Enviados.Count(x => x == $"c{sufixo}@x.com"));
    }

    [Fact]
    public async Task EntregarWebhook_inexistente_nao_deixa_bypass_ligado()
    {
        using var scope = _fx.CriarEscopo();
        var tenant = (TesteTenantContext)scope.ServiceProvider.GetRequiredService<ITenantContext>();
        tenant.DefinirEmpresa(_fx.EmpresaIdPorSlug("empresa-a"), "empresa-a", "A", null);
        var jobs = new ExportacaoJobs(scope.ServiceProvider.GetRequiredService<AppDbContext>(),
            scope.ServiceProvider.GetRequiredService<ExportacaoDadosService>(),
            scope.ServiceProvider.GetRequiredService<ITransacaoService>(), new RecNotificacao(),
            scope.ServiceProvider.GetRequiredService<WebhookService>(), tenant, NullLogger<ExportacaoJobs>.Instance);
        await jobs.EntregarWebhook(Guid.NewGuid());
        Assert.False(tenant.Bypass);
    }

    [Fact]
    public async Task CriarChave_rejeita_cidr_ipv4_com_prefixo_invalido()
    {
        var empresaId = _fx.EmpresaIdPorSlug("empresa-a");
        var (scope, tenant, user, db) = Abrir(empresaId);
        using var _ = scope;
        await SetAdminAsync(db, user, empresaId);
        var http = HttpCtx(scope);
        var ctrl = new IntegracaoApiController(db, tenant, user, scope.ServiceProvider.GetRequiredService<IDateTimeProvider>(),
            scope.ServiceProvider.GetRequiredService<IAuditService>(), CriarPerm(db, user, http),
            scope.ServiceProvider.GetRequiredService<IConfiguration>(), scope.ServiceProvider.GetRequiredService<ISecretProtector>());
        PrepararController(ctrl, http);
        var nome = "ChaveCidr " + Guid.NewGuid().ToString("N")[..6];
        var res = await ctrl.CriarChave(nome, null, "10.0.0.0/99", default);
        Assert.IsType<RedirectResult>(res);
        Assert.False(await db.ApiChaves.IgnoreQueryFilters().AnyAsync(k => k.Nome == nome));
        var ok = await ctrl.CriarChave(nome, null, "10.0.0.0/8, 203.0.113.5, 2001:db8::/32", default);
        Assert.IsType<RedirectResult>(ok);
        Assert.True(await db.ApiChaves.IgnoreQueryFilters().AnyAsync(k => k.Nome == nome));
        Assert.Contains("10.0.0.0/8", (await db.ApiChaves.IgnoreQueryFilters().FirstAsync(k => k.Nome == nome)).IpsPermitidos ?? "");
    }

    // ------------------------------------------------------------------ BUG-146
    [Fact]
    public async Task Produtos_excluir_tamanho_e_certificado_checam_troca_e_importacao_preserva_colunas()
    {
        var empresaId = _fx.EmpresaIdPorSlug("empresa-a");
        var (scope, tenant, user, db) = Abrir(empresaId);
        using var _ = scope;
        await SetAdminAsync(db, user, empresaId);
        var sufixo = Guid.NewGuid().ToString("N")[..8];
        var setor = await db.Setores.FirstAsync(s => s.EmpresaId == empresaId);
        var armazem = new Armazem { EmpresaId = empresaId, Nome = $"Arm146 {sufixo}", Tipo = TipoArmazem.Estoque, Ativo = true };
        db.Armazens.Add(armazem);
        var produto = new Produto { EmpresaId = empresaId, Nome = $"Prod146 {sufixo}", TempoMaximoUsoDias = 90, PermiteDevolucao = false, EstoqueMinimo = 7, UnidadeMedida = "PAR", UnidadesPorEmbalagem = 5, Ativo = true };
        var tamUsado = new ProdutoTamanho { EmpresaId = empresaId, ProdutoId = produto.Id, Nome = "Único", Codigo = "U1" };
        var tamLivre = new ProdutoTamanho { EmpresaId = empresaId, ProdutoId = produto.Id, Nome = "Livre", Codigo = "L1" };
        var certUsado = new ProdutoCertificado { EmpresaId = empresaId, ProdutoId = produto.Id, Nome = "CA", Numero = $"CA146 {sufixo}" };
        produto.Tamanhos.AddRange(new[] { tamUsado, tamLivre });
        produto.Certificados.Add(certUsado);
        db.Produtos.Add(produto);
        var func = new Funcionario { EmpresaId = empresaId, Nome = $"Func146 {sufixo}", Matricula = $"M146{sufixo}", Situacao = SituacaoFuncionario.Ativo, SetorId = setor.Id };
        db.Funcionarios.Add(func);
        await db.SaveChangesAsync();
        var troca = new Troca { EmpresaId = empresaId, FuncionarioId = func.Id, ArmazemId = armazem.Id, Status = StatusRetirada.Entregue, DataHora = DateTimeOffset.UtcNow };
        troca.Itens.Add(new TrocaItem
        {
            EmpresaId = empresaId, TrocaId = troca.Id, ProdutoDevolvidoId = produto.Id, TamanhoDevolvidoId = tamUsado.Id, CertificadoDevolvidoId = certUsado.Id,
            ProdutoNovoId = produto.Id, TamanhoNovoId = tamUsado.Id, CertificadoNovoId = certUsado.Id, Quantidade = 1, TotalUnidades = 1
        });
        db.Trocas.Add(troca);
        await db.SaveChangesAsync();

        var http = HttpCtx(scope);
        var ctrl = new ProdutosController(db, tenant, user, scope.ServiceProvider.GetRequiredService<IDateTimeProvider>(),
            scope.ServiceProvider.GetRequiredService<IAuditService>(), CriarPerm(db, user, http),
            scope.ServiceProvider.GetRequiredService<IConfiguration>(), scope.ServiceProvider.GetRequiredService<IFileStorageService>(),
            new ImportService(), scope.ServiceProvider.GetRequiredService<ExportacaoDadosService>());
        PrepararController(ctrl, http);

        await ctrl.ExcluirTamanho(produto.Id, tamUsado.Id, default);
        await ctrl.ExcluirCertificado(produto.Id, certUsado.Id, default);
        db.ChangeTracker.Clear();
        var tamDepois = await db.ProdutoTamanhos.IgnoreQueryFilters().FirstAsync(t => t.Id == tamUsado.Id);
        Assert.Null(tamDepois.ExcluidoEmUtc);
        var certDepois = await db.ProdutoCertificados.IgnoreQueryFilters().FirstAsync(c => c.Id == certUsado.Id);
        Assert.Null(certDepois.ExcluidoEmUtc);
        // tamanho livre continua podendo ser excluído (soft delete)
        await ctrl.ExcluirTamanho(produto.Id, tamLivre.Id, default);
        db.ChangeTracker.Clear();
        Assert.NotNull((await db.ProdutoTamanhos.IgnoreQueryFilters().FirstAsync(t => t.Id == tamLivre.Id)).ExcluidoEmUtc);

        // importação atualizar só altera colunas presentes e audita (BUG-146)
        var csv = $"Nome;TempoMaximoUsoDias\n{produto.Nome};120\n";
        var bytes = Encoding.UTF8.GetBytes(csv);
        var arq = new FormFile(new MemoryStream(bytes), 0, bytes.Length, "arquivo", "produtos.csv");
        var resImp = await ctrl.Importar(arq, "atualizar", false, default);
        Assert.IsType<RedirectResult>(resImp);
        db.ChangeTracker.Clear();
        var p = await db.Produtos.AsNoTracking().FirstAsync(x => x.Id == produto.Id);
        Assert.Equal(120, p.TempoMaximoUsoDias);
        Assert.Equal(7, p.EstoqueMinimo);
        Assert.False(p.PermiteDevolucao);
        Assert.Equal("PAR", p.UnidadeMedida);
        Assert.Equal(5, p.UnidadesPorEmbalagem);
        Assert.True(await db.AuditLogs.AsNoTracking().AnyAsync(a => a.Entidade == "Produtos" && a.Acao == "Importar"));
    }

    // ------------------------------------------------------------------ BUG-148
    [Fact]
    public async Task Ficha_e_exportacao_de_trocas_exibem_autorizacao_r03()
    {
        var empresaId = _fx.EmpresaIdPorSlug("empresa-a");
        var (scope, tenant, _, db) = Abrir(empresaId);
        using var _ = scope;
        var sufixo = Guid.NewGuid().ToString("N")[..8];
        var setor = await db.Setores.FirstAsync(s => s.EmpresaId == empresaId);
        var armazem = new Armazem { EmpresaId = empresaId, Nome = $"Arm148 {sufixo}", Tipo = TipoArmazem.Estoque, Ativo = true };
        db.Armazens.Add(armazem);
        var produto = new Produto { EmpresaId = empresaId, Nome = $"Prod148 {sufixo}", TempoMaximoUsoDias = 30, PermiteDevolucao = true, Ativo = true };
        var tam = new ProdutoTamanho { EmpresaId = empresaId, ProdutoId = produto.Id, Nome = "Único", Codigo = "U1" };
        produto.Tamanhos.Add(tam);
        db.Produtos.Add(produto);
        var func = new Funcionario { EmpresaId = empresaId, Nome = $"Func148 {sufixo}", Matricula = $"M148{sufixo}", Situacao = SituacaoFuncionario.Ativo, SetorId = setor.Id };
        db.Funcionarios.Add(func);
        await db.SaveChangesAsync();
        var troca = new Troca { EmpresaId = empresaId, FuncionarioId = func.Id, ArmazemId = armazem.Id, Status = StatusRetirada.Entregue, DataHora = DateTimeOffset.UtcNow.AddDays(-1) };
        troca.Itens.Add(new TrocaItem
        {
            EmpresaId = empresaId, TrocaId = troca.Id, ProdutoDevolvidoId = produto.Id, TamanhoDevolvidoId = tam.Id,
            ProdutoNovoId = produto.Id, TamanhoNovoId = tam.Id, Quantidade = 1, TotalUnidades = 1,
            TamanhoAutorizado = true, AutorizadoPor = "Sup Ficha", MotivoAutorizacao = "tamanho divergente"
        });
        db.Trocas.Add(troca);
        await db.SaveChangesAsync();

        var pdf = new PdfCaptura();
        var ficha = new FichaService(db, pdf, scope.ServiceProvider.GetRequiredService<IFileStorageService>(),
            scope.ServiceProvider.GetRequiredService<IDateTimeProvider>(), scope.ServiceProvider.GetRequiredService<IConfiguration>());
        await ficha.GerarAsync(empresaId, func.Id, null, null, null, null, null, emitir: false);
        Assert.NotNull(pdf.Modelo);
        var linha = Assert.Single(pdf.Modelo!.Movimentacoes, l => l.Tipo == "Troca");
        Assert.Contains("Sup Ficha", linha.Autorizacao);
        Assert.Contains("tamanho divergente", linha.Autorizacao);

        var export = CriarExportDados(scope, db, tenant, scope.ServiceProvider.GetRequiredService<ICurrentUser>());
        var arq = await export.ExportarAsync(empresaId, "trocas", new RelatorioFiltro { FuncionarioId = func.Id, Formato = (int)TipoExportacao.CsvLegado });
        var csv = Encoding.UTF8.GetString(arq.Bytes);
        Assert.Contains("Tamanho Autorizado", csv);
        Assert.Contains("Sup Ficha", csv);
        Assert.Contains("tamanho divergente", csv);
    }
}
