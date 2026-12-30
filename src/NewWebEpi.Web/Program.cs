using System.Net;
using System.Text.Json;
using System.Threading.RateLimiting;
using Hangfire;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.EntityFrameworkCore;
using Microsoft.Net.Http.Headers;
using NewWebEpi.Application;
using NewWebEpi.Infrastructure;
using NewWebEpi.Infrastructure.Identity;
using NewWebEpi.Infrastructure.Jobs;
using NewWebEpi.Infrastructure.Pdf;
using NewWebEpi.Infrastructure.Persistence;
using NewWebEpi.Infrastructure.Services;
using NewWebEpi.Web.Infrastructure;
using NewWebEpi.Web.Middleware;
using NewWebEpi.Web.Services;
using QuestPDF.Infrastructure;
using Serilog;

QuestPDF.Settings.License = LicenseType.Community;

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog((ctx, lc) => lc
    .ReadFrom.Configuration(ctx.Configuration)
    .Enrich.FromLogContext()
    .WriteTo.Console()
    .WriteTo.File(Path.Combine("logs", "web-.log"), rollingInterval: RollingInterval.Day, retainedFileCountLimit: 7));

builder.Services.AddInfrastructure(builder.Configuration, builder.Environment);
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, HttpContextCurrentUser>();
builder.Services.AddScoped<PermissionService>();
builder.Services.AddScoped<PontoEntregaDeviceFilter>();

var keysPath = builder.Configuration["DataProtection:KeysPath"] ?? Path.Combine(AppContext.BaseDirectory, "App_Data", "keys");
Directory.CreateDirectory(keysPath);
var dpBuilder = builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(keysPath))
    .SetApplicationName("NewWebEpi");
// BUG-076: protege o key-ring com certificado quando configurado (thumbprint em DataProtection:CertificateThumbprint).
var dpCertThumb = (builder.Configuration["DataProtection:CertificateThumbprint"] ?? "").Trim();
if (!string.IsNullOrWhiteSpace(dpCertThumb))
{
    using var store = new System.Security.Cryptography.X509Certificates.X509Store(
        System.Security.Cryptography.X509Certificates.StoreName.My, System.Security.Cryptography.X509Certificates.StoreLocation.LocalMachine);
    store.Open(System.Security.Cryptography.X509Certificates.OpenFlags.ReadOnly);
    var cert = store.Certificates.Find(System.Security.Cryptography.X509Certificates.X509FindType.FindByThumbprint, dpCertThumb.Replace(" ", ""), false)
        .OfType<System.Security.Cryptography.X509Certificates.X509Certificate2>().FirstOrDefault();
    if (cert == null) throw new InvalidOperationException($"Certificado Data Protection ({dpCertThumb}) não encontrado na loja LocalMachine/My.");
    dpBuilder.ProtectKeysWithCertificate(cert);
    Log.Information("Data Protection: key-ring protegido com certificado {Thumb}.", dpCertThumb);
}
else if (builder.Environment.IsProduction())
{
    Log.Warning("Data Protection sem certificado (DataProtection:CertificateThumbprint vazio): key-ring em texto no volume. Configure o certificado em produção.");
}
builder.Services.AddSingleton<ISecretProtector, DataProtectionSecretProtector>();
builder.Services.AddSingleton<IBiometriaTemplateProtector, DataProtectionBiometriaTemplateProtector>();

builder.Services.AddIdentity<ApplicationUser, IdentityRole<Guid>>(o =>
{
    o.Password.RequiredLength = 10;
    o.Password.RequireUppercase = true;
    o.Password.RequireLowercase = true;
    o.Password.RequireDigit = true;
    o.Password.RequireNonAlphanumeric = true;
    o.Lockout.MaxFailedAccessAttempts = 5;
    o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    o.Lockout.AllowedForNewUsers = true;
    o.User.RequireUniqueEmail = false;
    o.User.AllowedUserNameCharacters = null!;
    o.SignIn.RequireConfirmedEmail = false;
    o.SignIn.RequireConfirmedAccount = false;
})
.AddEntityFrameworkStores<AppDbContext>()
.AddClaimsPrincipalFactory<AppClaimsPrincipalFactory>()
.AddDefaultTokenProviders();

