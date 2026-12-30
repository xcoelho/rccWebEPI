using NewWebEpi.Application;
using NewWebEpi.Domain;
using NewWebEpi.Infrastructure.Identity;

namespace NewWebEpi.Web.Models;

public class LoginVm
{
    public string Usuario { get; set; } = "";
    public string Senha { get; set; } = "";
    public bool Lembrar { get; set; }
    public string? ReturnUrl { get; set; }
    public string? Erro { get; set; }
    public string? Codigo { get; set; }
}

public class AdminLoginVm
{
    public string Email { get; set; } = "";
    public string Senha { get; set; } = "";
    public string? Erro { get; set; }
}

public class DashboardVm
{
    public int RetiradasHoje { get; set; }
    public int RetiradasSemana { get; set; }
    public int RetiradasMes { get; set; }
    public int Funcionarios { get; set; }
    public int Maquinas { get; set; }
    public int Produtos { get; set; }
    public List<string> Dias { get; set; } = new();
    public List<int> RetiradasPorDia { get; set; } = new();
    public List<string> TopProdutos { get; set; } = new();
    public List<decimal> TopQuantidades { get; set; } = new();
    public int Sucesso { get; set; }
    public int Falha { get; set; }
}

public class CatalogoItemVm
{
    public Guid Id { get; set; }
    public string Nome { get; set; } = "";
    public string? Codigo { get; set; }
    public string? Extra { get; set; }
}

public class CatalogoVm
{
    public string Titulo { get; set; } = "";
    public string Rota { get; set; } = "";
    public string Entidade { get; set; } = "";
    public string Singular { get; set; } = "";
    public bool TemCodigo { get; set; }
    public bool PodeEditar { get; set; }
    public List<CatalogoItemVm> Itens { get; set; } = new();
    public int Pagina { get; set; } = 1;
    public int TotalPaginas { get; set; } = 1;
    public int Total { get; set; }
    public string? Busca { get; set; }
}

public class ImportarVm
{
    public string Titulo { get; set; } = "Importar";
    public string VoltarUrl { get; set; } = "/";
    public string AcaoUrl { get; set; } = "";
    public string ModeloUrl { get; set; } = "";
    public ImportResultado? Resultado { get; set; }
    public string? NomeArquivo { get; set; }
    public string Modo { get; set; } = "criar";
    public string? Erro { get; set; }
}

public class SaldoVm
{
    public SaldoEstoque Saldo { get; set; } = null!;
    public string Situacao { get; set; } = "Normal";
    public decimal Minimo { get; set; }
}

public class ArmazemDetalheVm
{
    public Armazem Armazem { get; set; } = null!;
    public List<SaldoVm> Saldos { get; set; } = new();
    public int Pagina { get; set; } = 1;
    public int TotalPaginas { get; set; } = 1;
    public int Total { get; set; }
    public string? Busca { get; set; }
    public bool PodeEditar { get; set; }
}

public class MovimentacoesVm
{
    public List<MovimentacaoEstoque> Itens { get; set; } = new();
    public Dictionary<Guid, string> Armazens { get; set; } = new();
    public Dictionary<Guid, string> Produtos { get; set; } = new();
    public Dictionary<Guid, string> Tamanhos { get; set; } = new();
    public int Pagina { get; set; } = 1;
    public int TotalPaginas { get; set; } = 1;
    public int Total { get; set; }
    public Guid? ArmazemId { get; set; }
    public Guid? ProdutoId { get; set; }
    public DateOnly? Inicio { get; set; }
    public DateOnly? Fim { get; set; }
    public List<Armazem> OpcoesArmazens { get; set; } = new();
    public List<Produto> OpcoesProdutos { get; set; } = new();
    public bool PodeEditar { get; set; }
}

public class FuncionarioListaVm
{
    public List<Funcionario> Itens { get; set; } = new();
    public int Pagina { get; set; } = 1;
    public int TotalPaginas { get; set; } = 1;
    public int Total { get; set; }
    public string? Busca { get; set; }
    public SituacaoFuncionario? Situacao { get; set; }
    public Guid? SetorId { get; set; }
    public Guid? FuncaoId { get; set; }
    public Guid? CentroCustoId { get; set; }
    public Guid? GrupoId { get; set; }
    public List<Setor> Setores { get; set; } = new();
    public List<Funcao> Funcoes { get; set; } = new();
    public List<CentroCusto> CentrosCusto { get; set; } = new();
    public List<Grupo> Grupos { get; set; } = new();
    public List<NivelAcesso> Niveis { get; set; } = new();
    public bool PodeEditar { get; set; }
    public int FilterCount { get; set; }
}

