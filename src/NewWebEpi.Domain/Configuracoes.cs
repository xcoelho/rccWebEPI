namespace NewWebEpi.Domain;

public class AlertaNotificacao : EntityBase, ITenantEntity, ISoftDeletable
{
    public Guid EmpresaId { get; set; }
    public string Nome { get; set; } = "";
    public TipoAlerta Tipo { get; set; }
    public bool Ativo { get; set; } = true;
    public DateTimeOffset CriadoEmUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset AtualizadoEmUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ExcluidoEmUtc { get; set; }
    public Guid? ExcluidoPorUsuarioId { get; set; }
    public List<AlertaNotificacaoProduto> Produtos { get; set; } = new();
    public List<AlertaNotificacaoDestinatario> Destinatarios { get; set; } = new();
}

public class AlertaNotificacaoProduto
{
    public Guid EmpresaId { get; set; }
    public Guid AlertaId { get; set; }
    public Guid ProdutoId { get; set; }
    public Produto? Produto { get; set; }
}

public class AlertaNotificacaoDestinatario
{
    public Guid EmpresaId { get; set; }
    public Guid AlertaId { get; set; }
    public string Email { get; set; } = "";
}

public class NotificacaoEnvio : EntityBase, ITenantEntity
{
    public Guid EmpresaId { get; set; }
    public Guid? AlertaId { get; set; }
    public string Tipo { get; set; } = "";
    public string Assunto { get; set; } = "";
    public string Destinatarios { get; set; } = "";
    public StatusEnvio Status { get; set; } = StatusEnvio.Pendente;
    public string? Erro { get; set; }
    public string? PayloadJson { get; set; }
    public DateTimeOffset CriadoEmUtc { get; set; } = DateTimeOffset.UtcNow;
}

public class ApiChave : EntityBase, ITenantEntity
{
    public Guid EmpresaId { get; set; }
    public string Nome { get; set; } = "";
    public string Prefixo { get; set; } = "";
    public string ChaveHash { get; set; } = "";
    public DateTimeOffset? UltimoUsoEmUtc { get; set; }
    public DateTimeOffset? ExpiraEm { get; set; }
    public string? IpsPermitidos { get; set; }
    public bool Ativo { get; set; } = true;
    public Guid? CriadoPorUsuarioId { get; set; }
    public DateTimeOffset CriadoEmUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? RevogadaEmUtc { get; set; }
}

public class Webhook : EntityBase, ITenantEntity
{
    public Guid EmpresaId { get; set; }
    public string Nome { get; set; } = "";
    public string Url { get; set; } = "";
    public string Eventos { get; set; } = "";
    public string SegredoCriptografado { get; set; } = "";
    public bool Ativo { get; set; } = true;
    public DateTimeOffset CriadoEmUtc { get; set; } = DateTimeOffset.UtcNow;
}

public class WebhookEntrega : EntityBase, ITenantEntity
{
    public Guid EmpresaId { get; set; }
    public Guid WebhookId { get; set; }
    public string Evento { get; set; } = "";
    public string PayloadJson { get; set; } = "{}";
    public StatusEnvio Status { get; set; } = StatusEnvio.Pendente;
    public int Tentativas { get; set; }
    public string? RespostaHttp { get; set; }
    public DateTimeOffset CriadoEmUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ConcluidoEmUtc { get; set; }
}
