using NewWebEpi.Infrastructure.Services;
using Xunit;

namespace NewWebEpi.Tests.Unit;

public class CsvInjectionTests
{
    [Theory]
    [InlineData("=1+1", "'=1+1")]
    [InlineData("+cmd", "'+cmd")]
    [InlineData("-2+3", "'-2+3")]
    [InlineData("@SUM(A1:A9)", "'@SUM(A1:A9)")]
    [InlineData("  =HYPERLINK(\"http://x\")", "\"'  =HYPERLINK(\"\"http://x\"\")\"")]
    public void Celula_de_texto_com_formula_e_neutralizada_com_apostrofo(string entrada, string esperado)
    {
        Assert.Equal(esperado, ExportService.CsvCampo(entrada, ';'));
    }

    [Fact]
    public void Celula_normal_nao_e_alterada()
    {
        Assert.Equal("Maria Silva", ExportService.CsvCampo("Maria Silva", ';'));
        Assert.Equal("CA 12.345", ExportService.CsvCampo("CA 12.345", ';'));
        Assert.Equal("", ExportService.CsvCampo(null, ','));
    }

    [Fact]
    public void Celula_com_separador_e_entre_aspas()
    {
        Assert.Equal("\"a;b\"", ExportService.CsvCampo("a;b", ';'));
        Assert.Equal("\"diga \"\"oi\"\"\"", ExportService.CsvCampo("diga \"oi\"", ';'));
    }
}