public class FuncionarioEditarVm
{
    public Funcionario Funcionario { get; set; } = null!;
    public List<Setor> Setores { get; set; } = new();
    public List<Funcao> Funcoes { get; set; } = new();
    public List<CentroCusto> CentrosCusto { get; set; } = new();
    public List<Grupo> Grupos { get; set; } = new();
    public List<NivelAcesso> Niveis { get; set; } = new();
    public List<Produto> Produtos { get; set; } = new();
    public ApplicationUser? Usuario { get; set; }
    public HashSet<Guid> ProdutosDoGrupo { get; set; } = new();
    public Dictionary<Guid, string> NiveisNomes { get; set; } = new();
    public List<ProdutoTamanho> TodosTamanhos { get; set; } = new();
}

public class ItemRetiradaVm
{
    public Produto Produto { get; set; } = null!;
    public decimal QuantidadeSugerida { get; set; }
    public int PeriodoDias { get; set; }
    public Guid? TamanhoFixoId { get; set; }
    public int RegraBloqueio { get; set; }
    public StatusUsoEpi? StatusUso { get; set; }
    public int? DiasRestantes { get; set; }
    public bool RetiradaObrigatoria { get; set; }
    public bool Bloqueado { get; set; }
    public DateTimeOffset? UltimaRetirada { get; set; }
}

public class RetiradaNovaVm
{
    public List<SupervisorOpcao> Supervisores { get; set; } = new();
    public List<Funcionario> Funcionarios { get; set; } = new();
    public List<Armazem> Armazens { get; set; } = new();
    public Guid? FuncionarioId { get; set; }
    public Guid? ArmazemId { get; set; }
    public Funcionario? Funcionario { get; set; }
    public List<ItemRetiradaVm> Itens { get; set; } = new();
    public string? Erro { get; set; }
}

public class ItemElegivelVm
{
    // BUG-049/060: elegível por (produto, tamanho, CA), incluindo itens recebidos por troca.
    public Guid ProdutoId { get; set; }
    public Guid TamanhoId { get; set; }
    public Guid? CertificadoId { get; set; }
    public string ProdutoNome { get; set; } = "";
    public string TamanhoNome { get; set; } = "";
    public string? TamanhoCodigo { get; set; }
    public string? CaNumero { get; set; }
    public DateTimeOffset UltimaEntrega { get; set; }
    public decimal Disponivel { get; set; }
    public bool PermiteDevolucao { get; set; } = true;
}

public class DevolucaoNovaVm
{
    public List<Funcionario> Funcionarios { get; set; } = new();
    public List<Armazem> Armazens { get; set; } = new();
    public Guid? FuncionarioId { get; set; }
    public Guid? ArmazemId { get; set; }
    public Funcionario? Funcionario { get; set; }
    public List<ItemElegivelVm> Itens { get; set; } = new();
    public string? Erro { get; set; }
}

public class TrocaNovaVm
{
    // BUG-118: supervisores elegíveis para a autorização R03 na troca (tamanho divergente).
    public List<SupervisorOpcao> Supervisores { get; set; } = new();
    public List<Funcionario> Funcionarios { get; set; } = new();
    public List<Armazem> Armazens { get; set; } = new();
    public Guid? FuncionarioId { get; set; }
    public Guid? ArmazemId { get; set; }
    public Funcionario? Funcionario { get; set; }
    public List<ItemElegivelVm> ItensElegiveis { get; set; } = new();
    public List<Produto> Produtos { get; set; } = new();
    public string? Erro { get; set; }
}

public class FiltroOpcoes
{
    public List<Funcionario> Funcionarios { get; set; } = new();
    public List<Setor> Setores { get; set; } = new();
    public List<CentroCusto> CentrosCusto { get; set; } = new();
    public List<Produto> Produtos { get; set; } = new();
    public List<Armazem> Armazens { get; set; } = new();
    public List<Treinamento> Treinamentos { get; set; } = new();
    public List<Grupo> Grupos { get; set; } = new();
}

