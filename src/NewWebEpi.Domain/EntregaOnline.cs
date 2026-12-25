namespace NewWebEpi.Domain;

public enum StatusBiometria { Ativa = 1, Revogada = 2 }
public enum StatusEntregaPendente { AguardandoConfirmacao = 1, Confirmada = 2, Cancelada = 3, Expirada = 4 }
public enum ResultadoVerificacaoFacial { Pendente = 0, Aprovada = 1, Recusada = 2, Erro = 3 }
public enum MetodoConfirmacaoEntrega { BiometriaFacial = 1, SenhaDispositivo = 2, AutorizacaoSupervisor = 3 }
public enum OrigemEntrega { Online = 1, Offline = 2 }

public class FuncionarioBiometria : EntityBase, ITenantEntity
{
    public Guid EmpresaId { get; set; }
    public Guid FuncionarioId { get; set; }
    public string TemplateProtegido { get; set; } = "";
    public string Engine { get; set; } = "";
    public string ModeloVersao { get; set; } = "";
    public int Qualidade { get; set; }
    public StatusBiometria Status { get; set; } = StatusBiometria.Ativa;
    public string ConsentimentoVersao { get; set; } = "";
    public DateTimeOffset ConsentimentoAceitoEmUtc { get; set; }
    public Guid? CriadoPorUsuarioId { get; set; }
    public DateTimeOffset CriadoEmUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? RevogadoEmUtc { get; set; }
    public Guid? RevogadoPorUsuarioId { get; set; }
    public string? RevogadoMotivo { get; set; }
}

public class ConfiguracaoBiometria : EntityBase, ITenantEntity
{
    public Guid EmpresaId { get; set; }
    public bool ExigirConfirmacao { get; set; }
    public int LimiarSimilaridade { get; set; } = 85;
    public bool ExigirVivacidade { get; set; } = true;
    public bool PermitirFallbackSenha { get; set; }
    public bool PermitirFallbackSupervisor { get; set; }
    public DateTimeOffset AtualizadoEmUtc { get; set; } = DateTimeOffset.UtcNow;
    public Guid? AtualizadoPorUsuarioId { get; set; }
}

public class PontoEntrega : EntityBase, ITenantEntity
{
    public Guid EmpresaId { get; set; }
    public string Nome { get; set; } = "";
    public Guid ArmazemId { get; set; }
    public bool Ativo { get; set; } = true;
    public string? TokenHash { get; set; }
    public DateTimeOffset? TokenEmitidoEmUtc { get; set; }
    public string? CodigoPareamentoHash { get; set; }
    public DateTimeOffset? CodigoPareamentoExpiraEmUtc { get; set; }
    public DateTimeOffset? UltimoAcessoEmUtc { get; set; }
    public Guid? CriadoPorUsuarioId { get; set; }
    public DateTimeOffset CriadoEmUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? RevogadoEmUtc { get; set; }
}

public class EntregaPendente : EntityBase, ITenantEntity
{
    public Guid EmpresaId { get; set; }
    public Guid FuncionarioId { get; set; }
    public Funcionario? Funcionario { get; set; }
    public Guid ArmazemId { get; set; }
    public Armazem? Armazem { get; set; }
    public Guid PontoEntregaId { get; set; }
    public PontoEntrega? PontoEntrega { get; set; }
    public Guid OperadorUsuarioId { get; set; }
    public StatusEntregaPendente Status { get; set; } = StatusEntregaPendente.AguardandoConfirmacao;
    public string? Observacao { get; set; }
    public OrigemEntrega Origem { get; set; } = OrigemEntrega.Online;
    public Guid? ClientId { get; set; }
    public DateTimeOffset CriadaEmUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset ExpiraEmUtc { get; set; }
    public DateTimeOffset? ConfirmadaEmUtc { get; set; }
    public DateTimeOffset? CanceladaEmUtc { get; set; }
    public int TentativasFallback { get; set; }
    public Guid? RetiradaId { get; set; }
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();
    public List<EntregaPendenteItem> Itens { get; set; } = new();
}

public class EntregaPendenteItem : EntityBase, ITenantEntity
{
    public Guid EmpresaId { get; set; }
    public Guid EntregaId { get; set; }
    public Guid ProdutoId { get; set; }
    public Produto? Produto { get; set; }
    public Guid TamanhoId { get; set; }
    public ProdutoTamanho? Tamanho { get; set; }
    public Guid? CertificadoId { get; set; }
    public ProdutoCertificado? Certificado { get; set; }
    public decimal Quantidade { get; set; } = 1;
    public bool TamanhoAutorizado { get; set; }
    public string? AutorizadoPor { get; set; }
    public string? MotivoAutorizacao { get; set; }
    // BUG-101: supervisor da R03 autenticado na preparação (definido pelo servidor, nunca pelo formulário).
    public Guid? SupervisorUsuarioId { get; set; }
    public string? SupervisorNome { get; set; }
    public DateTimeOffset? AutorizadoEmUtc { get; set; }
}

public class VerificacaoFacial : EntityBase, ITenantEntity
{
    public Guid EmpresaId { get; set; }
    public Guid EntregaId { get; set; }
    public Guid FuncionarioId { get; set; }
    public Guid? FuncionarioBiometriaId { get; set; }
    public Guid PontoEntregaId { get; set; }
    public Guid OperadorUsuarioId { get; set; }
    public Guid DesafioId { get; set; } = Guid.NewGuid();
    public ResultadoVerificacaoFacial Resultado { get; set; } = ResultadoVerificacaoFacial.Pendente;
    public decimal? ScoreSimilaridade { get; set; }
    public bool? VivacidadeAprovada { get; set; }
    public string? Motivo { get; set; }
    public string? Engine { get; set; }
    public string? ModeloVersao { get; set; }
    public DateTimeOffset IniciadaEmUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset ExpiraEmUtc { get; set; }
    public DateTimeOffset? ConcluidaEmUtc { get; set; }
    public DateTimeOffset? UsadaEmUtc { get; set; }
}

public class ConfirmacaoEntrega : EntityBase, ITenantEntity
{
    public Guid EmpresaId { get; set; }
    public Guid EntregaId { get; set; }
    public Guid RetiradaId { get; set; }
    public Guid FuncionarioId { get; set; }
    public Guid PontoEntregaId { get; set; }
    public Guid OperadorUsuarioId { get; set; }
    public MetodoConfirmacaoEntrega Metodo { get; set; }
    public Guid? VerificacaoFacialId { get; set; }
    public Guid? SupervisorUsuarioId { get; set; }
    public string? SupervisorNome { get; set; }
    public string? MotivoFallback { get; set; }
    public string CodigoVerificacao { get; set; } = "";
    public DateTimeOffset ConfirmadoEmUtc { get; set; } = DateTimeOffset.UtcNow;
    public string? Ip { get; set; }
    public string? UserAgent { get; set; }
    public OrigemEntrega Origem { get; set; } = OrigemEntrega.Online;
    public Guid? ClientId { get; set; }
}
