using System.Globalization;
using NewWebEpi.Domain;

namespace NewWebEpi.Web.Models;

/// <summary>Formatação e rótulos compartilhados pelas views Razor.</summary>
public static class Fmt
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");
    private static readonly TimeZoneInfo Brasilia = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    public static string DataHora(DateTimeOffset utc, TimeZoneInfo tz) => TimeZoneInfo.ConvertTime(utc, tz).ToString("dd/MM/yyyy HH:mm", PtBr);
    public static string DataHora(DateTimeOffset utc) => DataHora(utc, Brasilia);
    public static string DataHora(DateTimeOffset? utc) => utc.HasValue ? DataHora(utc.Value, Brasilia) : "—";
    public static string Data(DateTimeOffset utc) => TimeZoneInfo.ConvertTime(utc, Brasilia).ToString("dd/MM/yyyy", PtBr);
    public static string DataHora(DateTimeOffset? utc, TimeZoneInfo tz) => utc.HasValue ? DataHora(utc.Value, tz) : "—";
    public static string Data(DateTimeOffset utc, TimeZoneInfo tz) => TimeZoneInfo.ConvertTime(utc, tz).ToString("dd/MM/yyyy", PtBr);
    public static string Data(DateTimeOffset? utc, TimeZoneInfo tz) => utc.HasValue ? Data(utc.Value, tz) : "—";
    public static string Data(DateOnly? d) => d.HasValue ? d.Value.ToString("dd/MM/yyyy", PtBr) : "—";
    public static string Qtd(decimal v) => v.ToString("0.####", PtBr);
    public static string Num(decimal v) => v.ToString("0.####", CultureInfo.InvariantCulture);
    public static string Num(decimal? v) => v.HasValue ? Num(v.Value) : "";
    public static string Duracao(int segundos) => segundos <= 0 ? "—" : $"{segundos / 60:00}:{segundos % 60:00}";

    public static string Rotulo(object? valor) => valor switch
    {
        TipoMovimentacao.Entrada => "Entrada",
        TipoMovimentacao.Ajuste => "Ajuste",
        TipoMovimentacao.Saida => "Saída",
        TipoMovimentacao.TransferenciaSaida => "Transferência (saída)",
        TipoMovimentacao.TransferenciaEntrada => "Transferência (entrada)",
        TipoMovimentacao.Devolucao => "Devolução",
        TipoMovimentacao.TrocaSaida => "Troca (saída)",
        TipoMovimentacao.TrocaEntrada => "Troca (entrada)",
        TipoMovimentacao.Estorno => "Estorno",
        OrigemMovimentacao.Manual => "Manual",
        OrigemMovimentacao.Retirada => "Retirada",
        OrigemMovimentacao.Devolucao => "Devolução",
        OrigemMovimentacao.Troca => "Troca",
        OrigemMovimentacao.Importacao => "Importação",
        TipoArmazem.PontoEntrega => "Ponto de Entrega",
        TipoArmazem.Estoque => "Estoque",
        SituacaoFuncionario.Ativo => "Ativo",
        SituacaoFuncionario.Inativo => "Inativo",
        SituacaoFuncionario.Desligado => "Desligado",
        TipoAcessoFuncionario.Funcionario => "Funcionário",
        TipoAcessoFuncionario.AdministradorLocal => "Administrador local",
        StatusRetirada.Entregue => "Entregue",
        StatusRetirada.Cancelada => "Cancelada",
        StatusMaquina.Online => "Online",
        StatusMaquina.Offline => "Offline",
        TipoAlerta.EstoqueBaixo => "Estoque baixo",
        TipoAlerta.DispositivoOffline => "Dispositivo offline",
        TipoAlerta.ErroRetirada => "Erro de retirada",
        TipoAlerta.TempoMaximoUso => "Tempo máximo de uso",
        StatusUsoEpi.Ok => "Em dia",
        StatusUsoEpi.AVencer => "A vencer",
        StatusUsoEpi.Vencido => "Vencido",
        StatusRegistroTreinamento.Pendente => "Pendente",
        StatusRegistroTreinamento.Concluido => "Concluído",
        StatusRegistroTreinamento.Vencido => "Vencido",
        OrigemTreinamento.Web => "Web",
        OrigemTreinamento.Importacao => "Importação",
        OrigemTreinamento.Maquina => "Máquina",
        StatusExportacao.Pendente => "Na fila",
        StatusExportacao.Processando => "Processando",
        StatusExportacao.Concluida => "Concluída",
        StatusExportacao.Falha => "Falha",
        OrigemLog.Sistema => "Sistema",
        OrigemLog.Usuario => "Usuário",
        OrigemLog.Maquina => "Máquina",
        StatusEnvio.Pendente => "Pendente",
        StatusEnvio.Enviado => "Enviado",
        StatusEnvio.Falha => "Falha",
        TipoSecaoFicha.Cabecalho => "Cabeçalho",
        TipoSecaoFicha.DadosFuncionario => "Dados do funcionário",
        TipoSecaoFicha.QuebraPagina => "Quebra de página",
        TipoSecaoFicha.TextoLivre => "Texto livre",
        TipoSecaoFicha.TabelaTransacoes => "Tabela de transações",
        TipoSecaoFicha.Assinatura => "Assinatura",
        OrigemTransacao.Web => "Web",
        OrigemTransacao.Maquina => "Máquina",
        OrigemTransacao.Api => "API",
        OrigemTransacao.PontoEntrega => "Ponto de Entrega",
        StatusBiometria.Ativa => "Biometria ativa",
        StatusBiometria.Revogada => "Biometria revogada",
        StatusEntregaPendente.AguardandoConfirmacao => "Aguardando confirmação",
        StatusEntregaPendente.Confirmada => "Confirmada",
        StatusEntregaPendente.Cancelada => "Cancelada",
        StatusEntregaPendente.Expirada => "Expirada",
        ResultadoVerificacaoFacial.Pendente => "Pendente",
        ResultadoVerificacaoFacial.Aprovada => "Aprovada",
        ResultadoVerificacaoFacial.Recusada => "Recusada",
        ResultadoVerificacaoFacial.Erro => "Erro",
        MetodoConfirmacaoEntrega.BiometriaFacial => "Biometria facial",
        MetodoConfirmacaoEntrega.SenhaDispositivo => "Senha do dispositivo",
        MetodoConfirmacaoEntrega.AutorizacaoSupervisor => "Autorização do supervisor",
        OrigemEntrega.Online => "Online",
        OrigemEntrega.Offline => "Offline",
        _ => valor?.ToString() ?? ""
    };

    public static string BadgeStatusPendente(StatusEntregaPendente s) => s switch
    {
        StatusEntregaPendente.AguardandoConfirmacao => "amber",
        StatusEntregaPendente.Confirmada => "green",
        StatusEntregaPendente.Cancelada => "neutral",
        _ => "red"
    };
    public static string BadgeResultadoFacial(ResultadoVerificacaoFacial r) => r switch
    {
        ResultadoVerificacaoFacial.Aprovada => "green",
        ResultadoVerificacaoFacial.Recusada => "red",
        ResultadoVerificacaoFacial.Erro => "amber",
        _ => "neutral"
    };

    public static string BadgeStatusUso(StatusUsoEpi s) => s switch { StatusUsoEpi.Ok => "green", StatusUsoEpi.AVencer => "amber", _ => "red" };
    public static string BadgeSituacao(SituacaoFuncionario s) => s switch { SituacaoFuncionario.Ativo => "green", SituacaoFuncionario.Inativo => "amber", _ => "red" };
    public static string BadgeStatus(StatusRetirada s) => s == StatusRetirada.Entregue ? "green" : "red";
    public static string BadgeExportacao(StatusExportacao s) => s switch { StatusExportacao.Concluida => "green", StatusExportacao.Falha => "red", StatusExportacao.Processando => "blue", _ => "neutral" };
    public static string BadgeEnvio(StatusEnvio s) => s switch { StatusEnvio.Enviado => "green", StatusEnvio.Falha => "red", _ => "amber" };
}