builder.Services.ConfigureApplicationCookie(o =>
{
    o.Cookie.Name = "newwebepi.auth";
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = Microsoft.AspNetCore.Http.SameSiteMode.Lax;
    o.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
    o.LoginPath = "/entrar";
    o.LogoutPath = "/sair";
    o.AccessDeniedPath = "/acesso-negado";
    o.ExpireTimeSpan = TimeSpan.FromHours(8);
    o.SlidingExpiration = true;
});

builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    // Mantém os defaults (loopback) e confia apenas nos proxies/redes configurados.
    // Nunca limpar KnownProxies/KnownNetworks: sem configuração, X-Forwarded-For de
    // qualquer origem seria aceito e o IP de auditoria/allowlist/rate-limit seria forjável.
    foreach (var proxy in builder.Configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>() ?? Array.Empty<string>())
    {
        if (IPAddress.TryParse(proxy.Trim(), out var ip)) o.KnownProxies.Add(ip);
    }
    foreach (var rede in builder.Configuration.GetSection("ForwardedHeaders:KnownNetworks").Get<string[]>() ?? Array.Empty<string>())
    {
        if (System.Net.IPNetwork.TryParse(rede.Trim(), out var network)) o.KnownIPNetworks.Add(network);
    }
});

builder.Services.AddControllersWithViews(o =>
{
    o.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
});

builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = 429;
    static string ChaveLimite(HttpContext ctx) =>
        $"{(ctx.Request.Host.Host ?? "").ToLowerInvariant()}|{ctx.Connection.RemoteIpAddress?.ToString() ?? "desconhecido"}";
    // BUG-125: partição por usuário autenticado (exige UseRateLimiter DEPOIS de UseAuthentication).
    static string ChaveUsuario(HttpContext ctx) =>
        $"{(ctx.Request.Host.Host ?? "").ToLowerInvariant()}|{ctx.User?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? ctx.Connection.RemoteIpAddress?.ToString() ?? "desconhecido"}";
    o.AddPolicy("login", ctx => RateLimitPartition.GetFixedWindowLimiter(ChaveLimite(ctx), _ =>
        new FixedWindowRateLimiterOptions { Window = TimeSpan.FromMinutes(1), PermitLimit = 10, QueueLimit = 0 }));
    // BUG-125: transações web (retirada/devolução/troca) têm política própria, separada do login.
    o.AddPolicy("transacoes", ctx => RateLimitPartition.GetFixedWindowLimiter(ChaveUsuario(ctx), _ =>
        new FixedWindowRateLimiterOptions { Window = TimeSpan.FromMinutes(1), PermitLimit = 60, QueueLimit = 0 }));
    o.AddPolicy("api", ctx => RateLimitPartition.GetFixedWindowLimiter(ChaveLimite(ctx), _ =>
        new FixedWindowRateLimiterOptions { Window = TimeSpan.FromMinutes(1), PermitLimit = 240, QueueLimit = 0 }));
    o.AddPolicy("facial", ctx => RateLimitPartition.GetFixedWindowLimiter(ChaveLimite(ctx), _ =>
        new FixedWindowRateLimiterOptions { Window = TimeSpan.FromMinutes(1), PermitLimit = 30, QueueLimit = 0 }));
    o.AddPolicy("confirmacao", ctx => RateLimitPartition.GetFixedWindowLimiter(ChaveLimite(ctx), _ =>
        new FixedWindowRateLimiterOptions { Window = TimeSpan.FromMinutes(1), PermitLimit = 60, QueueLimit = 0 }));
    o.AddPolicy("publica", ctx => RateLimitPartition.GetFixedWindowLimiter(ChaveLimite(ctx), _ =>
        new FixedWindowRateLimiterOptions { Window = TimeSpan.FromMinutes(1), PermitLimit = 30, QueueLimit = 0 }));
});

if (builder.Configuration.GetValue("Hangfire:ServerEnabled", true))
{
    var conn = builder.Configuration.GetConnectionString("Default")!;
    builder.Services.AddHangfire(c => c
        .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
        .UseSimpleAssemblyNameTypeSerializer()
        .UseRecommendedSerializerSettings()
        .UseSqlServerStorage(conn, new Hangfire.SqlServer.SqlServerStorageOptions
        {
            PrepareSchemaIfNecessary = true,
            CommandBatchMaxTimeout = TimeSpan.FromMinutes(5),
            SlidingInvisibilityTimeout = TimeSpan.FromMinutes(5),
            QueuePollInterval = TimeSpan.FromSeconds(5),
            UseRecommendedIsolationLevel = true
        }));
    builder.Services.AddHangfireServer(o => { o.WorkerCount = 2; });
    builder.Services.AddHostedService<AgendadorJobsRecorrentes>();
}

