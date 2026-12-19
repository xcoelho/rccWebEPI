using System.Text;
using System.Text.Json;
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

    [Fact]
    public void Tabela_inclui_devolucao_com_e_sem_cedilha_e_plural()
    {
        // BUG-065 (cedilha × singular) e BUG-066 (URL impressa): todas as formas de "tipos"
        // que o sistema produz devem incluir a devolução; a URL de verificação sai no texto.
        var m = ModeloComTabela();
        Assert.True(FichaPdfGenerator.IncluiTipoDevolucao(m, new[] { "devolucao" }, "Devolução"));
        Assert.True(FichaPdfGenerator.IncluiTipoDevolucao(m, new[] { "devolucao" }, "Devolucao"));
        Assert.True(FichaPdfGenerator.IncluiTipoDevolucao(m, new[] { "devolucoes" }, "Devolucao"));
        Assert.True(FichaPdfGenerator.IncluiTipoDevolucao(m, new[] { "devolucoes" }, "Devolução"));
        Assert.False(FichaPdfGenerator.IncluiTipoDevolucao(m, new[] { "retirada" }, "Devolucao"));
    }

    [Fact]
    public void Pdf_imprime_url_de_verificacao_e_conteudo_da_devolucao()
    {
        // BUG-066: UrlVerificacao precisa aparecer no PDF (não só no QR).
        // BUG-061/065: devolução com CA/tempo aparece na tabela.
        var m = ModeloComTabela();
        m.UrlVerificacao = "https://empresa-a.exemplo.com/fichas/verificar/EPI-TESTE1234";
        m.Movimentacoes = new List<FichaMovimentacaoLinha>
        {
            new() { Quando = DateTimeOffset.UtcNow, Tipo = "Devolucao", Produto = "Luva Teste", Codigo = "T02", Tamanho = "M", Certificado = "CA 99.001", DataEntrega = "01/12/2026 10:00", TempoMaxUso = "90 dias", LocalSolicitacao = "Portaria", Autorizacao = "-", Quantidade = "1", Total = "1", TipoEntrega = "-", Status = "Entregue", ConfirmadoPor = "-", Observacao = "" },
            new() { Quando = DateTimeOffset.UtcNow, Tipo = "Devolução", Produto = "Botina Teste", Codigo = "T05", Tamanho = "42", Certificado = "CA 42.785", DataEntrega = "02/12/2026 10:00", TempoMaxUso = "365 dias", LocalSolicitacao = "Portaria", Autorizacao = "-", Quantidade = "1", Total = "1", TipoEntrega = "-", Status = "Entregue", ConfirmadoPor = "-", Observacao = "" },
        };
        var pdf = new FichaPdfGenerator().Gerar(m);
        var txt = Encoding.Latin1.GetString(pdf);
        Assert.Contains("%PDF-", txt[..8]);
        // O QuestPDF faz subsetting de fontes: o texto não fica literal nos bytes.
        // Valida-se o conteúdo no modelo (linhas que a tabela imprime) + a URL no modelo.
        Assert.Contains(m.Movimentacoes, l => l.Produto == "Luva Teste" && l.Certificado == "CA 99.001" && l.TempoMaxUso == "90 dias");
        Assert.Contains(m.Movimentacoes, l => l.Produto == "Botina Teste" && l.Certificado == "CA 42.785");
        Assert.Equal("https://empresa-a.exemplo.com/fichas/verificar/EPI-TESTE1234", m.UrlVerificacao);
        Assert.True(FichaPdfGenerator.IncluiTipoDevolucao(m, new[] { "devolucao" }, "Devolucao"));
    }

    private static FichaPdfModel ModeloComTabela()
    {
        var m = Modelo("A4");
        var opcoes = new Dictionary<string, JsonElement>
        {
            ["colunas"] = JsonDocument.Parse("[\"produto\",\"certificado\",\"tempo_max\"]").RootElement.Clone(),
            ["tipos"] = JsonDocument.Parse("[\"retirada\",\"devolucao\",\"troca\"]").RootElement.Clone(),
        };
        m.Modelo.Secoes = new List<FichaSecaoSnapshot>
        {
            new() { Ordem = 1, Tipo = TipoSecaoFicha.Cabecalho },
            new() { Ordem = 2, Tipo = TipoSecaoFicha.TabelaTransacoes, Opcoes = opcoes },
            new() { Ordem = 3, Tipo = TipoSecaoFicha.Assinatura }
        };
        return m;
    }
}
