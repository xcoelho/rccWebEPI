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

    [Theory]
    [InlineData("\t=1+1", "'\t=1+1")]
    [InlineData("\r=1+1", "\"'\r=1+1\"")]
    public void Celula_com_tab_ou_cr_iniciais_e_neutralizada(string entrada, string esperado)
    {
        // BUG-145: lista OWASP inclui \t e \r iniciais (apóstrofo antes do caractere de controle).
        Assert.Equal(esperado, ExportService.CsvCampo(entrada, ';'));
    }

    [Fact]
    public async Task ImportService_LeCampoMultilinhaEntreAspas()
    {
        // BUG-145: quebra de linha dentro de aspas pertence ao mesmo registro.
        var csv = "Nome;Email;Observacao\r\n\"Maria\";maria@x.com;\"linha 1\nlinha 2\"\r\n\"João\";joao@x.com;\"\"\"citado\"\"\"\r\n";
        var linhas = await new ImportService().LerAsync(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(csv)), "x.csv");
        Assert.Equal(2, linhas.Count);
        Assert.Equal("Maria", linhas[0]["Nome"]);
        Assert.Contains("linha 1", linhas[0]["Observacao"]);
        Assert.Contains("linha 2", linhas[0]["Observacao"]);
        Assert.Equal("\"citado\"", linhas[1]["Observacao"]);
    }
}
