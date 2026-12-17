using Microsoft.AspNetCore.DataProtection;
using NewWebEpi.Application;

namespace NewWebEpi.Web.Services;

public sealed class DataProtectionSecretProtector : ISecretProtector
{
    private const string Prefixo = "dp:";
    private readonly IDataProtector _protector;

    public DataProtectionSecretProtector(IDataProtectionProvider provider)
    {
        _protector = provider.CreateProtector("NewWebEpi.WebhookSecret.v1");
    }

    public string Protect(string segredo) => Prefixo + _protector.Protect(segredo);

    public string Unprotect(string protegido)
    {
        if (string.IsNullOrEmpty(protegido)) return "";
        return protegido.StartsWith(Prefixo, StringComparison.Ordinal)
            ? _protector.Unprotect(protegido[Prefixo.Length..])
            : protegido;
    }
}
