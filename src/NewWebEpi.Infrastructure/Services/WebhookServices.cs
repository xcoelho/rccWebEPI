using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NewWebEpi.Application;
using NewWebEpi.Domain;
using NewWebEpi.Infrastructure.Persistence;

namespace NewWebEpi.Infrastructure.Services;

public static class WebhookAssinatura
{
    public static string HmacSha256Hex(string segredo, string payload)
    {
        var key = Encoding.UTF8.GetBytes(segredo ?? "");
        var data = Encoding.UTF8.GetBytes(payload ?? "");
        return Convert.ToHexString(HMACSHA256.HashData(key, data)).ToLowerInvariant();
    }
}

public sealed class WebhookDispatcher
{
    private readonly AppDbContext _db;
    private readonly IJobScheduler _jobs;
    private readonly IDateTimeProvider _dt;
    public WebhookDispatcher(AppDbContext db, IJobScheduler jobs, IDateTimeProvider dt)
    { _db = db; _jobs = jobs; _dt = dt; }

    public async Task EnviarAsync(Guid empresaId, string evento, object dados, CancellationToken ct = default)
    {
        var webhooks = await _db.Webhooks.Where(w => w.EmpresaId == empresaId && w.Ativo).ToListAsync(ct);
        if (webhooks.Count == 0) return;
        var payload = JsonSerializer.Serialize(new { evento, dados });
        foreach (var w in webhooks)
        {
            var eventos = (w.Eventos ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (!eventos.Contains("*") && !eventos.Any(e => string.Equals(e, evento, StringComparison.OrdinalIgnoreCase))) continue;
            var entrega = new WebhookEntrega
            {
                EmpresaId = empresaId, WebhookId = w.Id, Evento = evento, PayloadJson = payload,
                Status = StatusEnvio.Pendente, CriadoEmUtc = _dt.UtcNow
            };
            _db.WebhookEntregas.Add(entrega);
            await _db.SaveChangesAsync(ct);
            _jobs.AgendarWebhook(entrega.Id);
        }
    }

    public async Task EnviarEstoqueBaixoAsync(Guid empresaId, Guid armazemId, Guid produtoId, Guid tamanhoId, CancellationToken ct = default)
    {
        var produto = await _db.Produtos.AsNoTracking().FirstOrDefaultAsync(p => p.Id == produtoId && p.EmpresaId == empresaId, ct);
        if (produto == null) return;
        var regras = await _db.RegrasNegocio.AsNoTracking().FirstOrDefaultAsync(r => r.EmpresaId == empresaId, ct) ?? new RegraNegocio();
        var minimo = produto.EstoqueMinimo ?? regras.EstoqueBaixoPadrao;
        var saldos = await _db.SaldosEstoque.AsNoTracking()
            .Where(s => s.EmpresaId == empresaId && s.ArmazemId == armazemId && s.ProdutoId == produtoId && s.TamanhoId == tamanhoId)
            .ToListAsync(ct);
        var baixos = saldos.Where(s => s.Quantidade <= minimo).ToList();
        if (baixos.Count == 0) return;
        await EnviarAsync(empresaId, "estoque.baixo", new
        {
            armazemId, produtoId, produto = produto.Nome, tamanhoId,
            itens = baixos.Select(s => new { saldoId = s.Id, certificadoId = s.CertificadoId, quantidade = s.Quantidade, minimo }).ToList()
        }, ct);
    }
}