public class RetiradasListaVm
{
    public List<Retirada> Itens { get; set; } = new();
    public Dictionary<Guid, ConfirmacaoEntrega> Confirmacoes { get; set; } = new();
    public RelatorioFiltro Filtro { get; set; } = new();
    public FiltroOpcoes Opcoes { get; set; } = new();
    public int Pagina { get; set; } = 1;
    public int TotalPaginas { get; set; } = 1;
    public int Total { get; set; }
    public bool PodeEditar { get; set; }
    public bool EhRelatorio { get; set; }
    public int FilterCount { get; set; }
}

public class DevolucoesListaVm
{
    public List<Devolucao> Itens { get; set; } = new();
    public RelatorioFiltro Filtro { get; set; } = new();
    public FiltroOpcoes Opcoes { get; set; } = new();
    public int Pagina { get; set; } = 1;
    public int TotalPaginas { get; set; } = 1;
    public int Total { get; set; }
    public bool PodeEditar { get; set; }
    public bool EhRelatorio { get; set; }
}

public class TrocasListaVm
{
    public List<Troca> Itens { get; set; } = new();
    public RelatorioFiltro Filtro { get; set; } = new();
    public FiltroOpcoes Opcoes { get; set; } = new();
    public int Pagina { get; set; } = 1;
    public int TotalPaginas { get; set; } = 1;
    public int Total { get; set; }
    public bool EhRelatorio { get; set; }
    public Dictionary<Guid, string> Tamanhos { get; set; } = new();
}

public class TreinamentosRegVm
{
    public List<TreinamentoRegistro> Itens { get; set; } = new();
    public RelatorioFiltro Filtro { get; set; } = new();
    public FiltroOpcoes Opcoes { get; set; } = new();
    public int Pagina { get; set; } = 1;
    public int TotalPaginas { get; set; } = 1;
    public int Total { get; set; }
}

public class TempoUsoVm
{
    public List<TempoUsoEpiSnapshot> Itens { get; set; } = new();
    public RelatorioFiltro Filtro { get; set; } = new();
    public List<Funcionario> Funcionarios { get; set; } = new();
    public int Pagina { get; set; } = 1;
    public int TotalPaginas { get; set; } = 1;
    public int Total { get; set; }
    public int Vencidos { get; set; }
    public int AVencer { get; set; }
    public DateTimeOffset? AtualizadoEm { get; set; }
}

public class FichaEditorVm
{
    public ModeloFicha Modelo { get; set; } = null!;
    public string SecoesJson { get; set; } = "[]";
}

public class FichasEmitidasVm
{
    public List<FichaEmitida> Itens { get; set; } = new();
    public Dictionary<Guid, string> Modelos { get; set; } = new();
    public int Pagina { get; set; } = 1;
    public int TotalPaginas { get; set; } = 1;
    public int Total { get; set; }
}

public class NiveisVm
{
    public List<NivelAcesso> Niveis { get; set; } = new();
    public List<Setor> Setores { get; set; } = new();
    public Dictionary<Guid, int> Membros { get; set; } = new();
    public string NiveisJson { get; set; } = "[]";
    public bool PodeEditar { get; set; }
}

public class UsuariosVm
{
    public List<ApplicationUser> Usuarios { get; set; } = new();
    public Dictionary<Guid, string> Niveis { get; set; } = new();
    public List<NivelAcesso> NiveisLista { get; set; } = new();
    public List<Funcionario> Funcionarios { get; set; } = new();
    public string? LinkDev { get; set; }
    public bool PodeEditar { get; set; }
}

public class NotificacoesVm
{
    public List<AlertaNotificacao> Alertas { get; set; } = new();
    public List<Produto> Produtos { get; set; } = new();
    public List<NotificacaoEnvio> Envios { get; set; } = new();
    public string? FiltroNome { get; set; }
    public TipoAlerta? FiltroTipo { get; set; }
    public bool? FiltroAtivo { get; set; }
    public bool PodeEditar { get; set; }
}

public class LogsAuditoriaVm
{
    public List<AuditLog> Itens { get; set; } = new();
    public int Pagina { get; set; } = 1;
    public int TotalPaginas { get; set; } = 1;
    public int Total { get; set; }
    public string? Texto { get; set; }
    public string? Acao { get; set; }
    public DateOnly? Inicio { get; set; }
    public DateOnly? Fim { get; set; }
}

