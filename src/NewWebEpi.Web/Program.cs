using System.Text.Json;
using System.Threading.RateLimiting;
using Hangfire;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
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

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, HttpContextCurrentUser>();
builder.Services.AddScoped<PermissionService>();

var keysPath = builder.Configuration["DataProtection:KeysPath"] ?? Path.Combine(AppContext.BaseDirectory, "App_Data", "keys");
Directory.CreateDirectory(keysPath);
builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(keysPath))
    .SetApplicationName("NewWebEpi");
builder.Services.AddSingleton<ISecretProtector, DataProtectionSecretProtector>();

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
    o.KnownProxies.Clear();
    o.KnownIPNetworks.Clear();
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
    o.AddPolicy("login", ctx => RateLimitPartition.GetFixedWindowLimiter(ChaveLimite(ctx), _ =>
        new FixedWindowRateLimiterOptions { Window = TimeSpan.FromMinutes(1), PermitLimit = 10, QueueLimit = 0 }));
    o.AddPolicy("api", ctx => RateLimitPartition.GetFixedWindowLimiter(ChaveLimite(ctx), _ =>
        new FixedWindowRateLimiterOptions { Window = TimeSpan.FromMinutes(1), PermitLimit = 240, QueueLimit = 0 }));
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
    if (migrateFlag) throw;
}

app.UseForwardedHeaders();
app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx =>
    {
        ctx.Context.Response.Headers[HeaderNames.CacheControl] = "public,max-age=86400";
    }
});
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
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

if (app.Configuration.GetValue("Hangfire:ServerEnabled", true))
{
    try
    {
        RecurringJob.AddOrUpdate<ManutencaoJobs>("newwebepi-manutencao-diaria", j => j.ExecutarDiario(), Cron.Daily(3), new RecurringJobOptions { TimeZone = TimeZoneInfo.Utc });
    }
    catch (Exception ex)
    {
        Log.Warning(ex, "Não foi possível registrar o job recorrente.");
    }
}

app.Run();

public partial class Program { }
