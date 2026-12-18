using Microsoft.AspNetCore.DataProtection;
using NewWebEpi.Application;

namespace NewWebEpi.Web.Services;

/// <summary>Protege o template biométrico com propósito dedicado de Data Protection (NewWebEpi.BiometriaTemplate.v1).</summary>
public sealed class DataProtectionBiometriaTemplateProtector : IBiometriaTemplateProtector
{
    private const string Prefixo = "bio1:";
    private readonly IDataProtector _protector;

    public DataProtectionBiometriaTemplateProtector(IDataProtectionProvider provider)
    {
        _protector = provider.CreateProtector("NewWebEpi.BiometriaTemplate.v1");
    }

    public string Protect(string template) => Prefixo + _protector.Protect(template);

    public string Unprotect(string protegido)
    {
        if (string.IsNullOrWhiteSpace(protegido))
            throw new System.Security.Cryptography.CryptographicException("Template biométrico ausente ou revogado.");
        if (!protegido.StartsWith(Prefixo, StringComparison.Ordinal))
            throw new System.Security.Cryptography.CryptographicException("Formato de template biométrico inválido.");
        return _protector.Unprotect(protegido[Prefixo.Length..]);
    }
}
