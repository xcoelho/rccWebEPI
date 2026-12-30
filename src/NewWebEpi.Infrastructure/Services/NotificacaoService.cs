using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NewWebEpi.Application;
using NewWebEpi.Domain;
using NewWebEpi.Infrastructure.Persistence;

namespace NewWebEpi.Infrastructure.Services;

public sealed class NotificacaoService : INotificacaoService
{
    private readonly AppDbContext _db;
    private readonly IEmailSenderService _email;
    private readonly IDateTimeProvider _dt;
    public NotificacaoService(AppDbContext db, IEmailSenderService email, IDateTimeProvider dt) { _db = db; _email = email; _dt = dt; }

    public async Task<int> DispararAsync(Guid empresaId, TipoAlerta tipo, string? contexto = null, CancellationToken ct = default, Guid? alertaId = null, bool ignorarDedup = false)
    {
        var alertasQ = _db.AlertasNotificacao.Include(a => a.Destinatarios).Include(a => a.Produtos)
            .Where(a => a.EmpresaId == empresaId && a.Tipo == tipo && a.Ativo);
        // BUG-147: no disparo manual só o alerta escolhido é processado.
        if (alertaId.HasValue) alertasQ = alertasQ.Where(a => a.Id == alertaId.Value);
        var alertas = await alertasQ.ToListAsync(ct);
        if (alertas.Count == 0) return 0;
        var regras = await _db.RegrasNegocio.AsNoTracking().FirstOrDefaultAsync(r => r.EmpresaId == empresaId, ct) ?? new RegraNegocio();
        var enviados = 0;

        foreach (var alerta in alertas)
        {
            var emails = alerta.Destinatarios.Select(d => d.Email).Where(e => !string.IsNullOrWhiteSpace(e)).Distinct().ToList();
            if (emails.Count == 0) continue;

            string assunto = "";
            var corpo = new StringBuilder();
            var houveOcorrencia = false;

            switch (tipo)
            {
                case TipoAlerta.EstoqueBaixo:
                {
                    var prodIds = alerta.Produtos.Select(p => p.ProdutoId).ToHashSet();
                    var saldos = await _db.SaldosEstoque.AsNoTracking()
                        .Include(s => s.Produto).Include(s => s.Armazem).Include(s => s.Tamanho)
                        .Where(s => s.EmpresaId == empresaId).ToListAsync(ct);
                    // BUG-063: mínimo unificado saldo > produto > padrão (idem tela/webhook/exportação).
                    var baixos = saldos.Where(s => s.Produto != null && s.Armazem != null &&
                            (prodIds.Count == 0 || prodIds.Contains(s.ProdutoId)) &&
                            s.Quantidade <= (s.EstoqueMinimo ?? s.Produto.EstoqueMinimo ?? regras.EstoqueBaixoPadrao))
                        .OrderBy(s => s.Produto!.Nome).ToList();
                    if (baixos.Count == 0) continue;
                    houveOcorrencia = true;
                    assunto = $"[EPI] Estoque baixo — {alerta.Nome}";
                    corpo.Append("<h2>Alerta de estoque baixo</h2><p>Os itens abaixo estão no limite ou abaixo do estoque mínimo:</p><ul>");
                    foreach (var s in baixos)
                        corpo.Append($"<li><b>{WebUtility.HtmlEncode(s.Produto!.Nome)}</b> — {WebUtility.HtmlEncode(s.Tamanho?.Nome ?? "-")} em {WebUtility.HtmlEncode(s.Armazem!.Nome)}: <b>{s.Quantidade:0.####}</b> (mínimo {(s.EstoqueMinimo ?? s.Produto.EstoqueMinimo ?? regras.EstoqueBaixoPadrao):0.###})</li>");
                    corpo.Append("</ul>");
                    break;
                }
                case TipoAlerta.TempoMaximoUso:
                {
                    // BUG-071: respeita os Produtos Monitorados do alerta (como EstoqueBaixo).
                    var prodIdsUso = alerta.Produtos.Select(p => p.ProdutoId).ToHashSet();
                    var snaps = await _db.TempoUsoEpiSnapshots.AsNoTracking()
                        .Include(s => s.Funcionario).Include(s => s.Produto)
                        .Where(s => s.EmpresaId == empresaId && s.Status != StatusUsoEpi.Ok
                            && (prodIdsUso.Count == 0 || prodIdsUso.Contains(s.ProdutoId))).ToListAsync(ct);
                    if (snaps.Count == 0) continue;
                    houveOcorrencia = true;
                    assunto = $"[EPI] Tempo máximo de uso — {alerta.Nome}";
                    corpo.Append("<h2>EPIs vencidos ou a vencer</h2><ul>");
                    foreach (var s in snaps.Take(50))
                        corpo.Append($"<li><b>{WebUtility.HtmlEncode(s.Funcionario?.Nome ?? "")}</b> — {WebUtility.HtmlEncode(s.Produto?.Nome ?? "")}: {Regras.DescreverStatusUso(s.Status, s.DiasRestantes)} (vence em {s.DataVencimento:dd/MM/yyyy})</li>");
                    corpo.Append("</ul>");
                    break;
                }
                case TipoAlerta.DispositivoOffline:
                {
                    var maquinas = await _db.Maquinas.AsNoTracking().Where(m => m.EmpresaId == empresaId && m.Status == StatusMaquina.Offline).ToListAsync(ct);
                    if (maquinas.Count == 0) continue;
                    houveOcorrencia = true;
                    assunto = $"[EPI] Dispositivo offline — {alerta.Nome}";
                    corpo.Append("<h2>Máquinas offline</h2><ul>");
                    foreach (var m in maquinas)
                        corpo.Append($"<li><b>{WebUtility.HtmlEncode(m.Nome)}</b> (código {m.Codigo}) — última sincronização: {(m.UltimaSincronizacaoEmUtc.HasValue ? _dt.ParaLocal(m.UltimaSincronizacaoEmUtc.Value).ToString("dd/MM/yyyy HH:mm") : "nunca")}</li>");
                    corpo.Append("</ul>");
                    break;
                }
                case TipoAlerta.ErroRetirada:
                {
                    var desde = _dt.UtcNow.AddDays(-30);
                    var falhas = await _db.Retiradas.AsNoTracking().Include(r => r.Funcionario)
                        .Where(r => r.EmpresaId == empresaId && r.CriadoEmUtc >= desde && (r.StatusEntrega == StatusEntrega.Falha || r.Status == StatusRetirada.Cancelada))
                        .OrderByDescending(r => r.DataEntrega).Take(50).ToListAsync(ct);
                    if (falhas.Count == 0) continue;
                    houveOcorrencia = true;
                    assunto = $"[EPI] Erros de retirada — {alerta.Nome}";
                    corpo.Append("<h2>Erros de retirada nos últimos 30 dias</h2><ul>");
                    foreach (var r in falhas)
                        corpo.Append($"<li><b>{WebUtility.HtmlEncode(r.Funcionario?.Nome ?? "")}</b> — {_dt.ParaLocal(r.DataEntrega):dd/MM/yyyy HH:mm} ({WebUtility.HtmlEncode(r.Status.ToString())})</li>");
                    corpo.Append("</ul>");
                    break;
                }
            }
            if (!houveOcorrencia) continue;
            // BUG-088/BUG-147: dedup por (alerta, tipo, destinatário) — suprime reenvio dentro de 6h
            // apenas para quem já recebeu; uma falha no 2º e-mail não reenvia ao 1º no retry.
            var desdeDedup = _dt.UtcNow.AddHours(-6);
            corpo.Append($"<p style=\"color:#666\">Enviado automaticamente pelo sistema de Gestão de EPI em {_dt.ParaLocal(_dt.UtcNow):dd/MM/yyyy HH:mm}.</p>");
            var html = corpo.ToString();

            foreach (var email in emails)
            {
                if (!ignorarDedup)
                {
                    var jaEnviado = await _db.NotificacaoEnvios.AsNoTracking()
                        .AnyAsync(e => e.EmpresaId == empresaId && e.AlertaId == alerta.Id && e.Tipo == tipo.ToString()
                            && e.Destinatarios == email && e.Status == StatusEnvio.Enviado && e.CriadoEmUtc >= desdeDedup, ct);
                    if (jaEnviado) continue;
                }
                var envio = new NotificacaoEnvio
                {
                    EmpresaId = empresaId, AlertaId = alerta.Id, Tipo = tipo.ToString(), Assunto = assunto,
                    Destinatarios = email, PayloadJson = contexto, CriadoEmUtc = _dt.UtcNow
                };
                try
                {
                    await _email.EnviarAsync(new EmailMessage(email, assunto, html), ct);
                    envio.Status = StatusEnvio.Enviado;
                    enviados++;
                }
                catch (Exception ex)
                {
                    envio.Status = StatusEnvio.Falha;
                    envio.Erro = ex.Message.Length > 500 ? ex.Message[..500] : ex.Message;
                }
                _db.NotificacaoEnvios.Add(envio);
                await _db.SaveChangesAsync(ct);
            }
        }
        return enviados;
    }
}

