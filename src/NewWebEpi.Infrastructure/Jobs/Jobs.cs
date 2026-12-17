using Hangfire;
using Microsoft.EntityFrameworkCore;
using NewWebEpi.Application;
using NewWebEpi.Domain;
using NewWebEpi.Infrastructure.Persistence;
using NewWebEpi.Infrastructure.Services;

namespace NewWebEpi.Infrastructure.Jobs;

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
    public ManutencaoJobs(AppDbContext db, ITransacaoService transacao, INotificacaoService notificacoes)
    { _db = db; _transacao = transacao; _notificacoes = notificacoes; }

    [AutomaticRetry(Attempts = 1)]
    public async Task ExecutarDiario()
    {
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
            catch { /* continua nas demais empresas */ }
        }
    }
}
