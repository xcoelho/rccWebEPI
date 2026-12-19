using Hangfire;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using NewWebEpi.Application;
using NewWebEpi.Domain;
using NewWebEpi.Infrastructure.Persistence;
using NewWebEpi.Infrastructure.Services;

namespace NewWebEpi.Infrastructure.Jobs;

/// <summary>BUG-092.5: scheduler no-op quando Hangfire:ServerEnabled=false (não quebra o DI).</summary>
public sealed class NoOpJobScheduler : IJobScheduler
{
    public void AgendarExportacao(Guid exportacaoId) { }
    public void AgendarLoteFichas(Guid exportacaoId) { }
    public void AgendarCalculoUso(Guid empresaId) { }
    public void AgendarNotificacoes(Guid empresaId, TipoAlerta tipo) { }
    public void AgendarWebhook(Guid entregaId) { }
}

public sealed class HangfireJobScheduler : IJobScheduler
{
    private readonly IBackgroundJobClient _client;
    public HangfireJobScheduler(IBackgroundJobClient client) => _client = client;

    public void AgendarExportacao(Guid exportacaoId) => _client.Enqueue<ExportacaoJobs>(j => j.Executar(exportacaoId));
    public void AgendarLoteFichas(Guid exportacaoId) => _client.Enqueue<ExportacaoJobs>(j => j.Executar(exportacaoId));
    public void AgendarCalculoUso(Guid empresaId) => _client.Enqueue<ExportacaoJobs>(j => j.RecalcularTempoUso(empresaId));
    public void AgendarNotificacoes(Guid empresaId, TipoAlerta tipo) => _client.Enqueue<ExportacaoJobs>(j => j.DispararNotificacoes(empresaId, tipo));
    public void AgendarWebhook(Guid entregaId) => _client.Enqueue<ExportacaoJobs>(j => j.EntregarWebhook(entregaId));
}

public sealed class ExportacaoJobs
{
    private readonly AppDbContext _db;
    private readonly ExportacaoDadosService _exportacao;
    private readonly ITransacaoService _transacao;
    private readonly INotificacaoService _notificacoes;
    private readonly WebhookService _webhook;
    public ExportacaoJobs(AppDbContext db, ExportacaoDadosService exportacao, ITransacaoService transacao, INotificacaoService notificacoes, WebhookService webhook)
    { _db = db; _exportacao = exportacao; _transacao = transacao; _notificacoes = notificacoes; _webhook = webhook; }

    [AutomaticRetry(Attempts = 2)]
    public async Task Executar(Guid exportacaoId) => await _exportacao.ExecutarExportacaoJobAsync(exportacaoId);

    [AutomaticRetry(Attempts = 1)]
    public async Task RecalcularTempoUso(Guid empresaId)
    {
        await _transacao.RecalcularTempoUsoAsync(empresaId);
        await _notificacoes.DispararAsync(empresaId, TipoAlerta.TempoMaximoUso);
    }

    [AutomaticRetry(Attempts = 2)]
    public async Task DispararNotificacoes(Guid empresaId, TipoAlerta tipo) => await _notificacoes.DispararAsync(empresaId, tipo);

    [AutomaticRetry(Attempts = 2)]
    public async Task EntregarWebhook(Guid entregaId) => await _webhook.ExecutarEntregaAsync(entregaId);
}

public sealed class ManutencaoJobs
{
    private readonly AppDbContext _db;
    private readonly ITransacaoService _transacao;
    private readonly INotificacaoService _notificacoes;
    private readonly Microsoft.Extensions.Configuration.IConfiguration _cfg;
    private readonly ILogger<ManutencaoJobs> _log;
    public ManutencaoJobs(AppDbContext db, ITransacaoService transacao, INotificacaoService notificacoes, Microsoft.Extensions.Configuration.IConfiguration cfg, ILogger<ManutencaoJobs> log)
    { _db = db; _transacao = transacao; _notificacoes = notificacoes; _cfg = cfg; _log = log; }

    [AutomaticRetry(Attempts = 1)]
    public async Task ExecutarDiario()
    {
        await LimparEntregasExpiradas();
        await PurgarAuditoriaAsync();
        var empresas = await _db.Empresas.Where(e => e.Ativo).Select(e => e.Id).ToListAsync();
        foreach (var id in empresas)
        {
            try
            {
                await _transacao.RecalcularTempoUsoAsync(id);
                await _notificacoes.DispararAsync(id, TipoAlerta.TempoMaximoUso);
                await _notificacoes.DispararAsync(id, TipoAlerta.EstoqueBaixo);
                await _notificacoes.DispararAsync(id, TipoAlerta.DispositivoOffline);
                await _notificacoes.DispararAsync(id, TipoAlerta.ErroRetirada);
            }
            catch (Exception ex)
            {
                // BUG-059: loga com tenant e limpa o tracker p/ não contaminar as próximas empresas.
                _log.LogError(ex, "Falha na manutenção diária da empresa {EmpresaId}.", id);
                _db.ChangeTracker.Clear();
            }
        }
    }

    [AutomaticRetry(Attempts = 1)]
    public async Task LimparEntregasExpiradas()
    {
        var agora = DateTimeOffset.UtcNow;
        await _db.EntregasPendentes
            .Where(e => e.Status == StatusEntregaPendente.AguardandoConfirmacao && e.ExpiraEmUtc <= agora)
            .ExecuteUpdateAsync(u => u.SetProperty(e => e.Status, StatusEntregaPendente.Expirada));
        await _db.VerificacoesFaciais
            .Where(v => v.Resultado == ResultadoVerificacaoFacial.Pendente && v.ExpiraEmUtc <= agora)
            .ExecuteUpdateAsync(u => u
                .SetProperty(v => v.Resultado, ResultadoVerificacaoFacial.Recusada)
                .SetProperty(v => v.Motivo, "desafio_expirado")
                .SetProperty(v => v.ConcluidaEmUtc, (DateTimeOffset?)agora));
    }

    /// <summary>Retenção opcional da auditoria (Auditoria:RetencaoDias; 0 = mantém tudo).</summary>
    private async Task PurgarAuditoriaAsync(CancellationToken ct = default)
    {
        var dias = _cfg.GetValue("Auditoria:RetencaoDias", 0);
        if (dias <= 0) return;
        var corte = DateTimeOffset.UtcNow.AddDays(-dias);
        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        try
        {
            await _db.Database.ExecuteSqlRawAsync("EXEC sp_set_session_context @key=N'PermitirPurgaAuditoria', @value=1, @read_only=0", ct);
            await _db.AuditLogs.Where(a => a.CriadoEmUtc < corte).ExecuteDeleteAsync(ct);
            await _db.Database.ExecuteSqlRawAsync("EXEC sp_set_session_context @key=N'PermitirPurgaAuditoria', @value=0, @read_only=0", ct);
            await tx.CommitAsync(ct);
        }
        catch
        {
            try { await _db.Database.ExecuteSqlRawAsync("EXEC sp_set_session_context @key=N'PermitirPurgaAuditoria', @value=0, @read_only=0"); } catch { }
            await tx.RollbackAsync(ct);
            throw;
        }
    }
}