var app = builder.Build();
var migrateFlag = args.Contains("--migrate", StringComparer.OrdinalIgnoreCase);
var seedFlag = args.Contains("--seed", StringComparer.OrdinalIgnoreCase);

async Task MigrarESeedAsync(bool incluirSeed)
{
    using var scope = app.Services.CreateScope();
    var sp = scope.ServiceProvider;
    var db = sp.GetRequiredService<AppDbContext>();
    await db.Database.MigrateAsync();
    await SqlSeguranca.AplicarAsync(db);
    if (incluirSeed)
    {
        var seed = sp.GetRequiredService<SeedService>();
        await seed.SeedAsync();
    }
    if (app.Configuration.GetValue("Hangfire:ServerEnabled", true))
    {
        try { sp.GetRequiredService<JobStorage>().GetMonitoringApi(); } catch { /* schema criado sob demanda */ }
    }
}

try
{
    if (migrateFlag)
    {
        await MigrarESeedAsync(seedFlag || app.Configuration.GetValue("Seed:Enabled", false));
        Log.Information("Migrations aplicadas e segurança configurada.");
        return;
    }
    if (app.Configuration.GetValue("MigrarNoStartup", false))
        await MigrarESeedAsync(app.Configuration.GetValue("Seed:Enabled", false));
}
catch (Exception ex)
{
    Log.Fatal(ex, "Falha ao aplicar migrations/seed.");
    throw;
}

if (!migrateFlag && app.Environment.IsProduction())
{
    using var escopoFace = app.Services.CreateScope();
    var face = escopoFace.ServiceProvider.GetRequiredService<IFaceBiometriaService>();
    if (face.EhStub)
    {
        Log.Fatal("FaceEngine:UseStub não é permitido em Production.");
        throw new InvalidOperationException("FaceEngine:UseStub não é permitido em Production.");
    }
    var saude = await face.ObterSaudeAsync();
    if (!saude.Ok)
    {
        Log.Fatal("Não foi possível validar o motor facial em Production: {Erro}", saude.Erro);
        throw new InvalidOperationException($"Não foi possível validar o motor facial em Production: {saude.Erro}");
    }
    var permitirPlaceholder = app.Configuration.GetValue("FaceEngine:PermitirPlaceholderEmProducao", false);
    if (saude.IndicaPlaceholder)
    {
        if (!permitirPlaceholder)
        {
            Log.Fatal("Motor facial em Production reporta identidade placeholder ({Engine}/{Modelo}). Configure o engine real ou, conscientemente, FaceEngine:PermitirPlaceholderEmProducao=true.", saude.Engine, saude.ModelVersion);
            throw new InvalidOperationException(
                $"O motor facial em Production está em modo placeholder ({saude.Engine}/{saude.ModelVersion}). " +
                "Configure o engine homologado ou defina FaceEngine:PermitirPlaceholderEmProducao=true de forma consciente.");
        }
        Log.Warning("Motor facial em Production está em modo placeholder ({Engine}/{Modelo}); confirmações faciais não devem ser usadas até a homologação.", saude.Engine, saude.ModelVersion);
    }
    else
    {
        Log.Information("Motor facial validado em Production: {Engine} {Modelo}.", saude.Engine, saude.ModelVersion);
    }
    // BUG-048: sonda comportamental — renomear o stub não basta; ele aprova qualquer rosto.
    if (!permitirPlaceholder && !await face.SondaAntiStubAsync())
    {
        Log.Fatal("O motor facial em Production falhou na sonda anti-stub (aprovou rosto alheio ou reprovou o próprio). Configure o engine homologado.");
        throw new InvalidOperationException("O motor facial em Production falhou na sonda anti-stub. Configure o engine homologado.");
    }
}

if (app.Environment.IsProduction())
{
    var proxiesConfigurados = (app.Configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>()?.Length ?? 0)
        + (app.Configuration.GetSection("ForwardedHeaders:KnownNetworks").Get<string[]>()?.Length ?? 0);
    if (proxiesConfigurados == 0)
        Log.Warning("Nenhum proxy/rede confiável de ForwardedHeaders configurado em Production; X-Forwarded-For será ignorado (RemoteIp será o do proxy).");
}

