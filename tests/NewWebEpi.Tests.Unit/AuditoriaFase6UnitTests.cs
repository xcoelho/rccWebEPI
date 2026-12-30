using NewWebEpi.Application;
using Xunit;

namespace NewWebEpi.Tests.Unit;

/// <summary>Auditoria `plano_auditoria_correcoes.md` (BUG-125/132/142 e melhorias).</summary>
public class AuditoriaFase6UnitTests
{
    [Fact]
    public void R03_limite_por_operador_bloqueia_apos_max_falhas_e_libera_na_janela()
    {
        // BUG-125: contador separado por operador (10 falhas/min).
        var operador = Guid.NewGuid();
        var agora = new DateTimeOffset(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);
        Assert.True(LimiteTentativasSupervisorR03.Permitido(operador, agora));
        for (var i = 0; i < LimiteTentativasSupervisorR03.MaxFalhas; i++)
            LimiteTentativasSupervisorR03.RegistrarFalha(operador, agora.AddSeconds(i));
        Assert.False(LimiteTentativasSupervisorR03.Permitido(operador, agora.AddSeconds(30)));
        // outro operador não é afetado
        Assert.True(LimiteTentativasSupervisorR03.Permitido(Guid.NewGuid(), agora.AddSeconds(30)));
        // após a janela, liberado
        Assert.True(LimiteTentativasSupervisorR03.Permitido(operador, agora.AddSeconds(70)));
    }

    [Fact]
    public void R03_limite_sucesso_zera_contador()
    {
        var operador = Guid.NewGuid();
        var agora = new DateTimeOffset(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);
        for (var i = 0; i < LimiteTentativasSupervisorR03.MaxFalhas; i++)
            LimiteTentativasSupervisorR03.RegistrarFalha(operador, agora);
        Assert.False(LimiteTentativasSupervisorR03.Permitido(operador, agora));
        LimiteTentativasSupervisorR03.RegistrarSucesso(operador);
        Assert.True(LimiteTentativasSupervisorR03.Permitido(operador, agora));
    }

    [Theory]
    [InlineData("api")]
    [InlineData("hangfire")]
    [InlineData("health")]
    [InlineData("static")]
    [InlineData("cdn")]
    [InlineData("mail")]
    [InlineData("smtp")]
    public void SlugsReservados_IncluemRotasTecnicas(string slug)
    {
        // Melhoria 5 da auditoria: nomes técnicos/rota não podem virar slug de tenant.
        Assert.True(Regras.SlugReservado(slug));
    }
}
