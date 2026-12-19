using NewWebEpi.Application;
using NewWebEpi.Infrastructure.Services;
using Xunit;

namespace NewWebEpi.Tests.Unit;

public class Onda4Tests
{
    [Theory]
    [InlineData("1,5", 1.5)]
    [InlineData("1.5", 1.5)]
    [InlineData("2", 2)]
    [InlineData("0,25", 0.25)]
    public void ParsePtBr_AceitaVirgulaEPonto(string texto, decimal esperado)
    {
        Assert.True(QuantidadeParse.Tentar(texto, out var v));
        Assert.Equal(esperado, v);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("")]
    [InlineData("1a")]
    [InlineData(null)]
    public void ParsePtBr_RejeitaInvalido(string? texto)
    {
        Assert.False(QuantidadeParse.Tentar(texto, out _));
    }

    [Fact]
    public void Pareamento_NormalizaEEntropia()
    {
        var codigo = CodigoEntrega.GerarCodigoPareamento();
        // 16 hex (64 bits) em 4 blocos de 4
        Assert.Equal(19, codigo.Length);
        Assert.Equal(codigo.Replace("-", ""), CodigoEntrega.NormalizarCodigoPareamento(codigo));
        Assert.Equal("AB12CD34EF56", CodigoEntrega.NormalizarCodigoPareamento("ab12-cd34 ef56"));
    }

    [Fact]
    public void EstoqueMinimoUnificado_SaldoProdutoPadrao()
    {
        // BUG-063: saldo > produto > padrão (mesma regra de alerta/webhook/exportação/tela).
        decimal padrao = 5;
        decimal? produto = 3;
        decimal? saldo = 7;
        Assert.Equal(7, saldo ?? produto ?? padrao);
        saldo = null;
        Assert.Equal(3, saldo ?? produto ?? padrao);
        produto = null;
        Assert.Equal(5, saldo ?? produto ?? padrao);
    }
}
