namespace NewWebEpi.Domain;

public class Produto : EntityBase, ITenantEntity, ISoftDeletable
{
    public Guid EmpresaId { get; set; }
    public string Nome { get; set; } = "";
    public int TempoMaximoUsoDias { get; set; } = 30;
    public int RetiradaObrigatoria { get; set; } // 0 herdar, 1 habilitada, 2 desabilitada
    public decimal? UnidadesPorEmbalagem { get; set; }
    public string? UnidadeMedida { get; set; }
    public bool PermiteDevolucao { get; set; } = true;
    public decimal? EstoqueMinimo { get; set; }
    public bool Ativo { get; set; } = true;
    public string? ImagemStorageKey { get; set; }
    public string? ImagemSha256 { get; set; }
    public string? ImagemContentType { get; set; }
    public DateTimeOffset CriadoEmUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset AtualizadoEmUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ExcluidoEmUtc { get; set; }
    public Guid? ExcluidoPorUsuarioId { get; set; }
    public List<ProdutoTamanho> Tamanhos { get; set; } = new();
    public List<ProdutoCertificado> Certificados { get; set; } = new();
}

public class ProdutoTamanho : EntityBase, ITenantEntity, ISoftDeletable
{
    public Guid EmpresaId { get; set; }
    public Guid ProdutoId { get; set; }
    public string Nome { get; set; } = "";
    public string Codigo { get; set; } = "";
    public DateTimeOffset? ExcluidoEmUtc { get; set; }
    public Guid? ExcluidoPorUsuarioId { get; set; }
}

public class ProdutoCertificado : EntityBase, ITenantEntity, ISoftDeletable
{
    public Guid EmpresaId { get; set; }
    public Guid ProdutoId { get; set; }
    public string Nome { get; set; } = "";
    public string Numero { get; set; } = "";
    public DateOnly? DataValidade { get; set; }
    public DateTimeOffset? ExcluidoEmUtc { get; set; }
    public Guid? ExcluidoPorUsuarioId { get; set; }
}

public class Armazem : EntityBase, ITenantEntity, ISoftDeletable
{
    public Guid EmpresaId { get; set; }
    public string Nome { get; set; } = "";
    public TipoArmazem Tipo { get; set; } = TipoArmazem.PontoEntrega;
    public bool Ativo { get; set; } = true;
    public DateTimeOffset CriadoEmUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset AtualizadoEmUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ExcluidoEmUtc { get; set; }
    public Guid? ExcluidoPorUsuarioId { get; set; }
}

public class SaldoEstoque : EntityBase, ITenantEntity
{
    public Guid EmpresaId { get; set; }
    public Guid ArmazemId { get; set; }
    public Armazem? Armazem { get; set; }
    public Guid ProdutoId { get; set; }
    public Produto? Produto { get; set; }
    public Guid TamanhoId { get; set; }
    public ProdutoTamanho? Tamanho { get; set; }
    public Guid? CertificadoId { get; set; }
    public ProdutoCertificado? Certificado { get; set; }
    public decimal Quantidade { get; set; }
    public decimal? EstoqueMinimo { get; set; }
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();
}

public class MovimentacaoEstoque : EntityBase, ITenantEntity
{
    public Guid EmpresaId { get; set; }
    public Guid ArmazemId { get; set; }
    public Guid ProdutoId { get; set; }
    public Guid TamanhoId { get; set; }
    public Guid? CertificadoId { get; set; }
    public TipoMovimentacao Tipo { get; set; }
    public decimal Quantidade { get; set; }
    public decimal QuantidadeAnterior { get; set; }
    public decimal QuantidadePosterior { get; set; }
    public OrigemMovimentacao Origem { get; set; } = OrigemMovimentacao.Manual;
    public Guid? OrigemId { get; set; }
    public string? Motivo { get; set; }
    public Guid? UsuarioId { get; set; }
    public DateTimeOffset CriadoEmUtc { get; set; } = DateTimeOffset.UtcNow;
}
