using NewWebEpi.Domain;

namespace NewWebEpi.Application;

public sealed record EmailMessage(string Para, string Assunto, string CorpoHtml, string? NomePara = null);

public sealed class ExportTable
{
    /// <summary>BUG-064: true quando o resultado filtrado excedeu o teto e foi truncado.</summary>
    public bool Truncado { get; set; }
    public string[] Cabecalhos { get; init; } = Array.Empty<string>();
    public List<object?[]> Linhas { get; init; } = new();
    public ExportTable() { }
    public ExportTable(string[] cabecalhos, List<object?[]> linhas) { Cabecalhos = cabecalhos; Linhas = linhas; }
}

public sealed record ImportErro(int Linha, string Mensagem);
public sealed class ImportResultado
{
    public int TotalLinhas { get; set; }
    public int Criados { get; set; }
    public int Atualizados { get; set; }
    public List<ImportErro> Erros { get; } = new();
    public bool Simulado { get; set; }
    public bool Ok => Erros.Count == 0;
}

public sealed class OperacaoResultado
{
    public bool Ok { get; init; }
    public string? Mensagem { get; init; }
    public Guid? Id { get; init; }
    public List<string> Erros { get; init; } = new();
    public static OperacaoResultado Sucesso(Guid? id = null, string? mensagem = null) => new() { Ok = true, Id = id, Mensagem = mensagem };
    public static OperacaoResultado Falha(params string[] erros) => new() { Ok = false, Erros = erros.ToList(), Mensagem = string.Join(" ", erros) };
    public static OperacaoResultado Falha(IEnumerable<string> erros) { var l = erros.ToList(); return new() { Ok = false, Erros = l, Mensagem = string.Join(" ", l) }; }
}

public sealed class RetiradaInput
{
    public Guid FuncionarioId { get; set; }
    public Guid ArmazemId { get; set; }
    public string? Observacao { get; set; }
    public string TipoEntrega { get; set; } = "Normal";
    public Guid? ChaveIdempotencia { get; set; }
    public List<RetiradaItemInput> Itens { get; set; } = new();
}

public sealed class RetiradaItemInput
{
    public Guid ProdutoId { get; set; }
    public Guid TamanhoId { get; set; }
    public Guid? CertificadoId { get; set; }
    public decimal Quantidade { get; set; } = 1;
    public bool TamanhoAutorizado { get; set; }
    public string? AutorizadoPor { get; set; }
    public string? MotivoAutorizacao { get; set; }
    // BUG-051 (D3): autorização R03 autenticada (conta de supervisor + senha).
    public Guid? SupervisorUsuarioId { get; set; }
    public string? SupervisorSenha { get; set; }
    // BUG-101: true apenas para itens montados da sessão pendente (supervisor já
    // autenticado na preparação) — a validação recheca identidade sem pedir a senha de novo.
    // Nunca aceitar esta marca a partir do formulário.
    public bool R03JaAutorizada { get; set; }
    // BUG-118: isenta a R05 apenas na troca em que o produto novo é o mesmo que o devolvido
    // (troca por defeito/tamanho). Definido pelo serviço (RegistrarTrocaAsync), nunca pelo formulário.
    public bool IsencaoR05Troca { get; set; }
}

public sealed class DevolucaoInput
{
    public Guid FuncionarioId { get; set; }
    public Guid ArmazemId { get; set; }
    public string? Observacao { get; set; }
    public Guid? RetiradaItemId { get; set; }
    public Guid? ChaveIdempotencia { get; set; }
    public List<DevolucaoItemInput> Itens { get; set; } = new();
}

public sealed class DevolucaoItemInput
{
    public Guid? RetiradaItemId { get; set; }
    public Guid ProdutoId { get; set; }
    public Guid TamanhoId { get; set; }
    public Guid? CertificadoId { get; set; }
    public decimal Quantidade { get; set; } = 1;
}

public sealed class TrocaInput
{
    public Guid FuncionarioId { get; set; }
    public Guid ArmazemId { get; set; }
    public string? Observacao { get; set; }
    public Guid? ChaveIdempotencia { get; set; }
    public List<TrocaItemInput> Itens { get; set; } = new();
}

public sealed class TrocaItemInput
{
    public Guid ProdutoDevolvidoId { get; set; }
    public Guid TamanhoDevolvidoId { get; set; }
    public Guid? CertificadoDevolvidoId { get; set; }
    public Guid ProdutoNovoId { get; set; }
    public Guid TamanhoNovoId { get; set; }
    public Guid? CertificadoNovoId { get; set; }
    public decimal Quantidade { get; set; } = 1;
    // BUG-118: autorização R03 na troca (espelha RetiradaItemInput; supervisor autenticado).
    public bool TamanhoAutorizado { get; set; }
    public string? AutorizadoPor { get; set; }
    public string? MotivoAutorizacao { get; set; }
    public Guid? SupervisorUsuarioId { get; set; }
    public string? SupervisorSenha { get; set; }
    // BUG-118: o novo tamanho passa a ser o fixado do funcionário (R03/R04) após a troca.
    public bool FixarTamanho { get; set; }
}

// ---- Ficha / PDF ----
public sealed class FichaPdfModel
{
    public string NomeEmpresa { get; set; } = "";
    public string? CnpjEmpresa { get; set; }
    public byte[]? LogoBytes { get; set; }
    public string? LogoContentType { get; set; }
    public string FuncionarioNome { get; set; } = "";
    public string FuncionarioMatricula { get; set; } = "";
    public string? FuncionarioFuncao { get; set; }
    public string? FuncionarioSetor { get; set; }
    public string? FuncionarioCentroCusto { get; set; }
    public string? FuncionarioCentroCusto2 { get; set; }
    public string? FuncionarioGrupo { get; set; }
    public string? FuncionarioDataAdmissao { get; set; }
    public string CodigoVerificacao { get; set; } = "";
    public byte[]? QrCodePng { get; set; }
    public string? UrlVerificacao { get; set; }
    public DateTimeOffset EmitidoEmUtc { get; set; }
    public string EmitidoEmLocal { get; set; } = "";
    public FichaModeloSnapshot Modelo { get; set; } = new();
    public List<FichaMovimentacaoLinha> Movimentacoes { get; set; } = new();
}

public sealed class FichaModeloSnapshot
{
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
    public List<FichaSecaoSnapshot> Secoes { get; set; } = new();
}

public sealed class FichaSecaoSnapshot
{
    public int Ordem { get; set; }
    public TipoSecaoFicha Tipo { get; set; }
    public Dictionary<string, System.Text.Json.JsonElement> Opcoes { get; set; } = new();
}

public sealed class FichaMovimentacaoLinha
{
    public DateTimeOffset Quando { get; set; }
    public string Tipo { get; set; } = "Retirada";
    public string Produto { get; set; } = "";
    public string Codigo { get; set; } = "";
    public string Tamanho { get; set; } = "";
    public string Certificado { get; set; } = "";
    public string DataEntrega { get; set; } = "";
    public string TempoMaxUso { get; set; } = "";
    public string LocalSolicitacao { get; set; } = "";
    public string Autorizacao { get; set; } = "";
    public string Quantidade { get; set; } = "";
    public string Total { get; set; } = "";
    public string TipoEntrega { get; set; } = "";
    public string Status { get; set; } = "";
    public string ConfirmadoPor { get; set; } = "";
    public string Observacao { get; set; } = "";
}
