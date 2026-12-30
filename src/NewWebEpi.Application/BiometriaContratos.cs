using System.Security.Cryptography;
using NewWebEpi.Domain;

namespace NewWebEpi.Application;

// ---------- Motor facial (contrato trocável) ----------
public sealed class FaceEnrollResult
{
    public bool Ok { get; init; }
    public string? Template { get; init; }
    public string? Engine { get; init; }
    public string? ModelVersion { get; init; }
    public int Quality { get; init; }
    public string? Erro { get; init; }
    public static FaceEnrollResult Falha(string erro, string? engine = null, string? modelVersion = null) =>
        new() { Ok = false, Erro = erro, Engine = engine, ModelVersion = modelVersion };
}

public sealed class FaceVerifyResult
{
    public bool Ok { get; init; }
    public decimal Score { get; init; }
    public bool Liveness { get; init; }
    public string? Engine { get; init; }
    public string? ModelVersion { get; init; }
    public int? Quality { get; init; }
    public string? Erro { get; init; }
    public static FaceVerifyResult Falha(string erro, string? engine = null, string? modelVersion = null) =>
        new() { Ok = false, Erro = erro, Engine = engine, ModelVersion = modelVersion };
}

public sealed class FaceEngineHealth
{
    public bool Ok { get; init; }
    public string? Engine { get; init; }
    public string? ModelVersion { get; init; }
    public string? Erro { get; init; }

    public bool IndicaPlaceholder =>
        Ok && (string.IsNullOrWhiteSpace(Engine) || string.IsNullOrWhiteSpace(ModelVersion) ||
        Engine.Contains("placeholder", StringComparison.OrdinalIgnoreCase) ||
        ModelVersion.Contains("placeholder", StringComparison.OrdinalIgnoreCase));

    public static FaceEngineHealth Saudavel(string? engine, string? modelVersion) =>
        new() { Ok = true, Engine = engine, ModelVersion = modelVersion };
    public static FaceEngineHealth Falha(string erro) =>
        new() { Ok = false, Erro = erro };
}

public interface IFaceBiometriaService
{
    bool EhStub { get; }
    Task<FaceEnrollResult> InscreverAsync(IReadOnlyList<string> framesJpegBase64, CancellationToken ct = default);
    Task<FaceVerifyResult> VerificarAsync(string template, IReadOnlyList<string> framesJpegBase64, int limiarSimilaridade, bool exigirVivacidade, CancellationToken ct = default);
    /// <summary>BUG-048: sonda comportamental (inscrever A → verificar A aprova; verificar B reprova).</summary>
    Task<bool> SondaAntiStubAsync(CancellationToken ct = default) => Task.FromResult(true);
    Task<FaceEngineHealth> ObterSaudeAsync(CancellationToken ct = default);
}

/// <summary>Criptografia de templates biométricos (Data Protection com propósito dedicado).</summary>
public interface IBiometriaTemplateProtector
{
    string Protect(string template);
    string Unprotect(string protegido);
}

// ---------- Regras puras de biometria ----------
public static class RegrasBiometria
{
    public const string VersaoConsentimentoAtual = "1.0";
    // BUG-130: nota 70 = cosseno 0,40 (permissivo demais para Facenet512); mínimo 83 (~0,66).
    public const int LimiarMinimo = 83;
    public const int LimiarMaximo = 95;
    public const int LimiarPadrao = 85;
    public const int QualidadeMinimaCadastro = 60;
    public const int MaxTentativasFaciais = 5;
    public const int ExpiracaoVerificacaoSegundos = 60;

    public static string? ValidarLimiar(int limiar) =>
        limiar is >= LimiarMinimo and <= LimiarMaximo ? null : $"O limiar de similaridade deve estar entre {LimiarMinimo} e {LimiarMaximo}.";

    public static bool ScoreAprovado(decimal score, int limiar) => score >= limiar;

    public static bool LivenessAprovada(bool liveness, bool exigir) => !exigir || liveness;

    public static bool PodeUsarFallbackSenha(bool permitirNaConfig, string? senhaDispositivoHash) =>
        permitirNaConfig && !string.IsNullOrWhiteSpace(senhaDispositivoHash);

    public static bool PodeUsarFallbackSupervisor(bool permitirNaConfig) => permitirNaConfig;

