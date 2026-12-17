namespace NewWebEpi.Domain;

public class ModeloFicha : EntityBase, ITenantEntity, ISoftDeletable
{
    public Guid EmpresaId { get; set; }
    public string Nome { get; set; } = "";
    public string Titulo { get; set; } = "Ficha de Controle de EPI";
    public string Pagina { get; set; } = "A4";
    public string Orientacao { get; set; } = "Portrait";
    public int MargemSuperior { get; set; } = 36;
    public int MargemInferior { get; set; } = 36;
    public int MargemLateral { get; set; } = 36;
    public string? LogoStorageKey { get; set; }
    public string CorPrimaria { get; set; } = "#127a3c";
    public string CorSecundaria { get; set; } = "#10273d";
    public string Fonte { get; set; } = "Arial";
    public bool Padrao { get; set; }
    public DateTimeOffset CriadoEmUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset AtualizadoEmUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ExcluidoEmUtc { get; set; }
    public Guid? ExcluidoPorUsuarioId { get; set; }
    public List<ModeloFichaSecao> Secoes { get; set; } = new();
}

public class ModeloFichaSecao : EntityBase, ITenantEntity
{
    public Guid EmpresaId { get; set; }
    public Guid ModeloId { get; set; }
    public int Ordem { get; set; }
    public TipoSecaoFicha Tipo { get; set; }
    public string OpcoesJson { get; set; } = "{}";
}

public class FichaEmitida : EntityBase, ITenantEntity
{
    public Guid EmpresaId { get; set; }
    public Guid FuncionarioId { get; set; }
    public Funcionario? Funcionario { get; set; }
    public Guid ModeloId { get; set; }
    public string ModeloSnapshotJson { get; set; } = "{}";
    public string CodigoVerificacao { get; set; } = "";
    public DateOnly? PeriodoInicio { get; set; }
    public DateOnly? PeriodoFim { get; set; }
    public string StorageKey { get; set; } = "";
    public string HashSha256 { get; set; } = "";
    public Guid? EmitidoPorUsuarioId { get; set; }
    public DateTimeOffset EmitidoEmUtc { get; set; } = DateTimeOffset.UtcNow;
}
