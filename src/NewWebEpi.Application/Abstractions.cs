using NewWebEpi.Domain;

namespace NewWebEpi.Application;

public interface ITenantContext
{
    Guid? EmpresaId { get; }
    string? Slug { get; }
    string? NomeEmpresa { get; }
    string? LogoStorageKey { get; }
    bool Bypass { get; }
    IReadOnlyCollection<Guid>? SetoresPermitidos { get; }
    void DefinirEmpresa(Guid id, string slug, string nome, string? logoKey);
    void DefinirSetoresPermitidos(IReadOnlyCollection<Guid>? setores);
    void DefinirBypass(bool bypass);
}

public interface ICurrentUser
{
    Guid? Id { get; }
    string? Nome { get; }
    string? Email { get; }
    bool IsAdminRC { get; }
    bool IsAuthenticated { get; }
    Guid? FuncionarioId { get; }
    Guid? NivelAcessoId { get; }
    string? Ip { get; }
    string? UserAgent { get; }
}

public interface IDateTimeProvider
{
    DateTimeOffset UtcNow { get; }
    DateOnly Hoje { get; }
    TimeZoneInfo TimeZone { get; }
    DateTimeOffset ParaLocal(DateTimeOffset utc);
}

public interface IFileStorageService
{
    Task<string> SalvarAsync(Guid? empresaId, string tipo, Stream conteudo, string extensao, CancellationToken ct = default);
    Task<byte[]> LerAsync(string chave, CancellationToken ct = default);
    Task<Stream> AbrirLeituraAsync(string chave, CancellationToken ct = default);
    Task<bool> ExisteAsync(string chave, CancellationToken ct = default);
    Task ExcluirAsync(string chave, CancellationToken ct = default);
    Task<bool> TestarEscritaAsync(CancellationToken ct = default);
}

public interface IAuditService
{
    Task RegistrarAsync(string acao, string entidade, string? entidadeId = null, string? descricao = null,
        object? antes = null, object? depois = null, Guid? empresaId = null, string? origem = null, CancellationToken ct = default);
}

public interface IEmailSenderService
{
    Task EnviarAsync(EmailMessage mensagem, CancellationToken ct = default);
}

public interface IExportService
{
    byte[] Gerar(ExportTable tabela, TipoExportacao formato);
    string ContentType(TipoExportacao formato);
    string Extensao(TipoExportacao formato);
}

public interface IImportService
{
    Task<List<Dictionary<string, string>>> LerAsync(Stream conteudo, string nomeArquivo, CancellationToken ct = default);
    byte[] GerarModelo(string[] cabecalhos, string[] exemplo);
}

public interface IJobScheduler
{
    void AgendarExportacao(Guid exportacaoId);
    void AgendarLoteFichas(Guid exportacaoId);
    void AgendarCalculoUso(Guid empresaId);
    void AgendarNotificacoes(Guid empresaId, TipoAlerta tipo);
    void AgendarWebhook(Guid entregaId);
}

public interface IPdfFichaGenerator
{
    byte[] Gerar(FichaPdfModel modelo);
    byte[] RenderizarPng(FichaPdfModel modelo, int pagina = 1);
}

public interface IEstoqueService
{
    Task<OperacaoResultado> RegistrarEntradaAsync(Guid armazemId, Guid produtoId, Guid tamanhoId, Guid? certificadoId, decimal quantidade, string? motivo, Guid? usuarioId, Guid? origemId = null, OrigemMovimentacao origem = OrigemMovimentacao.Manual, CancellationToken ct = default);
    Task<OperacaoResultado> AjustarAsync(Guid armazemId, Guid produtoId, Guid tamanhoId, Guid? certificadoId, decimal novaQuantidade, string motivo, Guid? usuarioId, CancellationToken ct = default);
    Task<OperacaoResultado> TransferirAsync(Guid armazemOrigemId, Guid armazemDestinoId, Guid produtoId, Guid tamanhoId, Guid? certificadoId, decimal quantidade, string? motivo, Guid? usuarioId, CancellationToken ct = default);
}

public interface ITransacaoService
{
    Task<OperacaoResultado> RegistrarRetiradaAsync(RetiradaInput input, CancellationToken ct = default);
    Task<OperacaoResultado> ValidarRetiradaAsync(RetiradaInput input, CancellationToken ct = default);
    Task<OperacaoResultado> RegistrarRetiradaConfirmadaAsync(RetiradaInput input, ConfirmacaoRetiradaInput confirmacao, CancellationToken ct = default);
    Task<OperacaoResultado> RegistrarDevolucaoAsync(DevolucaoInput input, CancellationToken ct = default);
    Task<OperacaoResultado> RegistrarTrocaAsync(TrocaInput input, CancellationToken ct = default);
    Task<int> RecalcularTempoUsoAsync(Guid empresaId, CancellationToken ct = default);
}

public interface INotificacaoService
{
    // BUG-147: alertaId restringe ao alerta escolhido; ignorarDedup é usado no disparo manual.
    Task<int> DispararAsync(Guid empresaId, TipoAlerta tipo, string? contexto = null, CancellationToken ct = default, Guid? alertaId = null, bool ignorarDedup = false);
}

public interface ISecretProtector
{
    string Protect(string segredo);
    string Unprotect(string protegido);
}