    public static bool QualidadeSuficiente(int qualidade) => qualidade >= QualidadeMinimaCadastro;

    public static bool DesafioUtilizavel(ResultadoVerificacaoFacial resultado, DateTimeOffset expiraEmUtc, DateTimeOffset agora) =>
        resultado == ResultadoVerificacaoFacial.Pendente && expiraEmUtc > agora;

    public static bool VerificacaoConfirmavel(ResultadoVerificacaoFacial resultado, DateTimeOffset expiraEmUtc, DateTimeOffset? usadaEmUtc, DateTimeOffset agora) =>
        resultado == ResultadoVerificacaoFacial.Aprovada && usadaEmUtc == null && expiraEmUtc > agora;

    public static bool TentativasExcedidas(int tentativas, int maximo = MaxTentativasFaciais) => tentativas >= maximo;

    // BUG-087: prazo de confirmação conta da conclusão da verificação (não do GET/desafio).
    public static bool VerificacaoConfirmavelAposConclusao(ResultadoVerificacaoFacial resultado, DateTimeOffset? concluidaEmUtc, DateTimeOffset? usadaEmUtc, DateTimeOffset agora, int janelaSegundos = ExpiracaoVerificacaoSegundos) =>
        resultado == ResultadoVerificacaoFacial.Aprovada && usadaEmUtc == null && concluidaEmUtc.HasValue
        && agora <= concluidaEmUtc.Value.AddSeconds(janelaSegundos);

    // BUG-087: falhas de infra/entrada não contam tentativas.
    public static bool ContaTentativaFacial(string? motivo, ResultadoVerificacaoFacial resultado) =>
        motivo is not ("erro_engine" or "frames_invalidos" or "desafio_expirado" or "template_invalido" or "sem_cadastro")
        && resultado != ResultadoVerificacaoFacial.Erro;
}

/// <summary>Senha do dispositivo (PBKDF2) — hash e verificação em tempo constante.</summary>
public static class SenhaDispositivo
{
    private const int Iteracoes = 100_000;
    private const int TamanhoSalt = 16;
    private const int TamanhoHash = 32;
    private const string Prefixo = "pbkdf2";

    public static string Hash(string senha)
    {
        var salt = RandomNumberGenerator.GetBytes(TamanhoSalt);
        var hash = Rfc2898DeriveBytes.Pbkdf2(senha, salt, Iteracoes, HashAlgorithmName.SHA256, TamanhoHash);
        return $"{Prefixo}${Iteracoes}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
    }

    public static bool Verificar(string? senha, string? hashArmazenado)
    {
        if (string.IsNullOrEmpty(senha) || string.IsNullOrWhiteSpace(hashArmazenado)) return false;
        var partes = hashArmazenado.Split('$');
        if (partes.Length != 4 || partes[0] != Prefixo) return false;
        if (!int.TryParse(partes[1], out var iteracoes) || iteracoes < 1) return false;
        byte[] salt, esperado;
        try
        {
            salt = Convert.FromBase64String(partes[2]);
            esperado = Convert.FromBase64String(partes[3]);
        }
        catch (FormatException) { return false; }
        var calculado = Rfc2898DeriveBytes.Pbkdf2(senha, salt, iteracoes, HashAlgorithmName.SHA256, esperado.Length);
        return CryptographicOperations.FixedTimeEquals(calculado, esperado);
    }
}

public static class CodigoEntrega
{
    private const string Alfabeto = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    public static string Gerar()
    {
        static string Bloco() => new(Enumerable.Range(0, 4).Select(_ => Alfabeto[RandomNumberGenerator.GetInt32(Alfabeto.Length)]).ToArray());
        return $"EPI-{Bloco()}-{Bloco()}";
    }
    public static string GerarCodigoPareamento()
    {
        // BUG-092.2: 8 bytes (64 bits) em vez de 4 (32 bits).
        var bytes = RandomNumberGenerator.GetBytes(8);
        var texto = Convert.ToHexString(bytes);
        return $"{texto[..4]}-{texto[4..8]}-{texto[8..12]}-{texto[12..16]}";
    }

    /// <summary>BUG-092.2: normaliza o código digitado (remove `-`/espaços) para casar com o hash.</summary>
    public static string NormalizarCodigoPareamento(string? codigo) =>
        (codigo ?? "").Replace("-", "").Replace(" ", "").Trim().ToUpperInvariant();
}

