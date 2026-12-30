using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using NewWebEpi.Application;

namespace NewWebEpi.Infrastructure.Services;

/// <summary>Opções do cliente HTTP do face-engine (timeout + circuit breaker).</summary>
public sealed class FaceEngineOptions
{
    public const string SectionName = "FaceEngine";
    public int TimeoutSeconds { get; set; } = 15;
    public bool CircuitBreakerEnabled { get; set; } = true;
    public int CircuitBreakerFalhasConsecutivas { get; set; } = 5;
    public int CircuitBreakerAbertoSegundos { get; set; } = 30;

    public void Normalizar()
    {
        if (TimeoutSeconds < 1 || TimeoutSeconds > 120) TimeoutSeconds = 15;
        if (CircuitBreakerFalhasConsecutivas < 1 || CircuitBreakerFalhasConsecutivas > 20) CircuitBreakerFalhasConsecutivas = 5;
        if (CircuitBreakerAbertoSegundos < 1 || CircuitBreakerAbertoSegundos > 600) CircuitBreakerAbertoSegundos = 30;
    }
}

/// <summary>
/// Circuit breaker simples e thread-safe do face-engine.
/// Conta apenas falhas de transporte/5xx (não regras de negócio como liveness/score).
/// Após N falhas consecutivas, abre por um tempo configurável; ao expirar, permite uma
/// tentativa de meia-abertura. Enquanto aberto, as chamadas falham fechadas sem tocar a rede.
/// </summary>
public sealed class FaceEngineCircuitBreaker
{
    private readonly object _lock = new();
    private readonly Func<DateTimeOffset> _agoraFn;
    private int _falhasConsecutivas;
    private DateTimeOffset _abertoAteUtc = DateTimeOffset.MinValue;
    private bool _meiaAberturaEmAndamento;

    public FaceEngineCircuitBreaker(Func<DateTimeOffset>? agoraFn = null) => _agoraFn = agoraFn ?? (() => DateTimeOffset.UtcNow);

    public bool PermitirChamada(DateTimeOffset agora)
    {
        lock (_lock)
        {
            if (_falhasConsecutivas < LimiarConfig) return true;
            if (agora < _abertoAteUtc) return false;
            if (_meiaAberturaEmAndamento) return false;
            _meiaAberturaEmAndamento = true;
            return true;
        }
    }

    public void RegistrarSucesso()
    {
        lock (_lock)
        {
            _falhasConsecutivas = 0;
            _abertoAteUtc = DateTimeOffset.MinValue;
            _meiaAberturaEmAndamento = false;
        }
    }

    public void RegistrarFalha(DateTimeOffset agora)
    {
        lock (_lock)
        {
            var eraMeiaAbertura = _meiaAberturaEmAndamento;
            _meiaAberturaEmAndamento = false;
            _falhasConsecutivas++;
            if (_falhasConsecutivas >= LimiarConfig || eraMeiaAbertura)
                _abertoAteUtc = agora.AddSeconds(PausaConfig);
        }
    }

    /// <summary>Libera a sonda de meia-abertura sem contar falha (cancelamento do cliente ou exceção inesperada).</summary>
    public void LiberarSonda()
    {
        lock (_lock) { _meiaAberturaEmAndamento = false; }
    }

    public bool EstaAberto(DateTimeOffset agora)
    {
        lock (_lock) return _falhasConsecutivas >= LimiarConfig && agora < _abertoAteUtc;
    }

    public int FalhasConsecutivas
    {
        get { lock (_lock) return _falhasConsecutivas; }
    }

    internal int LimiarConfig { get; set; } = 5;
    internal int PausaConfig { get; set; } = 30;
}

