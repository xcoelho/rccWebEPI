using System.Globalization;

namespace NewWebEpi.Application;

/// <summary>BUG-092.1: parse de quantidade em pt-BR ("1,5" = 1.5) com rejeição de inválido.</summary>
public static class QuantidadeParse
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public static bool Tentar(string? texto, out decimal valor)
    {
        valor = 0m;
        if (string.IsNullOrWhiteSpace(texto)) return false;
        var t = texto.Trim();
        // BUG-092.1: pt-BR usa vírgula decimal ("1,5"=1.5); invariante usa ponto ("1.5"=1.5).
        // Tenta invariante primeiro para "1.5" não virar 15 (milhar pt-BR); vírgula vai para ponto.
        if (t.Contains(','))
        {
            var normalizado = t.Replace(".", "").Replace(',', '.');
            if (decimal.TryParse(normalizado, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out valor))
                return true;
        }
        else if (decimal.TryParse(t, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out valor))
        {
            return true;
        }
        valor = 0m;
        return false;
    }

    public static decimal? TentarOuNulo(string? texto) => Tentar(texto, out var v) ? v : null;
}
