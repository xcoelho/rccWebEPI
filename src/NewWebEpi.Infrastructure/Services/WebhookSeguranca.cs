using System.Net;
using System.Net.Sockets;

namespace NewWebEpi.Infrastructure.Services;

/// <summary>BUG-058: validação anti-SSRF de URLs de webhook (cadastro e entrega).</summary>
public static class WebhookSeguranca
{
    public static bool UrlPermitida(Uri uri, out string motivo)
    {
        motivo = "";
        if (uri is null) { motivo = "URL inválida."; return false; }
        if (uri.Scheme is not ("http" or "https")) { motivo = "Use http(s)."; return false; }
        if (!string.IsNullOrEmpty(uri.UserInfo)) { motivo = "URL com credenciais não é permitida."; return false; }
        var host = uri.Host.Trim().TrimEnd('.').ToLowerInvariant();
        if (host is "localhost" or "metadata.google.internal") { motivo = "Host não permitido."; return false; }
        if (IPAddress.TryParse(host, out var ip))
        {
            if (EhPrivadoOuProibido(ip)) { motivo = "IP privado/loopback/link-local não permitido."; return false; }
            return true;
        }
        return true;
    }

    public static async Task<(bool Permitido, string Motivo)> HostPermitidoAsync(string host, Func<string, Task<IPAddress[]>> resolver)
    {
        if (string.IsNullOrWhiteSpace(host)) return (false, "Host vazio.");
        var h = host.Trim().TrimEnd('.').ToLowerInvariant();
        if (h is "localhost" or "metadata.google.internal") return (false, "Host não permitido.");
        if (IPAddress.TryParse(h, out var literal))
        {
            if (EhPrivadoOuProibido(literal)) return (false, "IP privado/loopback/link-local não permitido.");
            return (true, "");
        }
        IPAddress[] ips;
        try { ips = await resolver(h); }
        catch (Exception ex) { return (false, $"Falha ao resolver host: {ex.Message}"); }
        if (ips.Length == 0) return (false, "Host sem endereço.");
        if (ips.Any(EhPrivadoOuProibido)) return (false, "Host resolve para IP privado/loopback/link-local.");
        return (true, "");
    }

    /// <summary>
    /// BUG-133: bloqueia loopback/privados/reservados nas duas famílias. IPv4 mapeado em IPv6
    /// (ex.: ::ffff:169.254.169.254) é normalizado para IPv4 antes da checagem; ULA (fc00::/7)
    /// e :: também são proibidos. Público para reutilização no ConnectCallback (anti DNS rebinding).
    /// </summary>
    public static bool IpProibido(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (IPAddress.IsLoopback(ip)) return true;
        var b = ip.GetAddressBytes();
        if (ip.AddressFamily == AddressFamily.InterNetworkV6)
        {
            if (ip.Equals(IPAddress.IPv6Any)) return true;             // ::
            if (ip.IsIPv6LinkLocal || ip.IsIPv6Multicast || ip.IsIPv6SiteLocal) return true;
            if ((b[0] & 0xFE) == 0xFC) return true;                    // ULA fc00::/7
            return false;
        }
        if (b.Length != 4) return true;
        if (b[0] == 10) return true;                                   // 10/8
        if (b[0] == 172 && b[1] >= 16 && b[1] <= 31) return true;     // 172.16/12
        if (b[0] == 192 && b[1] == 168) return true;                  // 192.168/16
        if (b[0] == 169 && b[1] == 254) return true;                  // link-local
        if (b[0] == 100 && b[1] >= 64 && b[1] <= 127) return true;    // CGNAT 100.64/10
        if (b[0] == 0 || b[0] >= 224) return true;                    // 0/8, multicast/reservado
        return false;
    }

    private static bool EhPrivadoOuProibido(IPAddress ip) => IpProibido(ip);
}
