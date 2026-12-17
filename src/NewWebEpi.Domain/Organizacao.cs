namespace NewWebEpi.Domain;

public class Setor : EntityBase, ITenantEntity, ISoftDeletable
{
    public Guid EmpresaId { get; set; }
    public string Nome { get; set; } = "";
    public bool Ativo { get; set; } = true;
    public DateTimeOffset CriadoEmUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset AtualizadoEmUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ExcluidoEmUtc { get; set; }
    public Guid? ExcluidoPorUsuarioId { get; set; }
}

public class Funcao : EntityBase, ITenantEntity, ISoftDeletable
{
    public Guid EmpresaId { get; set; }
    public string Nome { get; set; } = "";
    public DateTimeOffset CriadoEmUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset AtualizadoEmUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ExcluidoEmUtc { get; set; }
    public Guid? ExcluidoPorUsuarioId { get; set; }
}

public class CentroCusto : EntityBase, ITenantEntity, ISoftDeletable
{
    public Guid EmpresaId { get; set; }
    public string Nome { get; set; } = "";
    public string? Codigo { get; set; }
    public DateTimeOffset CriadoEmUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset AtualizadoEmUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ExcluidoEmUtc { get; set; }
    public Guid? ExcluidoPorUsuarioId { get; set; }
}

public class Funcionario : EntityBase, ITenantEntity, ISoftDeletable
{
    public Guid EmpresaId { get; set; }
    public string Nome { get; set; } = "";
    public string Matricula { get; set; } = "";
    public string? Email { get; set; }
    public DateOnly? DataAdmissao { get; set; }
    public SituacaoFuncionario Situacao { get; set; } = SituacaoFuncionario.Ativo;
    public Guid? SetorId { get; set; }
    public Setor? Setor { get; set; }
    public Guid? FuncaoId { get; set; }
    public Funcao? Funcao { get; set; }
    public Guid? CentroCustoId { get; set; }
    public CentroCusto? CentroCusto { get; set; }
    public Guid? CentroCusto2Id { get; set; }
    public CentroCusto? CentroCusto2 { get; set; }
    public Guid? GrupoId { get; set; }
    public Grupo? Grupo { get; set; }
    public TipoAcessoFuncionario TipoAcesso { get; set; } = TipoAcessoFuncionario.Funcionario;
    public string? SenhaDispositivoHash { get; set; }
    public bool AcessoWeb { get; set; }
    public DateTimeOffset CriadoEmUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset AtualizadoEmUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ExcluidoEmUtc { get; set; }
    public Guid? ExcluidoPorUsuarioId { get; set; }
    public List<FuncionarioTamanhoFixado> TamanhosFixados { get; set; } = new();
    public List<FuncionarioProdutoBloqueado> ProdutosBloqueados { get; set; } = new();
}

public class FuncionarioTamanhoFixado
{
    public Guid EmpresaId { get; set; }
    public Guid FuncionarioId { get; set; }
    public Guid ProdutoId { get; set; }
    public Guid? TamanhoId { get; set; }
    public Guid? TamanhoSugeridoId { get; set; }
    public int RegraBloqueio { get; set; } // 0 herdar, 1 habilitada, 2 desabilitada
    public DateTimeOffset AtualizadoEmUtc { get; set; } = DateTimeOffset.UtcNow;
}

public class FuncionarioProdutoBloqueado
{
    public Guid EmpresaId { get; set; }
    public Guid FuncionarioId { get; set; }
    public Guid ProdutoId { get; set; }
    public bool Bloqueado { get; set; } = true;
}
