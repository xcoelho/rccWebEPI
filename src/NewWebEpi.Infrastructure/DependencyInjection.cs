using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NewWebEpi.Application;
using NewWebEpi.Infrastructure.Jobs;
using NewWebEpi.Infrastructure.Pdf;
using NewWebEpi.Infrastructure.Persistence;
using NewWebEpi.Infrastructure.Services;

namespace NewWebEpi.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration cfg)
    {
        var conn = cfg.GetConnectionString("Default") ?? throw new InvalidOperationException("ConnectionStrings:Default não configurada.");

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
        services.AddScoped<INotificacaoService, NotificacaoService>();
        services.AddScoped<WebhookService>();
        services.AddScoped<WebhookDispatcher>();
        services.AddScoped<FichaService>();
        services.AddScoped<ExportacaoDadosService>();
        services.AddScoped<TokenService>();
        services.AddScoped<SeedService>();
        services.AddScoped<IJobScheduler, HangfireJobScheduler>();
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
