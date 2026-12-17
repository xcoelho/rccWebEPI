using NewWebEpi.Application;
using NewWebEpi.Infrastructure.Pdf;
using NewWebEpi.Infrastructure.Services;
using Xunit;

namespace NewWebEpi.Tests.Integration;

public class WebhookAssinaturaTests
{
    [Fact]
    public void HmacSha256Hex_gera_hmac_sha256_esperado()
    {
        var assinatura = WebhookAssinatura.HmacSha256Hex("Jefe", "what do ya want for nothing?");
        Assert.Equal("5bdcc146bf60754e6a042426089575c75a003f089d2739839dec58b964ec3843", assinatura);
    }

    [Fact]
    public void AplicarPlaceholders_usa_data_local_emitida()
    {
        var model = new FichaPdfModel { FuncionarioNome = "Ana", EmitidoEmLocal = "17/12/2026 10:30" };
        Assert.Equal("Ana 17/12/2026", FichaPdfGenerator.AplicarPlaceholders("{{nome}} {{data}}", model));
    }
}