// ---------- Serviço de administração biométrica ----------
public sealed record CodigoPareamentoResultado(bool Ok, string? Codigo, string? Erro)
{
    public static CodigoPareamentoResultado Sucesso(string codigo) => new(true, codigo, null);
    public static CodigoPareamentoResultado Falha(string erro) => new(false, null, erro);
}

public sealed record PareamentoResultado(bool Ok, string? Token, Guid? PontoEntregaId, Guid? ArmazemId, string? PontoNome, string? Erro)
{
    public static PareamentoResultado Sucesso(string token, PontoEntrega ponto) =>
        new(true, token, ponto.Id, ponto.ArmazemId, ponto.Nome, null);
    public static PareamentoResultado Falha(string erro) => new(false, null, null, null, null, erro);
}

public interface IBiometriaService
{
    Task<ConfiguracaoBiometria> ObterConfigAsync(Guid empresaId, CancellationToken ct = default);
    Task<ConfiguracaoBiometria> GarantirConfigAsync(Guid empresaId, CancellationToken ct = default);
    Task<OperacaoResultado> SalvarConfigAsync(bool exigirConfirmacao, int limiarSimilaridade, bool exigirVivacidade,
        bool permitirFallbackSenha, bool permitirFallbackSupervisor, CancellationToken ct = default);
    Task<OperacaoResultado> CapturarAsync(Guid funcionarioId, string consentimentoVersao, IReadOnlyList<string> framesJpegBase64, CancellationToken ct = default);
    Task<OperacaoResultado> RevogarAsync(Guid funcionarioId, string? motivo, CancellationToken ct = default);
    Task<OperacaoResultado> SalvarPontoAsync(Guid? id, string nome, Guid armazemId, CancellationToken ct = default);
    Task<CodigoPareamentoResultado> GerarCodigoPareamentoAsync(Guid pontoId, CancellationToken ct = default);
    Task<OperacaoResultado> RevogarPontoAsync(Guid pontoId, CancellationToken ct = default);
    Task<PareamentoResultado> ParearAsync(string codigo, CancellationToken ct = default);
    Task<PontoEntrega?> ValidarTokenDispositivoAsync(string token, CancellationToken ct = default);
}

// ---------- Entrada de confirmação / preparo de retirada ----------
public sealed class ConfirmacaoRetiradaInput
{
    public Guid? EntregaPendenteId { get; set; }
    public Guid? VerificacaoFacialId { get; set; }
    public MetodoConfirmacaoEntrega Metodo { get; set; } = MetodoConfirmacaoEntrega.BiometriaFacial;
    public Guid? PontoEntregaId { get; set; }
    public Guid? SupervisorUsuarioId { get; set; }
    public string? SupervisorNome { get; set; }
    public string? SupervisorSenha { get; set; }
    public string? SenhaDispositivo { get; set; }
    public string? MotivoFallback { get; set; }
    public Guid? ClientId { get; set; }
}

public sealed record SupervisorOpcao(Guid Id, string Nome);

public sealed class RetiradaPreparoResultado
{
    // BUG-051 (D3): candidatos a supervisor da R03 (contas com permissão de edição).
    public List<SupervisorOpcao> Supervisores { get; set; } = new();
    public List<Funcionario> Funcionarios { get; set; } = new();
    public List<Armazem> Armazens { get; set; } = new();
    public Guid? FuncionarioId { get; set; }
    public Guid? ArmazemId { get; set; }
    public Funcionario? Funcionario { get; set; }
    public List<ItemRetiradaPreparo> Itens { get; set; } = new();
    public string? Erro { get; set; }
}

public sealed class ItemRetiradaPreparo
{
    public Produto Produto { get; set; } = null!;
    public decimal QuantidadeSugerida { get; set; }
    public int PeriodoDias { get; set; }
    public Guid? TamanhoFixoId { get; set; }
    public int RegraBloqueio { get; set; }
    public StatusUsoEpi? StatusUso { get; set; }
    public int? DiasRestantes { get; set; }
    public bool RetiradaObrigatoria { get; set; }
    public bool Bloqueado { get; set; }
    public DateTimeOffset? UltimaRetirada { get; set; }
}