/// <summary>
/// Stub determinístico para desenvolvimento/testes. Não faz reconhecimento real:
/// decide o resultado por marcadores nos frames (DEV_LIVENESS_FAIL, DEV_LOW_SCORE, DEV_ERROR, DEV_ENROLL_FAIL).
/// Nunca deve ser usado em Production (bloqueado na DI).
/// </summary>
public sealed class DevFaceBiometriaService : IFaceBiometriaService
{
    public const string Engine = "dev-stub";
    public const string ModelVersion = "dev-1.0";
    public bool EhStub => true;

    private static bool Contem(byte[] bytes, string marcador) =>
        bytes.Length > 0 && bytes.AsSpan().IndexOf(Encoding.ASCII.GetBytes(marcador)) >= 0;

    private static bool Decodificar(string? frame, out byte[] bytes, out string? erro)
    {
        bytes = Array.Empty<byte>();
        erro = null;
        if (string.IsNullOrWhiteSpace(frame)) { erro = "Frame vazio."; return false; }
        try
        {
            var limpo = frame.Trim();
            var virgula = limpo.IndexOf(',');
            if (limpo.StartsWith("data:", StringComparison.OrdinalIgnoreCase) && virgula >= 0) limpo = limpo[(virgula + 1)..];
            var dados = limpo.Length > 3_000_000 ? limpo[..3_000_000] : limpo;
            bytes = Convert.FromBase64String(dados);
            if (bytes.Length == 0) { erro = "Frame inválido."; return false; }
            return true;
        }
        catch (FormatException)
        {
            erro = "Frame em base64 inválido.";
            return false;
        }
    }

    public Task<FaceEnrollResult> InscreverAsync(IReadOnlyList<string> framesJpegBase64, CancellationToken ct = default)
    {
        if (framesJpegBase64 == null || framesJpegBase64.Count != 3)
            return Task.FromResult(FaceEnrollResult.Falha("São necessários 3 frames para o cadastro facial.", Engine, ModelVersion));
        using var sha = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
        foreach (var frame in framesJpegBase64)
        {
            if (!Decodificar(frame, out var bytes, out var erro))
                return Task.FromResult(FaceEnrollResult.Falha(erro ?? "Frame inválido.", Engine, ModelVersion));
            if (Contem(bytes, "DEV_ENROLL_FAIL") || Contem(bytes, "DEV_ERROR"))
                return Task.FromResult(FaceEnrollResult.Falha("Captura facial recusada pelo stub de desenvolvimento.", Engine, ModelVersion));
            sha.AppendData(bytes);
        }
        var hash = Convert.ToHexString(sha.GetHashAndReset()).ToLowerInvariant();
        return Task.FromResult(new FaceEnrollResult
        {
            Ok = true, Template = $"devv1:{hash}", Engine = Engine, ModelVersion = ModelVersion, Quality = 92
        });
    }

    public Task<FaceVerifyResult> VerificarAsync(string template, IReadOnlyList<string> framesJpegBase64, int limiarSimilaridade, bool exigirVivacidade, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(template))
            return Task.FromResult(FaceVerifyResult.Falha("Template ausente.", Engine, ModelVersion));
        if (framesJpegBase64 == null || framesJpegBase64.Count == 0)
            return Task.FromResult(FaceVerifyResult.Falha("Frames ausentes.", Engine, ModelVersion));

        var liveness = true;
        var baixoScore = false;
        foreach (var frame in framesJpegBase64)
        {
            if (!Decodificar(frame, out var bytes, out var erro))
                return Task.FromResult(FaceVerifyResult.Falha(erro ?? "Frame inválido.", Engine, ModelVersion));
            if (Contem(bytes, "DEV_ERROR"))
                return Task.FromResult(FaceVerifyResult.Falha("Falha simulada do motor facial.", Engine, ModelVersion));
            if (Contem(bytes, "DEV_LIVENESS_FAIL")) liveness = false;
            if (Contem(bytes, "DEV_LOW_SCORE")) baixoScore = true;
        }
        var score = baixoScore ? Math.Max(0m, limiarSimilaridade - 20m) : 96m;
        return Task.FromResult(new FaceVerifyResult
        {
            Ok = true, Score = score, Liveness = liveness, Engine = Engine, ModelVersion = ModelVersion, Quality = 91
        });
    }

    public Task<FaceEngineHealth> ObterSaudeAsync(CancellationToken ct = default) =>
        Task.FromResult(FaceEngineHealth.Saudavel(Engine, ModelVersion));

    // BUG-048: o stub dev reprova na sonda por design (aprova qualquer template).
    public Task<bool> SondaAntiStubAsync(CancellationToken ct = default) => Task.FromResult(false);
}

