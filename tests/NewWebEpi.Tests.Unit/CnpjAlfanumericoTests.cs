using NewWebEpi.Application;
using Xunit;

namespace NewWebEpi.Tests.Unit;

public class CnpjAlfanumericoTests
{
    [Theory]
    [InlineData("11222333000181", true)]   // numérico legado (vetor clássico)
    [InlineData("00.000.000/0001-91", true)] // numérico formatado
    [InlineData("12ABC345018Y00", true)]   // alfanumérico (DV calculado pela regra RFB)
    [InlineData("AB123456000110", true)]   // alfanumérico (DV calculado pela regra RFB)
    [InlineData("12.abc.345/018y-00", true)] // minúsculas + pontuação normalizam
    [InlineData("12ABC345018Y01", false)]  // DV errado
    [InlineData("12ABC345018Y0A", false)]  // DV alfanumérico é inválido (DVs são numéricos)
    [InlineData("11111111111111", false)]  // repetido
    [InlineData("123", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void CnpjValidoAceitaNumericoEAlfanumerico(string? cnpj, bool esperado) =>
        Assert.Equal(esperado, Regras.CnpjValido(cnpj));

    [Fact]
    public void NormalizacaoAlfanumericaPreservaLetrasENumeros()
    {
        Assert.Equal("12ABC345018Y00", Regras.SomenteAlfanumerico("12.abc.345/018y-00"));
        Assert.Equal("11222333000181", Regras.SomenteAlfanumerico("11.222.333/0001-81"));
    }
}
