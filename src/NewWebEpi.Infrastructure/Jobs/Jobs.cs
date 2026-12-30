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
    private readonly ITenantContext _tenant;
    private readonly ILogger<ExportacaoJobs> _log;
    public ExportacaoJobs(AppDbContext db, ExportacaoDadosService exportacao, ITransacaoService transacao, INotificacaoService notificacoes, WebhookService webhook, ITenantContext tenant, ILogger<ExportacaoJobs> log)
    { _db = db; _exportacao = exportacao; _transacao = transacao; _notificacoes = notificacoes; _webhook = webhook; _tenant = tenant; _log = log; }

    [AutomaticRetry(Attempts = 2)]
    public async Task Executar(Guid exportacaoId) => await _exportacao.ExecutarExportacaoJobAsync(exportacaoId);

    [AutomaticRetry(Attempts = 1)]
    public async Task RecalcularTempoUso(Guid empresaId)
    {
        // BUG-100: job roda sem tenant da request; sem contexto a RLS fail-closed/filtro vazio retornaria 0 linhas.
        _tenant.DefinirEmpresa(empresaId, "", "", null);
        var afetados = await _transacao.RecalcularTempoUsoAsync(empresaId);
        // BUG-124: este job é enfileirado a cada retirada/devolução/troca e só recalcula os snapshots.
        // O alerta de TempoMaximoUso é enviado pelo job diário (ManutencaoJobs.ExecutarDiario).
        // BUG-114/observabilidade: loga o efeito — um job que "roda" sem afetar nada é visível aqui.
        _log.LogInformation("RecalcularTempoUso empresa {EmpresaId}: {Snapshots} snapshot(s).", empresaId, afetados);
    }

    [AutomaticRetry(Attempts = 2)]
    public async Task DispararNotificacoes(Guid empresaId, TipoAlerta tipo)
    {
        _tenant.DefinirEmpresa(empresaId, "", "", null);
        var enviados = await _notificacoes.DispararAsync(empresaId, tipo);
        _log.LogInformation("DispararNotificacoes empresa {EmpresaId} tipo {Tipo}: {Enviados} envio(s).", empresaId, tipo, enviados);
    }

    [AutomaticRetry(Attempts = 2)]
    public async Task EntregarWebhook(Guid entregaId)
    {
        // BUG-100: a entrega é de tenant; localizar a empresa exige bypass pontual (sem vazar entre tenants depois).
        // BUG-147: o bypass é desligado em finally — a saída antecipada (entrega inexistente) não o deixa ligado.
        Guid? empresaId;
        _tenant.DefinirBypass(true);
        try { empresaId = await _db.WebhookEntregas.AsNoTracking().Where(e => e.Id == entregaId).Select(e => (Guid?)e.EmpresaId).FirstOrDefaultAsync(); }
        finally { _tenant.DefinirBypass(false); }
        if (!empresaId.HasValue) return;
        _tenant.DefinirEmpresa(empresaId.Value, "", "", null);
        await _webhook.ExecutarEntregaAsync(entregaId);
    }
}

public sealed class ManutencaoJobs
{
    private readonly AppDbContext _db;
    private readonly ITransacaoService _transacao;
    private readonly INotificacaoService _notificacoes;
    private readonly Microsoft.Extensions.Configuration.IConfiguration _cfg;
    private readonly ILogger<ManutencaoJobs> _log;
    private readonly ITenantContext _tenant;
    public ManutencaoJobs(AppDbContext db, ITransacaoService transacao, INotificacaoService notificacoes, Microsoft.Extensions.Configuration.IConfiguration cfg, ILogger<ManutencaoJobs> log, ITenantContext tenant)
    { _db = db; _transacao = transacao; _notificacoes = notificacoes; _cfg = cfg; _log = log; _tenant = tenant; }

    [AutomaticRetry(Attempts = 1)]
    public async Task ExecutarDiario()
    {
        await LimparEntregasExpiradas();
        await PurgarAuditoriaAsync();
        // BUG-128: as duas etapas acima rodam cross-empresa com bypass; o laço abaixo usa
        // escopo por empresa (DefinirEmpresa) sem bypass — desliga explicitamente.
        _tenant.DefinirBypass(false);
        var empresas = await _db.Empresas.Where(e => e.Ativo).Select(e => e.Id).ToListAsync();
        foreach (var id in empresas)
        {
            try
            {
                // BUG-100: escopo por empresa (menor privilégio que bypass global no loop).
                _tenant.DefinirEmpresa(id, "", "", null);
                var snaps = await _transacao.RecalcularTempoUsoAsync(id);
                var a1 = await _notificacoes.DispararAsync(id, TipoAlerta.TempoMaximoUso);
                var a2 = await _notificacoes.DispararAsync(id, TipoAlerta.EstoqueBaixo);
                var a3 = await _notificacoes.DispararAsync(id, TipoAlerta.DispositivoOffline);
                var a4 = await _notificacoes.DispararAsync(id, TipoAlerta.ErroRetirada);
                _log.LogInformation("Manutenção diária empresa {EmpresaId}: {Snapshots} snapshot(s), alertas {A1}+{A2}+{A3}+{A4}.", id, snaps, a1, a2, a3, a4);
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
        // BUG-100: varredura cross-empresa — bypass explícito (RLS/filtro liberam por desenho aqui).
        _tenant.DefinirBypass(true);
        var agora = DateTimeOffset.UtcNow;
        var nEntregas = await _db.EntregasPendentes
            .Where(e => e.Status == StatusEntregaPendente.AguardandoConfirmacao && e.ExpiraEmUtc <= agora)
            .ExecuteUpdateAsync(u => u.SetProperty(e => e.Status, StatusEntregaPendente.Expirada));
        var nVerif = await _db.VerificacoesFaciais
            .Where(v => v.Resultado == ResultadoVerificacaoFacial.Pendente && v.ExpiraEmUtc <= agora)
            .ExecuteUpdateAsync(u => u
                .SetProperty(v => v.Resultado, ResultadoVerificacaoFacial.Recusada)
                .SetProperty(v => v.Motivo, "desafio_expirado")
                .SetProperty(v => v.ConcluidaEmUtc, (DateTimeOffset?)agora));
        // Observabilidade: um job que "roda" sem efeito aparece aqui (teria denunciado o BUG-100).
        if (nEntregas > 0 || nVerif > 0)
            _log.LogInformation("Limpeza de expiradas: {Entregas} entrega(s), {Verificacoes} verificação(ões) marcadas.", nEntregas, nVerif);
    }

    /// <summary>Retenção opcional da auditoria (Auditoria:RetencaoDias; 0 = mantém tudo).</summary>
    private async Task PurgarAuditoriaAsync(CancellationToken ct = default)
    {
        var dias = _cfg.GetValue("Auditoria:RetencaoDias", 0);
        if (dias <= 0) return;
        // BUG-100: purga é cross-empresa por definição.
        _tenant.DefinirBypass(true);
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
