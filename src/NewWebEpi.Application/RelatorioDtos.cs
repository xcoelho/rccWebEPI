using NewWebEpi.Domain;

namespace NewWebEpi.Application;

/// <summary>Filtros serializáveis usados em relatórios, exportações (síncronas e em background) e lotes de fichas.</summary>
public sealed class RelatorioFiltro
{
    public DateOnly? Inicio { get; set; }
    public DateOnly? Fim { get; set; }
    public int? Status { get; set; }
    public string? StatusAprovacao { get; set; }
    public string? TipoEntrega { get; set; }
    public Guid? FuncionarioId { get; set; }
    public Guid? SetorId { get; set; }
    // BUG-139: filtro de função da exportação de funcionários (antes ia em Tipo e era ignorado).
    public Guid? FuncaoId { get; set; }
    public Guid? CentroCustoId { get; set; }
    public Guid? CentroCusto2Id { get; set; }
    public Guid? ProdutoId { get; set; }
    public Guid? ArmazemId { get; set; }
    public Guid? TreinamentoId { get; set; }
    public Guid? GrupoId { get; set; }
    public Guid? ModeloId { get; set; }
    public bool IncluirInativos { get; set; }
    public bool GerarSemMovimentacoes { get; set; }
    public string? Texto { get; set; }
    public bool? ComConfirmacao { get; set; }
    public string? Tipo { get; set; }
    public string? Categoria { get; set; }
    public string? Acao { get; set; }
    public int? Origem { get; set; }
    public Guid? MaquinaId { get; set; }
    public List<Guid>? FuncionarioIds { get; set; }
    public List<Guid>? SetoresPermitidos { get; set; }
    public int Formato { get; set; } = (int)TipoExportacao.Xlsx;
}
