using Hangfire;
using NewWebEpi.Application;
using NewWebEpi.Infrastructure.Jobs;

namespace NewWebEpi.Web.Services;

/// <summary>
/// Registra os jobs recorrentes após a subida, com retry, para não perder o agendamento
/// quando o SQL Server ainda não estiver pronto no boot. O job diário roda às 03:00 no
/// fuso local da aplicação (America/Sao_Paulo).
/// </summary>
public sealed class AgendadorJobsRecorrentes : BackgroundService
{
    private static readonly TimeSpan IntervaloRetry = TimeSpan.FromSeconds(30);
    private readonly IDateTimeProvider _dt;
    private readonly ILogger<AgendadorJobsRecorrentes> _log;

    public AgendadorJobsRecorrentes(IDateTimeProvider dt, ILogger<AgendadorJobsRecorrentes> log)
    {
        _dt = dt;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var tentativa = 0;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                RecurringJob.AddOrUpdate<ManutencaoJobs>("newwebepi-manutencao-diaria", j => j.ExecutarDiario(),
                    Cron.Daily(3), new RecurringJobOptions { TimeZone = _dt.TimeZone });
                RecurringJob.AddOrUpdate<ManutencaoJobs>("newwebepi-limpar-entregas", j => j.LimparEntregasExpiradas(),
                    "*/15 * * * *", new RecurringJobOptions { TimeZone = TimeZoneInfo.Utc });
                _log.LogInformation("Jobs recorrentes agendados (manutenção diária às 03:00 em {Fuso}).", _dt.TimeZone.Id);
                return;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                tentativa++;
                _log.LogError(ex, "Falha ao registrar jobs recorrentes (tentativa {Tentativa}); nova tentativa em {Intervalo}s.", tentativa, IntervaloRetry.TotalSeconds);
                try { await Task.Delay(IntervaloRetry, stoppingToken); }
                catch (OperationCanceledException) { return; }
            }
        }
    }
}