/// <summary>Entrega de webhooks assinados com HMAC-SHA256; chamado por job Hangfire com retentativa.</summary>
public sealed class WebhookService
{
    private readonly AppDbContext _db;
    private readonly IDateTimeProvider _dt;
    private readonly ISecretProtector _protector;
    public WebhookService(AppDbContext db, IDateTimeProvider dt, ISecretProtector protector) { _db = db; _dt = dt; _protector = protector; }

    public async Task ExecutarEntregaAsync(Guid entregaId, CancellationToken ct = default)
    {
        var entrega = await _db.WebhookEntregas.FirstOrDefaultAsync(e => e.Id == entregaId, ct);
        if (entrega == null) return;
        var webhook = await _db.Webhooks.FirstOrDefaultAsync(w => w.Id == entrega.WebhookId, ct);
        if (webhook == null || !webhook.Ativo) { entrega.Status = StatusEnvio.Falha; entrega.RespostaHttp = "Webhook inativo"; entrega.ConcluidoEmUtc = _dt.UtcNow; await _db.SaveChangesAsync(ct); return; }
        try
        {
            // BUG-058: anti-SSRF na entrega (revalida DNS) + redirects desligados.
            string motivoUrl = "";
            if (!Uri.TryCreate(webhook.Url, UriKind.Absolute, out var uriAlvo) || !WebhookSeguranca.UrlPermitida(uriAlvo, out motivoUrl))
            {
                entrega.Tentativas++;
                entrega.RespostaHttp = $"URL rejeitada: {motivoUrl}";
                entrega.Status = StatusEnvio.Falha;
                entrega.ConcluidoEmUtc = _dt.UtcNow;
                await _db.SaveChangesAsync(ct);
                return;
            }
            var (okHost, motivoHost) = await WebhookSeguranca.HostPermitidoAsync(uriAlvo.Host, async h => await System.Net.Dns.GetHostAddressesAsync(h, ct));
            if (!okHost)
            {
                entrega.Tentativas++;
                entrega.RespostaHttp = $"Destino rejeitado: {motivoHost}";
                entrega.Status = StatusEnvio.Falha;
                entrega.ConcluidoEmUtc = _dt.UtcNow;
                await _db.SaveChangesAsync(ct);
                return;
            }
            // BUG-133: a validação de IP acontece de novo no momento de conectar (ConnectCallback),
            // fechando a janela de DNS rebinding entre a resolução acima e o envio; o handler é
            // reutilizável em pool curto (evita IP obsoleto após restart do destino).
            using var handler = new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                PooledConnectionLifetime = TimeSpan.FromMinutes(2),
                ConnectCallback = ConectarWebhookValidadoAsync
            };
            using var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(10) };
            var segredo = _protector.Unprotect(webhook.SegredoCriptografado ?? "");
            var ts = _dt.UtcNow.ToUnixTimeSeconds();
            var nonce = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
            var assinatura = WebhookAssinatura.AssinaturaComTimestamp(segredo, entrega.PayloadJson, ts, nonce);
            using var req = new HttpRequestMessage(HttpMethod.Post, webhook.Url);
            req.Content = new StringContent(entrega.PayloadJson, Encoding.UTF8, "application/json");
            req.Headers.Add("X-Webhook-Event", entrega.Evento);
            req.Headers.Add("X-Webhook-Signature", assinatura);
            req.Headers.Add("X-Webhook-Timestamp", ts.ToString());
            req.Headers.Add("X-Webhook-Nonce", nonce);
            using var resp = await http.SendAsync(req, ct);
            entrega.Tentativas++;
            entrega.RespostaHttp = $"{(int)resp.StatusCode} {resp.ReasonPhrase}";
            entrega.Status = resp.IsSuccessStatusCode ? StatusEnvio.Enviado : (entrega.Tentativas >= 3 ? StatusEnvio.Falha : StatusEnvio.Pendente);
            if (entrega.Status == StatusEnvio.Enviado) entrega.ConcluidoEmUtc = _dt.UtcNow;
        }
        catch (Exception ex)
        {
            entrega.Tentativas++;
            entrega.RespostaHttp = ex.Message.Length > 400 ? ex.Message[..400] : ex.Message;
            entrega.Status = entrega.Tentativas >= 3 ? StatusEnvio.Falha : StatusEnvio.Pendente;
            if (entrega.Status == StatusEnvio.Falha) entrega.ConcluidoEmUtc = _dt.UtcNow;
        }
        await _db.SaveChangesAsync(ct);
        if (entrega.Status == StatusEnvio.Pendente)
            throw new InvalidOperationException("Falha temporária na entrega do webhook; nova tentativa será agendada.");
    }

    /// <summary>
    /// BUG-133: conecta somente a IPs públicos/validados (revalidação no connect — anti DNS rebinding/TOCTOU).
    /// </summary>
    private static async ValueTask<Stream> ConectarWebhookValidadoAsync(SocketsHttpConnectionContext ctx, CancellationToken ct)
    {
        var host = ctx.DnsEndPoint.Host.Trim('[', ']');
        IPAddress[] ips = IPAddress.TryParse(host, out var literal)
            ? new[] { literal }
            : await Dns.GetHostAddressesAsync(host, ct);
        if (ips.Length == 0) throw new HttpRequestException("Host do webhook sem endereço.");
        if (ips.Any(WebhookSeguranca.IpProibido)) throw new HttpRequestException("Destino do webhook aponta para IP privado/loopback/link-local.");
        foreach (var ip in ips)
        {
            var socket = new Socket(ip.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await socket.ConnectAsync(new IPEndPoint(ip, ctx.DnsEndPoint.Port), ct);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch
            {
                socket.Dispose();
            }
        }
        throw new HttpRequestException("Não foi possível conectar ao destino do webhook.");
    }
}
