using System.Net;

namespace NewWebEpi.Application;

/// <summary>Regras de allowlist de IP (endereço exato ou CIDR), com normalização IPv4 mapeado em IPv6.</summary>
public static class IpRules
{
    private static IPAddress Normalizar(IPAddress ip) => ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip;

    public static bool Permitido(IPAddress ip, string regra)
    {
        if (string.IsNullOrWhiteSpace(regra)) return false;
        var alvo = Normalizar(ip);
        var texto = regra.Trim();

        if (IPAddress.TryParse(texto, out var exato))
            return alvo.Equals(Normalizar(exato));

        var partes = texto.Split('/');
        if (partes.Length != 2 || !IPAddress.TryParse(partes[0], out var rede) || !int.TryParse(partes[1], out var prefixo))
            return false;

        var eraMapeada = rede.IsIPv4MappedToIPv6;
        var redeNormalizada = Normalizar(rede);
        if (eraMapeada && prefixo >= 96) prefixo -= 96;
        if (alvo.AddressFamily != redeNormalizada.AddressFamily) return false;

        var ipBytes = alvo.GetAddressBytes();
        var redeBytes = redeNormalizada.GetAddressBytes();
        if (ipBytes.Length != redeBytes.Length) return false;

        var totalBits = ipBytes.Length * 8;
        if (prefixo < 0 || prefixo > totalBits) return false;
        for (var i = 0; i < prefixo; i++)
        {
            var bit = 0x80 >> (i % 8);
            if ((ipBytes[i / 8] & bit) != (redeBytes[i / 8] & bit)) return false;
        }
        return true;
    }
}
