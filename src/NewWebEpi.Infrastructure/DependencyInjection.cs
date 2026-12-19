using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NewWebEpi.Application;
using NewWebEpi.Infrastructure.Jobs;
using NewWebEpi.Infrastructure.Pdf;
using NewWebEpi.Infrastructure.Persistence;
using NewWebEpi.Infrastructure.Services;

namespace NewWebEpi.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration cfg, IHostEnvironment? hostEnv = null)
    {
        var conn = cfg.GetConnectionString("Default") ?? throw new InvalidOperationException("ConnectionStrings:Default não configurada.");

        // BUG-074: fonte única de ambiente (DOTNET_ENVIRONMENT/ASPNETCORE_ENVIRONMENT via host).
        var ambiente = hostEnv?.EnvironmentName ?? AmbienteCfg(cfg);
        var ehProducao = string.Equals(ambiente, "Production", StringComparison.OrdinalIgnoreCase);

        static string AmbienteCfg(IConfiguration c) => c["DOTNET_ENVIRONMENT"] ?? c["ASPNETCORE_ENVIRONMENT"] ?? "";
        var usarStub = cfg.GetValue("FaceEngine:UseStub", false);
        if (usarStub && ehProducao)
            throw new InvalidOperationException("FaceEngine:UseStub não é permitido em Production. Configure o face-engine real (FaceEngine:BaseUrl).");
        if (!usarStub && ehProducao && string.IsNullOrWhiteSpace(cfg["FaceEngine:BaseUrl"]))
            throw new InvalidOperationException("FaceEngine:BaseUrl deve ser configurada em Production (engine facial interno).");
        if (usarStub) services.AddSingleton<IFaceBiometriaService, DevFaceBiometriaService>();
        else services.AddSingleton<IFaceBiometriaService>(sp => new HttpFaceBiometriaService(cfg, sp.GetService<ILogger<HttpFaceBiometriaService>>()));

        services.AddSingleton<IDateTimeProvider, DateTimeProvider>();
        services.AddScoped<ITenantContext, TenantContext>();
        services.AddSingleton<IFileStorageService, LocalFileStorageService>();
        services.AddSingleton<IPdfFichaGenerator, FichaPdfGenerator>();
        services.AddSingleton<IExportService, ExportService>();
        services.AddSingleton<IImportService, ImportService>();
        services.AddScoped<IEmailSenderService, EmailSenderService>();
        services.AddScoped<IAuditService, AuditService>();
        services.AddScoped<EstoqueMotor>();
        services.AddScoped<IEstoqueService, EstoqueService>();
        services.AddScoped<ITransacaoService, TransacaoService>();
        services.AddScoped<IBiometriaService, BiometriaService>();
        services.AddScoped<RetiradaPreparoService>();
        services.AddScoped<INotificacaoService, NotificacaoService>();
        services.AddScoped<WebhookService>();
        services.AddScoped<WebhookDispatcher>();
        services.AddScoped<FichaService>();
        services.AddScoped<ExportacaoDadosService>();
        services.AddScoped<TokenService>();
        services.AddScoped<SeedService>();
        // BUG-092.5: com Hangfire:ServerEnabled=false, registra scheduler no-op (não quebra o DI).
        if (cfg.GetValue("Hangfire:ServerEnabled", true))
            services.AddScoped<IJobScheduler, HangfireJobScheduler>();
        else
            services.AddScoped<IJobScheduler, NoOpJobScheduler>();
        services.AddScoped<ExportacaoJobs>();
        services.AddScoped<ManutencaoJobs>();

        services.AddScoped<TenantSessionInterceptor>();
        services.AddScoped<AuditSaveChangesInterceptor>();

        services.AddDbContext<AppDbContext>((sp, opt) =>
        {
            opt.UseSqlServer(conn, sql =>
            {
                sql.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName);
            });
            opt.AddInterceptors(sp.GetRequiredService<TenantSessionInterceptor>(), sp.GetRequiredService<AuditSaveChangesInterceptor>());
        });

        return services;
    }
}
