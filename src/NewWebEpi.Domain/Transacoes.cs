namespace NewWebEpi.Domain;

public class Retirada : EntityBase, ITenantEntity
{
    public Guid EmpresaId { get; set; }
    public Guid FuncionarioId { get; set; }
    public Funcionario? Funcionario { get; set; }
    public Guid ArmazemId { get; set; }
    public Armazem? Armazem { get; set; }
    public StatusRetirada Status { get; set; } = StatusRetirada.Entregue;
    public string TipoEntrega { get; set; } = "Normal";
    public string StatusAprovacao { get; set; } = "Aprovada";
    public OrigemTransacao Origem { get; set; } = OrigemTransacao.Web;
    public Guid? MaquinaId { get; set; }
    public string? DispositivoApelido { get; set; }
    public string? DispositivoNome { get; set; }
    public string? UnidadeMaquina { get; set; }
    public string? AcessoInicial { get; set; }
    public string? AcessoConfirmacao { get; set; }
    public int? CanalMaquina { get; set; }
    public string? ModoEntrega { get; set; }
    public StatusEntrega StatusEntrega { get; set; } = StatusEntrega.Sucesso;
    public DateTimeOffset DataEntrega { get; set; } = DateTimeOffset.UtcNow;
    public string? Observacao { get; set; }
    public Guid? UsuarioRegistroId { get; set; }
    public Guid? ChaveIdempotencia { get; set; }
    public DateTimeOffset CriadoEmUtc { get; set; } = DateTimeOffset.UtcNow;
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();
    public List<RetiradaItem> Itens { get; set; } = new();
}

public class RetiradaItem : EntityBase, ITenantEntity
{
    public Guid EmpresaId { get; set; }
    public Guid RetiradaId { get; set; }
    public Guid ProdutoId { get; set; }
    public Produto? Produto { get; set; }
    public Guid TamanhoId { get; set; }
    public ProdutoTamanho? Tamanho { get; set; }
    public Guid? CertificadoId { get; set; }
    public ProdutoCertificado? Certificado { get; set; }
    public decimal Quantidade { get; set; } = 1;
    public decimal TotalUnidades { get; set; } = 1;
    public int TempoMaxUsoDias { get; set; }
    public string? CodigoTamanho { get; set; }
    public string? CaNumero { get; set; }
    public bool TamanhoAutorizado { get; set; }
    public string? AutorizadoPor { get; set; }
    public string? MotivoAutorizacao { get; set; }
}

public class Devolucao : EntityBase, ITenantEntity
{
    public Guid EmpresaId { get; set; }
    public Guid FuncionarioId { get; set; }
    public Funcionario? Funcionario { get; set; }
    public Guid ArmazemId { get; set; }
    public Armazem? Armazem { get; set; }
    public StatusRetirada Status { get; set; } = StatusRetirada.Entregue;
    public OrigemTransacao Origem { get; set; } = OrigemTransacao.Web;
    public DateTimeOffset DataHora { get; set; } = DateTimeOffset.UtcNow;
    public string? Observacao { get; set; }
    public Guid? UsuarioId { get; set; }
    public Guid? ChaveIdempotencia { get; set; }
    public DateTimeOffset CriadoEmUtc { get; set; } = DateTimeOffset.UtcNow;
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();
    public List<DevolucaoItem> Itens { get; set; } = new();
}

public class DevolucaoItem : EntityBase, ITenantEntity
{
    public Guid EmpresaId { get; set; }
    public Guid DevolucaoId { get; set; }
    public Guid? RetiradaItemId { get; set; }
    public Guid ProdutoId { get; set; }
    public Produto? Produto { get; set; }
    public Guid TamanhoId { get; set; }
    public ProdutoTamanho? Tamanho { get; set; }
    public Guid? CertificadoId { get; set; }
    public decimal Quantidade { get; set; } = 1;
    public decimal TotalUnidades { get; set; } = 1;
}

public class Troca : EntityBase, ITenantEntity
{
    public Guid EmpresaId { get; set; }
    public Guid FuncionarioId { get; set; }
    public Funcionario? Funcionario { get; set; }
    public Guid ArmazemId { get; set; }
    public Armazem? Armazem { get; set; }
    public StatusRetirada Status { get; set; } = StatusRetirada.Entregue;
    public DateTimeOffset DataHora { get; set; } = DateTimeOffset.UtcNow;
    public string? Observacao { get; set; }
    public Guid? UsuarioId { get; set; }
    public Guid? ChaveIdempotencia { get; set; }
    public DateTimeOffset CriadoEmUtc { get; set; } = DateTimeOffset.UtcNow;
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();
    public List<TrocaItem> Itens { get; set; } = new();
}

public class TrocaItem : EntityBase, ITenantEntity
{
    public Guid EmpresaId { get; set; }
    public Guid TrocaId { get; set; }
    public Guid ProdutoDevolvidoId { get; set; }
    public Produto? ProdutoDevolvido { get; set; }
    public Guid TamanhoDevolvidoId { get; set; }
    public Guid? CertificadoDevolvidoId { get; set; }
    public Guid ProdutoNovoId { get; set; }
    public Produto? ProdutoNovo { get; set; }
    public Guid TamanhoNovoId { get; set; }
    public Guid? CertificadoNovoId { get; set; }
    public decimal Quantidade { get; set; } = 1;
    public decimal TotalUnidades { get; set; } = 1;
    // BUG-118: autorização R03 do novo tamanho (espelha RetiradaItem).
    public bool TamanhoAutorizado { get; set; }
    public string? AutorizadoPor { get; set; }
    public string? MotivoAutorizacao { get; set; }
}

public class TempoUsoEpiSnapshot : EntityBase, ITenantEntity
{
    public Guid EmpresaId { get; set; }
    public Guid FuncionarioId { get; set; }
    public Funcionario? Funcionario { get; set; }
    public Guid ProdutoId { get; set; }
    public Produto? Produto { get; set; }
    public StatusUsoEpi Status { get; set; }
    public DateOnly DataVencimento { get; set; }
    public int DiasRestantes { get; set; }
    public DateTimeOffset? UltimaRetiradaProdutoEmUtc { get; set; }
    public DateTimeOffset? UltimaRetiradaEmUtc { get; set; }
    public DateTimeOffset CalculadoEmUtc { get; set; } = DateTimeOffset.UtcNow;
}
