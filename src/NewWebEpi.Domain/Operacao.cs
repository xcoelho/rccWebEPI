namespace NewWebEpi.Domain;

public class Grupo : EntityBase, ITenantEntity, ISoftDeletable
{
    public Guid EmpresaId { get; set; }
    public string Nome { get; set; } = "";
    public DateTimeOffset CriadoEmUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset AtualizadoEmUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ExcluidoEmUtc { get; set; }
    public Guid? ExcluidoPorUsuarioId { get; set; }
    public List<GrupoProduto> Produtos { get; set; } = new();
    public List<GrupoTreinamento> Treinamentos { get; set; } = new();
}

public class GrupoProduto
{
    public Guid EmpresaId { get; set; }
    public Guid GrupoId { get; set; }
    public Guid ProdutoId { get; set; }
    public Produto? Produto { get; set; }
    public decimal Quantidade { get; set; } = 1;
    public int PeriodoDias { get; set; } = 30;
}

public class Treinamento : EntityBase, ITenantEntity, ISoftDeletable
{
    public Guid EmpresaId { get; set; }
    public string Nome { get; set; } = "";
    public string? Descricao { get; set; }
    public DateTimeOffset CriadoEmUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset AtualizadoEmUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ExcluidoEmUtc { get; set; }
    public Guid? ExcluidoPorUsuarioId { get; set; }
    public List<TreinamentoArquivo> Arquivos { get; set; } = new();
    public List<TreinamentoVideo> Videos { get; set; } = new();
}

public class TreinamentoArquivo : EntityBase, ITenantEntity
{
    public Guid EmpresaId { get; set; }
    public Guid TreinamentoId { get; set; }
    public string NomeOriginal { get; set; } = "";
    public string StorageKey { get; set; } = "";
    public string ContentType { get; set; } = "application/pdf";
    public long TamanhoBytes { get; set; }
    public DateTimeOffset CriadoEmUtc { get; set; } = DateTimeOffset.UtcNow;
}

public class TreinamentoVideo : EntityBase, ITenantEntity
{
    public Guid EmpresaId { get; set; }
    public Guid TreinamentoId { get; set; }
    public string NomeOriginal { get; set; } = "";
    public string StorageKey { get; set; } = "";
    public string ContentType { get; set; } = "video/mp4";
    public long TamanhoBytes { get; set; }
    public DateTimeOffset CriadoEmUtc { get; set; } = DateTimeOffset.UtcNow;
}

public class GrupoTreinamento
{
    public Guid EmpresaId { get; set; }
    public Guid GrupoId { get; set; }
    public Guid TreinamentoId { get; set; }
    public Treinamento? Treinamento { get; set; }
    public bool Obrigatorio { get; set; } = true;
    public int? ValidadeDias { get; set; }
}

public class TreinamentoRegistro : EntityBase, ITenantEntity
{
    public Guid EmpresaId { get; set; }
    public Guid TreinamentoId { get; set; }
    public Treinamento? Treinamento { get; set; }
    public Guid FuncionarioId { get; set; }
    public Funcionario? Funcionario { get; set; }
    public StatusRegistroTreinamento Status { get; set; } = StatusRegistroTreinamento.Concluido;
    public OrigemTreinamento Origem { get; set; } = OrigemTreinamento.Web;
    public DateTimeOffset DataHora { get; set; } = DateTimeOffset.UtcNow;
    public int DuracaoSegundos { get; set; }
    public Guid? CriadoPorUsuarioId { get; set; }
    public DateTimeOffset CriadoEmUtc { get; set; } = DateTimeOffset.UtcNow;
}

public class Maquina : EntityBase, ITenantEntity, ISoftDeletable
{
    public Guid EmpresaId { get; set; }
    public string Nome { get; set; } = "";
    public string Codigo { get; set; } = "";
    public string? VersaoApp { get; set; }
    public StatusMaquina Status { get; set; } = StatusMaquina.Offline;
    public DateTimeOffset? UltimaSincronizacaoEmUtc { get; set; }
    public int EnviosPendentes { get; set; }
    public int Saude { get; set; } = 100;
    public DateTimeOffset? UltimoHealthCheckEmUtc { get; set; }
    public string? ConfiguracaoJson { get; set; }
    public DateTimeOffset CriadoEmUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset AtualizadoEmUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ExcluidoEmUtc { get; set; }
    public Guid? ExcluidoPorUsuarioId { get; set; }
    public List<MaquinaCanal> Canais { get; set; } = new();
}

public class MaquinaCanal : EntityBase, ITenantEntity
{
    public Guid EmpresaId { get; set; }
    public Guid MaquinaId { get; set; }
    public int NumeroCanal { get; set; }
    public Guid ProdutoId { get; set; }
    public Produto? Produto { get; set; }
    public Guid TamanhoId { get; set; }
    public ProdutoTamanho? Tamanho { get; set; }
    public Guid? CertificadoId { get; set; }
    public decimal Quantidade { get; set; } = 1;
    public bool Ativo { get; set; } = true;
}

public class LogOperacional : EntityBase, ITenantEntity
{
    public Guid EmpresaId { get; set; }
    public Guid? MaquinaId { get; set; }
    public string Categoria { get; set; } = "Sistema";
    public string Acao { get; set; } = "";
    public string Titulo { get; set; } = "";
    public string? Descricao { get; set; }
    public OrigemLog Origem { get; set; } = OrigemLog.Usuario;
    public Guid? UsuarioId { get; set; }
    public string? DetalhesJson { get; set; }
    public DateTimeOffset CriadoEmUtc { get; set; } = DateTimeOffset.UtcNow;
}
