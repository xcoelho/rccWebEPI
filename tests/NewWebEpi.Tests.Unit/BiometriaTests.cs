using Xunit;
using NewWebEpi.Application;
using NewWebEpi.Domain;

namespace NewWebEpi.Tests.Unit;

public class BiometriaTests
{
    [Fact]
    public void SenhaDispositivo_HashEVerificacao()
    {
        var hash = SenhaDispositivo.Hash("abc123");
        Assert.StartsWith("pbkdf2$100000$", hash);
        Assert.DoesNotContain("abc123", hash);
        Assert.True(SenhaDispositivo.Verificar("abc123", hash));
        Assert.False(SenhaDispositivo.Verificar("abc124", hash));
        Assert.False(SenhaDispositivo.Verificar(null, hash));
        Assert.False(SenhaDispositivo.Verificar("abc123", null));
        Assert.False(SenhaDispositivo.Verificar("abc123", "texto-plano"));
        Assert.NotEqual(hash, SenhaDispositivo.Hash("abc123"));
    }

    [Theory]
    [InlineData(83, true)]
    [InlineData(85, true)]
    [InlineData(95, true)]
    [InlineData(82, false)]
    [InlineData(70, false)]
    [InlineData(96, false)]
    public void ValidarLimiar_Entre83E95(int limiar, bool valido)
        => Assert.Equal(valido, RegrasBiometria.ValidarLimiar(limiar) is null);

    [Theory]
    [InlineData(85, 85, true)]
    [InlineData(95, 85, true)]
    [InlineData(84.99, 85, false)]
    public void ScoreAprovado_ComparaComLimiar(decimal score, int limiar, bool esperado)
        => Assert.Equal(esperado, RegrasBiometria.ScoreAprovado(score, limiar));

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    [InlineData(true, false, true)]
    public void Liveness_Aprovada(bool liveness, bool exigir, bool esperado)
        => Assert.Equal(esperado, RegrasBiometria.LivenessAprovada(liveness, exigir));

    [Theory]
    [InlineData(true, "pbkdf2$1$x$y", true)]
    [InlineData(true, null, false)]
    [InlineData(false, "pbkdf2$1$x$y", false)]
    public void FallbackSenha_DependeDaConfigEDoHash(bool permitir, string? hash, bool esperado)
        => Assert.Equal(esperado, RegrasBiometria.PodeUsarFallbackSenha(permitir, hash));

    [Fact]
    public void FallbackSupervisor_DependeDaConfig()
    {
        Assert.True(RegrasBiometria.PodeUsarFallbackSupervisor(true));
        Assert.False(RegrasBiometria.PodeUsarFallbackSupervisor(false));
    }

    [Fact]
    public void Qualidade_TemMinimoDeCadastro()
    {
        Assert.True(RegrasBiometria.QualidadeSuficiente(60));
        Assert.False(RegrasBiometria.QualidadeSuficiente(59));
    }

    [Fact]
    public void Desafio_UsoUnicoEExpiracao()
    {
        var agora = DateTimeOffset.UtcNow;
        Assert.True(RegrasBiometria.DesafioUtilizavel(ResultadoVerificacaoFacial.Pendente, agora.AddSeconds(30), agora));
        Assert.False(RegrasBiometria.DesafioUtilizavel(ResultadoVerificacaoFacial.Pendente, agora.AddSeconds(-1), agora));
        Assert.False(RegrasBiometria.DesafioUtilizavel(ResultadoVerificacaoFacial.Aprovada, agora.AddSeconds(30), agora));
    }

    [Fact]
    public void Verificacao_Confirmavel_ExigeAprovadaNaoUsadaENaoExpirada()
    {
        var agora = DateTimeOffset.UtcNow;
        Assert.True(RegrasBiometria.VerificacaoConfirmavel(ResultadoVerificacaoFacial.Aprovada, agora.AddSeconds(30), null, agora));
        Assert.False(RegrasBiometria.VerificacaoConfirmavel(ResultadoVerificacaoFacial.Aprovada, agora.AddSeconds(-1), null, agora));
        Assert.False(RegrasBiometria.VerificacaoConfirmavel(ResultadoVerificacaoFacial.Aprovada, agora.AddSeconds(30), agora, agora));
        Assert.False(RegrasBiometria.VerificacaoConfirmavel(ResultadoVerificacaoFacial.Recusada, agora.AddSeconds(30), null, agora));
        Assert.False(RegrasBiometria.VerificacaoConfirmavel(ResultadoVerificacaoFacial.Pendente, agora.AddSeconds(30), null, agora));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(4, false)]
    [InlineData(5, true)]
    [InlineData(6, true)]
    public void Tentativas_RespeitamMaximo(int tentativas, bool excedidas)
        => Assert.Equal(excedidas, RegrasBiometria.TentativasExcedidas(tentativas));

    [Fact]
    public void Codigos_GeramFormatoEsperado()
    {
        var codigo = CodigoEntrega.Gerar();
        Assert.Matches("^EPI-[A-Z2-9]{4}-[A-Z2-9]{4}$", codigo);
        var pareamento = CodigoEntrega.GerarCodigoPareamento();
        // BUG-092.2: 8 bytes (64 bits), 4 blocos de 4 hex.
        Assert.Matches("^[0-9A-F]{4}-[0-9A-F]{4}-[0-9A-F]{4}-[0-9A-F]{4}$", pareamento);
    }
}