public class PagerVm
{
    public int Pagina { get; set; } = 1;
    public int TotalPaginas { get; set; } = 1;
    public int Total { get; set; }
    public string BaseUrl { get; set; } = "";
    public Dictionary<string, string?> Query { get; set; } = new();
    public string Texto { get; set; } = "registros";

    public string Url(int pagina)
    {
        var partes = new List<string>();
        foreach (var kv in Query)
            if (!string.IsNullOrWhiteSpace(kv.Value))
                partes.Add($"{Uri.EscapeDataString(kv.Key)}={Uri.EscapeDataString(kv.Value!)}");
        partes.Add($"pagina={pagina}");
        return $"{BaseUrl}?{string.Join("&", partes)}";
    }
}

/// <summary>Ícones SVG inline (stroke currentColor) usados nas views.</summary>
public static class Icons
{
    private static readonly Dictionary<string, string> Mapa = new()
    {
        ["home"] = "<path d=\"M3 10.5 12 3l9 7.5\"/><path d=\"M5 9.5V21h14V9.5\"/>",
        ["org"] = "<path d=\"M4 21V5l8-3 8 3v16\"/><path d=\"M9 21v-5h6v5\"/><path d=\"M8 9h.01M12 9h.01M16 9h.01M8 13h.01M12 13h.01M16 13h.01\"/>",
        ["box"] = "<path d=\"M21 8 12 3 3 8v8l9 5 9-5V8Z\"/><path d=\"m3 8 9 5 9-5\"/><path d=\"M12 13v8\"/>",
        ["ops"] = "<circle cx=\"12\" cy=\"12\" r=\"3\"/><path d=\"M19.4 15a1.7 1.7 0 0 0 .3 1.9l.1.1a2 2 0 1 1-2.8 2.8l-.1-.1a1.7 1.7 0 0 0-1.9-.3 1.7 1.7 0 0 0-1 1.5V21a2 2 0 1 1-4 0v-.1a1.7 1.7 0 0 0-1-1.5 1.7 1.7 0 0 0-1.9.3l-.1.1a2 2 0 1 1-2.8-2.8l.1-.1a1.7 1.7 0 0 0 .3-1.9 1.7 1.7 0 0 0-1.5-1H3a2 2 0 1 1 0-4h.1a1.7 1.7 0 0 0 1.5-1 1.7 1.7 0 0 0-.3-1.9l-.1-.1a2 2 0 1 1 2.8-2.8l.1.1a1.7 1.7 0 0 0 1.9.3h.1a1.7 1.7 0 0 0 1-1.5V3a2 2 0 1 1 4 0v.1a1.7 1.7 0 0 0 1 1.5 1.7 1.7 0 0 0 1.9-.3l.1-.1a2 2 0 1 1 2.8 2.8l-.1.1a1.7 1.7 0 0 0-.3 1.9v.1a1.7 1.7 0 0 0 1.5 1H21a2 2 0 1 1 0 4h-.1a1.7 1.7 0 0 0-1.5 1Z\"/>",
        ["swap"] = "<path d=\"M7 4 3 8l4 4\"/><path d=\"M3 8h14\"/><path d=\"m17 20 4-4-4-4\"/><path d=\"M21 16H7\"/>",
        ["chart"] = "<path d=\"M3 3v18h18\"/><path d=\"m7 15 4-4 3 3 5-6\"/>",
        ["file"] = "<path d=\"M14 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8Z\"/><path d=\"M14 2v6h6\"/><path d=\"M8 13h8M8 17h8\"/>",
        ["config"] = "<path d=\"M4 21v-7M4 10V3M12 21v-9M12 8V3M20 21v-5M20 12V3\"/><path d=\"M1 14h6M9 8h6M17 16h6\"/>",
        ["users"] = "<path d=\"M16 21v-2a4 4 0 0 0-4-4H6a4 4 0 0 0-4 4v2\"/><circle cx=\"9\" cy=\"7\" r=\"4\"/><path d=\"M22 21v-2a4 4 0 0 0-3-3.9\"/><path d=\"M16 3.1a4 4 0 0 1 0 7.8\"/>",
        ["logout"] = "<path d=\"M9 21H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h4\"/><path d=\"m16 17 5-5-5-5\"/><path d=\"M21 12H9\"/>",
        ["sun"] = "<circle cx=\"12\" cy=\"12\" r=\"4\"/><path d=\"M12 2v2M12 20v2M4.9 4.9l1.4 1.4M17.7 17.7l1.4 1.4M2 12h2M20 12h2M4.9 19.1l1.4-1.4M17.7 6.3l1.4-1.4\"/>",
        ["moon"] = "<path d=\"M21 12.8A9 9 0 1 1 11.2 3a7 7 0 0 0 9.8 9.8Z\"/>",
        ["menu"] = "<path d=\"M4 6h16M4 12h16M4 18h16\"/>",
        ["chevron"] = "<path d=\"m6 9 6 6 6-6\"/>",
        ["plus"] = "<path d=\"M12 5v14M5 12h14\"/>",
        ["search"] = "<circle cx=\"11\" cy=\"11\" r=\"7\"/><path d=\"m21 21-4.3-4.3\"/>",
        ["filter"] = "<path d=\"M22 3H2l8 9.5V19l4 2v-8.5L22 3Z\"/>",
        ["download"] = "<path d=\"M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4\"/><path d=\"m7 10 5 5 5-5\"/><path d=\"M12 15V3\"/>",
        ["upload"] = "<path d=\"M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4\"/><path d=\"m17 8-5-5-5 5\"/><path d=\"M12 3v12\"/>",
        ["edit"] = "<path d=\"M12 20h9\"/><path d=\"M16.5 3.5a2.1 2.1 0 0 1 3 3L7 19l-4 1 1-4Z\"/>",
        ["trash"] = "<path d=\"M3 6h18\"/><path d=\"M8 6V4h8v2\"/><path d=\"M19 6l-1 14H6L5 6\"/><path d=\"M10 11v6M14 11v6\"/>",
        ["eye"] = "<path d=\"M2 12s3.5-7 10-7 10 7 10 7-3.5 7-10 7S2 12 2 12Z\"/><circle cx=\"12\" cy=\"12\" r=\"3\"/>",
        ["eyeOff"] = "<path d=\"M9.9 4.2A9.5 9.5 0 0 1 12 4c6.5 0 10 8 10 8a18 18 0 0 1-3 3.9M6 6 3 3\"/><path d=\"M9.9 9.9a3 3 0 0 0 4.2 4.2M2 12s2.3-4.6 5.6-6.4\"/>",
        ["close"] = "<path d=\"M18 6 6 18M6 6l12 12\"/>",
        ["alert"] = "<path d=\"M12 9v4M12 17h.01\"/><path d=\"M10.3 3.9 1.8 18a2 2 0 0 0 1.7 3h17a2 2 0 0 0 1.7-3L13.7 3.9a2 2 0 0 0-3.4 0Z\"/>",
        ["copy"] = "<rect x=\"9\" y=\"9\" width=\"13\" height=\"13\" rx=\"2\"/><path d=\"M5 15H4a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2h9a2 2 0 0 1 2 2v1\"/>",
        ["back"] = "<path d=\"M19 12H5\"/><path d=\"m12 19-7-7 7-7\"/>",
        ["print"] = "<path d=\"M6 9V2h12v7\"/><path d=\"M6 18H4a2 2 0 0 1-2-2v-5a2 2 0 0 1 2-2h16a2 2 0 0 1 2 2v5a2 2 0 0 1-2 2h-2\"/><rect x=\"6\" y=\"14\" width=\"12\" height=\"8\"/>",
        ["check"] = "<path d=\"m20 6-11 11-5-5\"/>",
        ["clock"] = "<circle cx=\"12\" cy=\"12\" r=\"9\"/><path d=\"M12 7v5l3 2\"/>"
    };

    public static string Get(string nome) =>
        $"<svg class=\"icon\" viewBox=\"0 0 24 24\" fill=\"none\" stroke=\"currentColor\" stroke-width=\"1.8\" stroke-linecap=\"round\" stroke-linejoin=\"round\" aria-hidden=\"true\">{Mapa.GetValueOrDefault(nome, "")}</svg>";
}
