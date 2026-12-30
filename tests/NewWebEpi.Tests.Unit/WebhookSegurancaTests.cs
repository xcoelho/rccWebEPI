using System.Net;
using NewWebEpi.Application;
using NewWebEpi.Domain;
using NewWebEpi.Infrastructure.Services;
using Xunit;

namespace NewWebEpi.Tests.Unit;

public class WebhookSegurancaTests
{
    [Theory]
    [InlineData("https://hooks.example.com/abc", true)]
    [InlineData("http://127.0.0.1/x", false)]
    [InlineData("http://localhost/x", false)]
    [InlineData("http://10.0.0.5/x", false)]
    [InlineData("http://172.16.0.9/x", false)]
    [InlineData("http://192.168.1.10/x", false)]
    [InlineData("http://169.254.169.254/latest/meta-data", false)]
    [InlineData("http://[::1]/x", false)]
    [InlineData("ftp://example.com/x", false)]
    [InlineData("https://user:pass@example.com/x", false)]
    public void UrlPermitida_BloqueiaPrivadasELoopback(string url, bool esperado)
    {
        var uri = new Uri(url);
        Assert.Equal(esperado, WebhookSeguranca.UrlPermitida(uri, out _));
    }

    [Theory]
    [InlineData("http://[::ffff:169.254.169.254]/x", false)]
    [InlineData("http://[::ffff:10.0.0.5]/x", false)]
    [InlineData("http://[::ffff:192.168.1.1]/x", false)]
    [InlineData("http://[::ffff:127.0.0.1]/x", false)]
    [InlineData("http://[fc00::1]/x", false)]
    [InlineData("http://[fd12:3456::1]/x", false)]
    [InlineData("http://[::]/x", false)]
    [InlineData("http://[2606:4700:4700::1111]/x", true)]
    public void UrlPermitida_BloqueiaIpv6MapeadoUlaEUnspecified(string url, bool esperado)
    {
        // BUG-133: IPv4 mapeado em IPv6 (não-loopback), ULA fc00::/7 e :: são proibidos.
        var uri = new Uri(url);
        Assert.Equal(esperado, WebhookSeguranca.UrlPermitida(uri, out _));
    }

    [Fact]
    public void IpProibido_NormalizaMapeadoEBlocheiaUla()
    {
        Assert.True(WebhookSeguranca.IpProibido(IPAddress.Parse("::ffff:169.254.169.254")));
        Assert.True(WebhookSeguranca.IpProibido(IPAddress.Parse("::ffff:10.1.2.3")));
        Assert.True(WebhookSeguranca.IpProibido(IPAddress.Parse("fc00::1")));
        Assert.True(WebhookSeguranca.IpProibido(IPAddress.Parse("::")));
        Assert.False(WebhookSeguranca.IpProibido(IPAddress.Parse("93.184.216.34")));
        Assert.False(WebhookSeguranca.IpProibido(IPAddress.Parse("::ffff:93.184.216.34")));
    }

    [Fact]
    public async Task HostQueResolveParaPrivado_EhRejeitado()
    {
        var (ok, motivo) = await WebhookSeguranca.HostPermitidoAsync("rebind.example.com",
            _ => Task.FromResult(new[] { IPAddress.Parse("10.1.2.3") }));
        Assert.False(ok);
        Assert.Contains("privado", motivo, StringComparison.OrdinalIgnoreCase);

        var (ok2, _) = await WebhookSeguranca.HostPermitidoAsync("hooks.example.com",
            _ => Task.FromResult(new[] { IPAddress.Parse("93.184.216.34") }));
        Assert.True(ok2);
    }

    [Fact]
    public void AssinaturaComTimestamp_IncluiNonceETs()
    {
        var s = WebhookAssinatura.AssinaturaComTimestamp("segredo", "{\"a\":1}", 1700000000, "abc123");
        Assert.StartsWith("t=1700000000,v1=", s);
        var esperado = WebhookAssinatura.HmacSha256Hex("segredo", "1700000000.abc123.{\"a\":1}");
        Assert.Contains(esperado, s);
    }

    [Fact]
    public void Facial087_PrazoDesdeConclusaoENaoContaInfra()
    {
        var concluida = new DateTimeOffset(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);
        // aprovada há 30s da conclusão: dentro da janela mesmo com desafio antigo
        Assert.True(RegrasBiometria.VerificacaoConfirmavelAposConclusao(
            ResultadoVerificacaoFacial.Aprovada, concluida, null, concluida.AddSeconds(30)));
        // 61s depois da conclusão: fora
        Assert.False(RegrasBiometria.VerificacaoConfirmavelAposConclusao(
            ResultadoVerificacaoFacial.Aprovada, concluida, null, concluida.AddSeconds(61)));
        Assert.False(RegrasBiometria.ContaTentativaFacial("erro_engine", ResultadoVerificacaoFacial.Erro));
        Assert.False(RegrasBiometria.ContaTentativaFacial("desafio_expirado", ResultadoVerificacaoFacial.Recusada));
        Assert.False(RegrasBiometria.ContaTentativaFacial("frames_invalidos", ResultadoVerificacaoFacial.Recusada));
        Assert.True(RegrasBiometria.ContaTentativaFacial("similaridade", ResultadoVerificacaoFacial.Recusada));
        Assert.True(RegrasBiometria.ContaTentativaFacial("vivacidade", ResultadoVerificacaoFacial.Recusada));
    }
}