public class LogsOperacionaisVm
{
    public List<LogOperacional> Itens { get; set; } = new();
    public Dictionary<Guid, string> Maquinas { get; set; } = new();
    public int Pagina { get; set; } = 1;
    public int TotalPaginas { get; set; } = 1;
    public int Total { get; set; }
    public DateOnly? Inicio { get; set; }
    public DateOnly? Fim { get; set; }
    public OrigemLog? Origem { get; set; }
    public Guid? MaquinaId { get; set; }
    public string? Categoria { get; set; }
    public string? Acao { get; set; }
    public List<Maquina> MaquinasOpcoes { get; set; } = new();
    public List<string> Categorias { get; set; } = new();
    public List<string> Acoes { get; set; } = new();
}

public class IntegracaoVm
{
    public List<ApiChave> Chaves { get; set; } = new();
    public List<Webhook> Webhooks { get; set; } = new();
    public string UrlBase { get; set; } = "";
    public string? NovaChave { get; set; }
    public string? NovoWebhookSegredo { get; set; }
    public bool PodeEditar { get; set; }
}

public class ExportacoesVm
{
    public List<Exportacao> Itens { get; set; } = new();
    public List<ModeloFicha> Modelos { get; set; } = new();
    public bool TemAtivos { get; set; }
}

public static class RetiradaVmMap
{
    public static RetiradaNovaVm ParaVm(this RetiradaPreparoResultado r) => new()
    {
        Supervisores = r.Supervisores,
        Funcionarios = r.Funcionarios,
        Armazens = r.Armazens,
        FuncionarioId = r.FuncionarioId,
        ArmazemId = r.ArmazemId,
        Funcionario = r.Funcionario,
        Erro = r.Erro,
        Itens = r.Itens.Select(i => new ItemRetiradaVm
        {
            Produto = i.Produto,
            QuantidadeSugerida = i.QuantidadeSugerida,
            PeriodoDias = i.PeriodoDias,
            TamanhoFixoId = i.TamanhoFixoId,
            RegraBloqueio = i.RegraBloqueio,
            StatusUso = i.StatusUso,
            DiasRestantes = i.DiasRestantes,
            RetiradaObrigatoria = i.RetiradaObrigatoria,
            Bloqueado = i.Bloqueado,
            UltimaRetirada = i.UltimaRetirada
        }).ToList()
    };
}

public class PontoEntregaFilaVm
{
    public List<EntregaPendente> Entregas { get; set; } = new();
    public HashSet<Guid> BiometriaAtiva { get; set; } = new();
    public bool HttpsOk { get; set; }
    public bool ExigirConfirmacao { get; set; }
}

public class ConfirmarEntregaVm
{
    public EntregaPendente Entrega { get; set; } = null!;
    public PontoEntrega Ponto { get; set; } = null!;
    public ConfiguracaoBiometria Config { get; set; } = null!;
    public bool PodeFacial { get; set; }
    public bool ExigirVivacidade { get; set; }
    public bool PodeFallbackSenha { get; set; }
    public bool PodeFallbackSupervisor { get; set; }
    public Guid? DesafioId { get; set; }
    public Guid? VerificacaoId { get; set; }
    public DateTimeOffset DesafioExpiraEmUtc { get; set; }
    public string FuncionarioPrimeiroNome { get; set; } = "";
}

public class ComprovanteEntregaVm
{
    public EntregaPendente Entrega { get; set; } = null!;
    public ConfirmacaoEntrega Confirmacao { get; set; } = null!;
    public PontoEntrega? Ponto { get; set; }
    public Retirada? Retirada { get; set; }
    public string OperadorNome { get; set; } = "";
    public VerificacaoFacial? Verificacao { get; set; }
}

public class ParearVm
{
    public string? Erro { get; set; }
    public bool Pareado { get; set; }
}

public class BiometriaFuncionarioVm
{
    public Funcionario Funcionario { get; set; } = null!;
    public FuncionarioBiometria? BiometriaAtiva { get; set; }
    public FuncionarioBiometria? Ultima { get; set; }
}

public class BiometriaVm
{
    public List<BiometriaFuncionarioVm> Funcionarios { get; set; } = new();
    public Guid? FuncionarioSelecionadoId { get; set; }
    public BiometriaFuncionarioVm? Selecionado { get; set; }
    public ConfiguracaoBiometria Config { get; set; } = new();
    public List<PontoEntrega> Pontos { get; set; } = new();
    public List<Armazem> Armazens { get; set; } = new();
    public Dictionary<Guid, string> ArmazensNomes { get; set; } = new();
    public string? CodigoPareamento { get; set; }
    public string? CodigoPareamentoPontoNome { get; set; }
    public DateTimeOffset? CodigoPareamentoExpiraEmUtc { get; set; }
}
