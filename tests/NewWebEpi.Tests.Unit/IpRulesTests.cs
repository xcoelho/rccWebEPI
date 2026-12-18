using System.Net;
using NewWebEpi.Application;
using Xunit;

namespace NewWebEpi.Tests.Unit;

public sealed class IpRulesTests
{
    [Theory]
    [InlineData("192.168.1.10", "192.168.1.10", true)]
    [InlineData("192.168.1.10", "192.168.1.11", false)]
    [InlineData("192.168.1.10", "192.168.1.0/24", true)]
    [InlineData("192.168.1.10", "10.0.0.0/8", false)]
    [InlineData("::1", "::1", true)]
    [InlineData("2001:db8::1", "2001:db8::/32", true)]
    [InlineData("2001:db9::1", "2001:db8::/32", false)]
    public void EnderecoExatoECidr(string ip, string regra, bool esperado) =>
        Assert.Equal(esperado, IpRules.Permitido(IPAddress.Parse(ip), regra));

    [Theory]
    [InlineData("::ffff:192.168.1.10", "192.168.1.10")]
    [InlineData("::ffff:192.168.1.10", "192.168.1.0/24")]
    [InlineData("::ffff:192.168.1.10", "::ffff:192.168.1.0/120")]
    public void NormalizaIpv4MapeadoEmIpv6(string ip, string regra) =>
        Assert.True(IpRules.Permitido(IPAddress.Parse(ip), regra));

    [Theory]
    [InlineData("192.168.1.10", "")]
    [InlineData("192.168.1.10", "192.168.1.0/33")]
    [InlineData("192.168.1.10", "invalido")]
    [InlineData("192.168.1.10", "2001:db8::/32")]
    public void RegrasInvalidasOuDeFamiliaDiferenteNaoPermitem(string ip, string regra) =>
        Assert.False(IpRules.Permitido(IPAddress.Parse(ip), regra));
}
