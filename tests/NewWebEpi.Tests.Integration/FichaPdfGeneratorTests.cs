using System.Text;
using NewWebEpi.Application;
using NewWebEpi.Domain;
using NewWebEpi.Infrastructure.Pdf;
using Xunit;

namespace NewWebEpi.Tests.Integration;

public class FichaPdfGeneratorTests
{
    private static FichaPdfModel Modelo(string pagina)
    {
        return new FichaPdfModel
        {
            NomeEmpresa = "Empresa Teste",
            FuncionarioNome = "Ana",
            FuncionarioMatricula = "1001",
            CodigoVerificacao = "EPI-TESTE1234",
            EmitidoEmLocal = "17/12/2026 10:30",
            Modelo = new FichaModeloSnapshot
            {
                Pagina = pagina,
                Orientacao = "Portrait",
                MargemSuperior = 0,
                MargemInferior = 150,
                MargemLateral = 0,
                Secoes = new List<FichaSecaoSnapshot>
                {
                    new() { Ordem = 1, Tipo = TipoSecaoFicha.Cabecalho },
                    new() { Ordem = 2, Tipo = TipoSecaoFicha.Assinatura }
                }
            }
        };
    }

    [Fact]
    public void Pagina_letter_gera_mediabox_letter()
    {
        var pdf = new FichaPdfGenerator().Gerar(Modelo("Letter"));
        var txt = Encoding.Latin1.GetString(pdf);
        Assert.Contains("%PDF-", txt[..8]);
        Assert.Matches(@"/MediaBox\s*\[\s*0\s+0\s+612\s+792\s*\]", txt);
    }

    [Fact]
    public void Pagina_a4_gera_mediabox_a4()
    {
        var pdf = new FichaPdfGenerator().Gerar(Modelo("A4"));
        var txt = Encoding.Latin1.GetString(pdf);
        Assert.Contains("%PDF-", txt[..8]);
        Assert.Matches(@"/MediaBox\s*\[\s*0\s+0\s+595(\.\d+)?\s+84[12](\.\d+)?\s*\]", txt);
    }
}
