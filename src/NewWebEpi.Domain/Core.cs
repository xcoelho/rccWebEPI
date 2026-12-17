namespace NewWebEpi.Domain;

public class Empresa : EntityBase
{
    public string Slug { get; set; } = "";
    public string RazaoSocial { get; set; } = "";
    public string NomeFantasia { get; set; } = "";
    public string Cnpj { get; set; } = "";
    public string? Logradouro { get; set; }
    public string? Numero { get; set; }
    public string? Complemento { get; set; }
    public string? Bairro { get; set; }
    public string? Cidade { get; set; }
    public string? Estado { get; set; }
    public string? Cep { get; set; }
    public string? LogoStorageKey { get; set; }
    public bool Ativo { get; set; } = true;
    public DateTimeOffset CriadoEmUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset AtualizadoEmUtc { get; set; } = DateTimeOffset.UtcNow;
}

public class RegraNegocio : EntityBase, ITenantEntity
{
    public Guid EmpresaId { get; set; }
    public bool RetiradaObrigatoria { get; set; } = true;
    public bool BloqueioTamanhoPorFuncionario { get; set; } = true;
    public bool CapturaAutomaticaTamanhos { get; set; } = true;
    public int JanelaAvisoVencimentoDias { get; set; } = 30;
    public decimal EstoqueBaixoPadrao { get; set; } = 10;
    public DateTimeOffset AtualizadoEmUtc { get; set; } = DateTimeOffset.UtcNow;
    public Guid? AtualizadoPorUsuarioId { get; set; }
}

public class NivelAcesso : EntityBase, ITenantEntity, ISoftDeletable
{
    public Guid EmpresaId { get; set; }
    public string Nome { get; set; } = "";
    public string? Descricao { get; set; }
    public bool TodosSetores { get; set; } = true;
    public DateTimeOffset CriadoEmUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset AtualizadoEmUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ExcluidoEmUtc { get; set; }
    public Guid? ExcluidoPorUsuarioId { get; set; }
    public List<NivelAcessoSetor> Setores { get; set; } = new();
    public List<NivelAcessoPermissao> Permissoes { get; set; } = new();
}

public class NivelAcessoSetor
{
    public Guid EmpresaId { get; set; }
    public Guid NivelAcessoId { get; set; }
    public Guid SetorId { get; set; }
}

public class NivelAcessoPermissao
{
    public Guid EmpresaId { get; set; }
    public Guid NivelAcessoId { get; set; }
    public string Entidade { get; set; } = "";
    public bool Visualizar { get; set; }
    public bool Editar { get; set; }
}

public class TokenUsuario : EntityBase, ITenantEntity
{
    public Guid EmpresaId { get; set; }
    public Guid UsuarioId { get; set; }
    public TipoTokenUsuario Tipo { get; set; }
    public string TokenHash { get; set; } = "";
    public DateTimeOffset ExpiraEmUtc { get; set; }
    public DateTimeOffset? UsadoEmUtc { get; set; }
}

public class AuditLog : EntityBase, ITenantEntity
{
    public Guid EmpresaId { get; set; }
    public Guid? UsuarioId { get; set; }
    public string? UsuarioNome { get; set; }
    public string? UsuarioEmail { get; set; }
    public string Origem { get; set; } = "Web";
    public string Acao { get; set; } = "";
    public string Entidade { get; set; } = "";
    public string? EntidadeId { get; set; }
    public string? Descricao { get; set; }
    public string? DadosAntes { get; set; }
    public string? DadosDepois { get; set; }
    public string? Ip { get; set; }
    public string? UserAgent { get; set; }
    public DateTimeOffset CriadoEmUtc { get; set; } = DateTimeOffset.UtcNow;
}

public class Exportacao : EntityBase, ITenantEntity
{
    public Guid EmpresaId { get; set; }
    public string Tipo { get; set; } = "";
    public string ParametrosJson { get; set; } = "{}";
    public StatusExportacao Status { get; set; } = StatusExportacao.Pendente;
    public int Progresso { get; set; }
    public int Total { get; set; }
    public string? StorageKey { get; set; }
    public string? NomeArquivo { get; set; }
    public string? MensagemErro { get; set; }
    public Guid? UsuarioId { get; set; }
    public DateTimeOffset CriadoEmUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? IniciadoEmUtc { get; set; }
    public DateTimeOffset? ConcluidoEmUtc { get; set; }
}