/// <summary>Cliente HTTP do face-engine interno. API key interna, timeout, circuit breaker e falha fechada (sem bypass).</summary>
public sealed class HttpFaceBiometriaService : IFaceBiometriaService
{
    private readonly HttpClient _http;
    private readonly string? _apiKey;
    private readonly ILogger<HttpFaceBiometriaService>? _log;
    private readonly FaceEngineOptions _opcoes;
    private readonly FaceEngineCircuitBreaker _circuito;
    private readonly Func<DateTimeOffset> _agoraFn;
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);
    public bool EhStub => false;

    public HttpFaceBiometriaService(IConfiguration cfg, ILogger<HttpFaceBiometriaService>? log = null)
        : this(cfg, log, null, null, null)
    {
    }

    public HttpFaceBiometriaService(IConfiguration cfg, ILogger<HttpFaceBiometriaService>? log,
        HttpMessageHandler? handler, FaceEngineCircuitBreaker? circuito, Func<DateTimeOffset>? agoraFn)
    {
        _log = log;
        _opcoes = cfg.GetSection(FaceEngineOptions.SectionName).Get<FaceEngineOptions>() ?? new FaceEngineOptions();
        _opcoes.Normalizar();
        var baseUrl = cfg["FaceEngine:BaseUrl"] ?? "";
        _apiKey = cfg["FaceEngine:ApiKey"];
        _circuito = circuito ?? new FaceEngineCircuitBreaker(agoraFn)
        {
            LimiarConfig = _opcoes.CircuitBreakerFalhasConsecutivas,
            PausaConfig = _opcoes.CircuitBreakerAbertoSegundos
        };
        _agoraFn = agoraFn ?? (() => DateTimeOffset.UtcNow);
        // Auditoria §5 (melhoria 1): pool com vida curta — evita conexão/IP obsoleto após restart do motor.
        _http = handler == null
            ? new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(2) }) { BaseAddress = Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) ? uri : null, Timeout = TimeSpan.FromSeconds(_opcoes.TimeoutSeconds) }
            : new HttpClient(handler, disposeHandler: false)
            {
                BaseAddress = Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri2) ? uri2 : null,
                Timeout = TimeSpan.FromSeconds(_opcoes.TimeoutSeconds)
            };
        if (!string.IsNullOrWhiteSpace(_apiKey)) _http.DefaultRequestHeaders.Add("X-API-Key", _apiKey);
    }

    /// <summary>Expõe o estado do circuit breaker para testes e diagnóstico.</summary>
    public FaceEngineCircuitBreaker Circuito => _circuito;

    private sealed class EnrollResponse { public string? Template { get; set; } public string? Engine { get; set; } public string? ModelVersion { get; set; } public int Quality { get; set; } public string? Erro { get; set; } }
    private sealed class VerifyResponse { public decimal Score { get; set; } public bool Liveness { get; set; } public string? Engine { get; set; } public string? ModelVersion { get; set; } public int? Quality { get; set; } public string? Erro { get; set; } }
    private sealed class HealthResponse { public string? Status { get; set; } public string? Engine { get; set; } public string? ModelVersion { get; set; } }

    private void RegistrarFalhaTransporte(string operacao, Exception? ex = null)
    {
        if (!_opcoes.CircuitBreakerEnabled) return;
        _circuito.RegistrarFalha(_agoraFn());
        if (_log != null)
        {
            if (ex != null) _log.LogWarning(ex, "Falha ao chamar face-engine ({Operacao}). Falhas consecutivas={Falhas}.", operacao, _circuito.FalhasConsecutivas);
            else _log.LogWarning("Falha ao chamar face-engine ({Operacao}). Falhas consecutivas={Falhas}.", operacao, _circuito.FalhasConsecutivas);
        }
    }

    public async Task<FaceEngineHealth> ObterSaudeAsync(CancellationToken ct = default)
    {
        if (_http.BaseAddress == null) return FaceEngineHealth.Falha("FaceEngine:BaseUrl não configurada.");
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(Math.Min(5, _opcoes.TimeoutSeconds)));
            using var resp = await _http.GetAsync("/health", timeout.Token);
            if (!resp.IsSuccessStatusCode)
                return FaceEngineHealth.Falha($"Health do face-engine retornou HTTP {(int)resp.StatusCode}.");
            var body = await resp.Content.ReadFromJsonAsync<HealthResponse>(JsonOpts, timeout.Token);
            if (body == null) return FaceEngineHealth.Falha("Resposta inválida do health do face-engine.");
            if (!string.Equals(body.Status, "ok", StringComparison.OrdinalIgnoreCase))
                return FaceEngineHealth.Falha($"face-engine reportou status \"{body.Status}\".");
            return FaceEngineHealth.Saudavel(body.Engine, body.ModelVersion);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return FaceEngineHealth.Falha("Verificação de saúde do face-engine cancelada.");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or NotSupportedException)
        {
            return FaceEngineHealth.Falha($"Falha ao consultar health do face-engine: {ex.Message}");
        }
    }

    // BUG-048: sonda comportamental — inscreve A, verificar A deve aprovar e B deve reprovar.
    // Um stub que aprova qualquer template (mesmo renomeado) falha aqui.
    // Usa fotos reais públicas (SondaFaces): o motor real rejeita frames sintéticos
    // ("nenhum rosto detectado"), então a sonda precisa de rostos de verdade.
    public async Task<bool> SondaAntiStubAsync(CancellationToken ct = default)
    {
        var framesA = new[] { SondaFaces.A, SondaFaces.A, SondaFaces.A };
        var framesB = new[] { SondaFaces.B, SondaFaces.B, SondaFaces.B };
        var enroll = await InscreverAsync(framesA, ct);
        if (!enroll.Ok || string.IsNullOrWhiteSpace(enroll.Template)) return false;
        var mesmo = await VerificarAsync(enroll.Template, framesA, RegrasBiometria.LimiarPadrao, exigirVivacidade: false, ct);
        if (!mesmo.Ok || !RegrasBiometria.ScoreAprovado(mesmo.Score, RegrasBiometria.LimiarPadrao)) return false;
        var outro = await VerificarAsync(enroll.Template, framesB, RegrasBiometria.LimiarPadrao, exigirVivacidade: false, ct);
        // Outra pessoa aprovada = stub. Sem aprovação (score baixo OU erro 4xx "sem rosto")
        // é o comportamento esperado de um motor real diante de um rosto alheio.
        return !(outro.Ok && RegrasBiometria.ScoreAprovado(outro.Score, RegrasBiometria.LimiarPadrao));
    }

    public async Task<FaceEnrollResult> InscreverAsync(IReadOnlyList<string> framesJpegBase64, CancellationToken ct = default)
    {
        if (_http.BaseAddress == null) return FaceEnrollResult.Falha("FaceEngine:BaseUrl não configurada.");
        if (_opcoes.CircuitBreakerEnabled && !_circuito.PermitirChamada(_agoraFn()))
        {
            _log?.LogWarning("face-engine enroll bloqueado pelo circuit breaker (aberto até {Ate}).", _opcoes.CircuitBreakerAbertoSegundos);
            return FaceEnrollResult.Falha("Motor facial temporariamente indisponível.");
        }
        try
        {
            using var resp = await _http.PostAsJsonAsync("/v1/enroll", new { frames = framesJpegBase64 }, JsonOpts, ct);
            if (!resp.IsSuccessStatusCode)
            {
                if ((int)resp.StatusCode >= 500) RegistrarFalhaTransporte("enroll");
                else _circuito.RegistrarSucesso();
                _log?.LogWarning("face-engine enroll retornou {Status}", (int)resp.StatusCode);
                return FaceEnrollResult.Falha("Motor facial retornou erro no cadastro.");
            }
            var body = await resp.Content.ReadFromJsonAsync<EnrollResponse>(JsonOpts, ct);
            if (body == null || string.IsNullOrWhiteSpace(body.Template))
            {
                _circuito.RegistrarSucesso();
                return FaceEnrollResult.Falha(body?.Erro ?? "Motor facial não retornou template.", body?.Engine, body?.ModelVersion);
            }
            _circuito.RegistrarSucesso();
            return new FaceEnrollResult { Ok = true, Template = body.Template, Engine = body.Engine ?? "face-engine", ModelVersion = body.ModelVersion ?? "v1", Quality = body.Quality };
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            _log?.LogInformation("face-engine enroll cancelado pelo cliente.");
            return FaceEnrollResult.Falha("Requisição cancelada.");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or NotSupportedException)
        {
            RegistrarFalhaTransporte("enroll", ex);
            return FaceEnrollResult.Falha("Motor facial indisponível.");
        }
        finally
        {
            _circuito.LiberarSonda();
        }
    }

    public async Task<FaceVerifyResult> VerificarAsync(string template, IReadOnlyList<string> framesJpegBase64, int limiarSimilaridade, bool exigirVivacidade, CancellationToken ct = default)
    {
        if (_http.BaseAddress == null) return FaceVerifyResult.Falha("FaceEngine:BaseUrl não configurada.");
        if (_opcoes.CircuitBreakerEnabled && !_circuito.PermitirChamada(_agoraFn()))
        {
            _log?.LogWarning("face-engine verify bloqueado pelo circuit breaker (aberto até {Ate}s).", _opcoes.CircuitBreakerAbertoSegundos);
            return FaceVerifyResult.Falha("Motor facial temporariamente indisponível.");
        }
        try
        {
            using var resp = await _http.PostAsJsonAsync("/v1/verify", new { template, frames = framesJpegBase64, threshold = limiarSimilaridade, requireLiveness = exigirVivacidade }, JsonOpts, ct);
            if (!resp.IsSuccessStatusCode)
            {
                if ((int)resp.StatusCode >= 500) RegistrarFalhaTransporte("verify");
                else _circuito.RegistrarSucesso();
                _log?.LogWarning("face-engine verify retornou {Status}", (int)resp.StatusCode);
                return FaceVerifyResult.Falha("Motor facial retornou erro na verificação.");
            }
            var body = await resp.Content.ReadFromJsonAsync<VerifyResponse>(JsonOpts, ct);
            if (body == null)
            {
                _circuito.RegistrarSucesso();
                return FaceVerifyResult.Falha("Resposta inválida do motor facial.");
            }
            _circuito.RegistrarSucesso();
            if (!string.IsNullOrWhiteSpace(body.Erro)) return FaceVerifyResult.Falha(body.Erro, body.Engine, body.ModelVersion);
            return new FaceVerifyResult
            {
                Ok = true, Score = body.Score, Liveness = body.Liveness, Engine = body.Engine ?? "face-engine",
                ModelVersion = body.ModelVersion ?? "v1", Quality = body.Quality
            };
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            _log?.LogInformation("face-engine verify cancelado pelo cliente.");
            return FaceVerifyResult.Falha("Requisição cancelada.");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or NotSupportedException)
        {
            RegistrarFalhaTransporte("verify", ex);
            return FaceVerifyResult.Falha("Motor facial indisponível.");
        }
        finally
        {
            _circuito.LiberarSonda();
        }
    }
}