app.UseForwardedHeaders();
app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseMiddleware<SecurityHeadersMiddleware>();
var contentTypes = new FileExtensionContentTypeProvider();
contentTypes.Mappings[".webmanifest"] = "application/manifest+json";
app.UseStaticFiles(new StaticFileOptions
{
    ContentTypeProvider = contentTypes,
    OnPrepareResponse = ctx =>
    {
        var caminho = ctx.Context.Request.Path.Value ?? "";
        var semCache = caminho.Equals("/sw.js", StringComparison.OrdinalIgnoreCase)
            || caminho.Equals("/manifest.webmanifest", StringComparison.OrdinalIgnoreCase);
        ctx.Context.Response.Headers[HeaderNames.CacheControl] = semCache ? "no-cache" : "public,max-age=86400";
    }
});
app.UseRouting();
// BUG-125: o rate-limit vem DEPOIS da autenticação para que a política "transacoes" possa
// particionar por usuário autenticado (antes ficava antes e só enxergava host+IP, igual ao login).
app.UseAuthentication();
app.UseRateLimiter();
app.UseMiddleware<TenantResolutionMiddleware>();
app.UseAuthorization();

if (app.Configuration.GetValue("Hangfire:ServerEnabled", true))
{
    app.UseHangfireDashboard("/hangfire", new DashboardOptions
    {
        Authorization = new[] { new AdminRcDashboardAuthFilter() },
        DashboardTitle = "NewWebEpi · Jobs",
        DisplayStorageConnectionString = false
    });
}

app.MapControllers();
app.MapControllerRoute("centros-custo", "centros-custo/{action=Index}/{id?}", new { controller = "CentrosCusto" });
app.MapControllerRoute("niveis-acesso", "niveis-acesso/{action=Index}/{id?}", new { controller = "NiveisAcesso" });
app.MapControllerRoute("regras-negocio", "regras-negocio/{action=Index}/{id?}", new { controller = "RegrasNegocio" });
app.MapControllerRoute("logs-auditoria", "logs-auditoria/{action=Index}/{id?}", new { controller = "LogsAuditoria" });
app.MapControllerRoute("logs-operacionais", "logs-operacionais/{action=Index}/{id?}", new { controller = "LogsOperacionais" });
app.MapControllerRoute("integracao-api", "integracao-api/{action=Index}/{id?}", new { controller = "IntegracaoApi" });
app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}");
app.MapGet("/health/live", () => Results.Ok(new { status = "ok", timestamp = DateTimeOffset.UtcNow }));
app.MapGet("/health/ready", async (AppDbContext db, IFileStorageService storage, CancellationToken ct) =>
{
    try
    {
        await db.Database.ExecuteSqlRawAsync("SELECT 1", ct);
        var storageOk = await storage.TestarEscritaAsync(ct);
        if (!storageOk)
            return Results.Json(new { status = "unhealthy", database = true, storage = false }, statusCode: 503);
        return Results.Ok(new { status = "ready", database = true, storage = true, timestamp = DateTimeOffset.UtcNow });
    }
    catch
    {
        return Results.Json(new { status = "unhealthy", database = false }, statusCode: 503);
    }
});

app.MapGet("/internal/caddy/ask", async (HttpRequest request, AppDbContext db, IConfiguration cfg, CancellationToken ct) =>
{
    var dominio = request.Query["domain"].ToString();
    if (string.IsNullOrWhiteSpace(dominio)) return Results.BadRequest();

    var baseDomain = (cfg["Tenant:BaseDomain"] ?? "").Trim().TrimEnd('.').ToLowerInvariant();
    if (baseDomain.Length == 0) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);

    var host = dominio.Trim().TrimEnd('.').ToLowerInvariant();
    if (host == baseDomain || host == "admin." + baseDomain || host == "www." + baseDomain)
        return Results.Ok();
    if (!host.EndsWith("." + baseDomain, StringComparison.Ordinal))
        return Results.StatusCode(StatusCodes.Status403Forbidden);

    var slug = host[..^(baseDomain.Length + 1)];
    if (slug.Contains('.') || !Regras.SlugValido(slug))
        return Results.StatusCode(StatusCodes.Status403Forbidden);

    var ativa = await db.Empresas.AsNoTracking().AnyAsync(e => e.Slug == slug && e.Ativo, ct);
    return ativa ? Results.Ok() : Results.StatusCode(StatusCodes.Status403Forbidden);
});

app.Run();

public partial class Program { }
