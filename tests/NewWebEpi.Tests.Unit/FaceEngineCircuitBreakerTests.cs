using System.Net;
using System.Text;
using Microsoft.Extensions.Configuration;
using NewWebEpi.Application;
using NewWebEpi.Infrastructure.Services;
using Xunit;

namespace NewWebEpi.Tests.Unit;

public sealed class FaceEngineCircuitBreakerTests
{
    private sealed class HandlerRoteado : HttpMessageHandler
    {
        public int Chamadas { get; private set; }
        public Func<HttpRequestMessage, HttpResponseMessage> Responder { get; set; } =
            _ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"score\":96,\"liveness\":true,\"engine\":\"face-engine-test\",\"modelVersion\":\"test-1.0\",\"quality\":91}", Encoding.UTF8, "application/json")
            };

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Chamadas++;
            return Task.FromResult(Responder(request));
        }
    }

    private sealed class HandlerQueFalha : HttpMessageHandler
    {
        public int Chamadas { get; private set; }
        public bool Falhar { get; set; } = true;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Chamadas++;
            if (Falhar) throw new HttpRequestException("face-engine indisponível");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"score\":96,\"liveness\":true,\"engine\":\"face-engine-test\",\"modelVersion\":\"test-1.0\",\"quality\":91}", Encoding.UTF8, "application/json")
            });
        }
    }

    private static IConfiguration Config(int falhas = 3, int abertoSegundos = 30, bool habilitado = true) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["FaceEngine:BaseUrl"] = "http://face-engine-teste:8000",
            ["FaceEngine:ApiKey"] = "teste",
            ["FaceEngine:TimeoutSeconds"] = "5",
            ["FaceEngine:CircuitBreakerEnabled"] = habilitado.ToString(),
            ["FaceEngine:CircuitBreakerFalhasConsecutivas"] = falhas.ToString(),
            ["FaceEngine:CircuitBreakerAbertoSegundos"] = abertoSegundos.ToString()
        }).Build();

    private static HttpFaceBiometriaService Criar(HttpMessageHandler handler, IConfiguration cfg, Func<DateTimeOffset> agora) =>
        new(cfg, null, handler, null, agora);

    [Fact]
    public async Task AbreAposFalhasConsecutivasEBloqueiaSemTocarRede()
    {
        var agora = new DateTimeOffset(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);
        var handler = new HandlerQueFalha();
        var svc = Criar(handler, Config(falhas: 3, abertoSegundos: 30), () => agora);
        var frames = new[] { "QUJD", "REVG", "R0hJ" };

        for (var i = 0; i < 3; i++)
        {
            var r = await svc.VerificarAsync("template", frames, 85, true);
            Assert.False(r.Ok);
        }
        Assert.Equal(3, handler.Chamadas);
        Assert.True(svc.Circuito.EstaAberto(agora));

        var bloqueada = await svc.VerificarAsync("template", frames, 85, true);
        Assert.False(bloqueada.Ok);
        Assert.Contains("temporariamente indisponível", bloqueada.Erro ?? "");
        Assert.Equal(3, handler.Chamadas);
    }

    [Fact]
    public async Task MeiaAberturaAposPausaEFechaComSucesso()
    {
        var agora = new DateTimeOffset(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);
        var handler = new HandlerQueFalha();
        var svc = Criar(handler, Config(falhas: 2, abertoSegundos: 30), () => agora);
        var frames = new[] { "QUJD", "REVG", "R0hJ" };

        await svc.VerificarAsync("template", frames, 85, true);
        await svc.VerificarAsync("template", frames, 85, true);
        Assert.True(svc.Circuito.EstaAberto(agora));

        agora = agora.AddSeconds(29);
        var aindaBloqueada = await svc.VerificarAsync("template", frames, 85, true);
        Assert.False(aindaBloqueada.Ok);
        Assert.Equal(2, handler.Chamadas);

        agora = agora.AddSeconds(2);
        handler.Falhar = false;
        var recuperada = await svc.VerificarAsync("template", frames, 85, true);
        Assert.True(recuperada.Ok);
        Assert.Equal(3, handler.Chamadas);
        Assert.Equal(0, svc.Circuito.FalhasConsecutivas);
        Assert.False(svc.Circuito.EstaAberto(agora));
    }

    [Fact]
    public async Task SucessoZeraContadorENaoAbre()
    {
        var agora = new DateTimeOffset(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);
        var handler = new HandlerQueFalha();
        var svc = Criar(handler, Config(falhas: 3), () => agora);
        var frames = new[] { "QUJD", "REVG", "R0hJ" };

        await svc.VerificarAsync("template", frames, 85, true);
        await svc.VerificarAsync("template", frames, 85, true);
        handler.Falhar = false;
        Assert.True((await svc.VerificarAsync("template", frames, 85, true)).Ok);
        Assert.Equal(0, svc.Circuito.FalhasConsecutivas);

        handler.Falhar = true;
        await svc.VerificarAsync("template", frames, 85, true);
        await svc.VerificarAsync("template", frames, 85, true);
        Assert.False(svc.Circuito.EstaAberto(agora));
        Assert.Equal(5, handler.Chamadas);
    }

    [Fact]
    public async Task Http4xxNaoContaComoFalhaDeCircuito()
    {
        var agora = new DateTimeOffset(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);
        var handler = new HandlerRoteado
        {
            Responder = _ => new HttpResponseMessage(HttpStatusCode.BadRequest)
            {
                Content = new StringContent("{\"detail\":\"threshold inválido\"}", Encoding.UTF8, "application/json")
            }
        };
        var svc = Criar(handler, Config(falhas: 2), () => agora);
        var frames = new[] { "QUJD", "REVG", "R0hJ" };

        for (var i = 0; i < 3; i++)
        {
            var r = await svc.VerificarAsync("template", frames, 85, true);
            Assert.False(r.Ok);
        }
        Assert.Equal(3, handler.Chamadas);
        Assert.Equal(0, svc.Circuito.FalhasConsecutivas);
        Assert.False(svc.Circuito.EstaAberto(agora));
    }

    [Fact]
    public async Task Http5xxContaComoFalhaDeCircuito()
    {
        var agora = new DateTimeOffset(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);
        var handler = new HandlerRoteado
        {
            Responder = _ => new HttpResponseMessage(HttpStatusCode.InternalServerError)
        };
        var svc = Criar(handler, Config(falhas: 2), () => agora);
        var frames = new[] { "QUJD", "REVG", "R0hJ" };

        await svc.VerificarAsync("template", frames, 85, true);
        await svc.VerificarAsync("template", frames, 85, true);
        Assert.True(svc.Circuito.EstaAberto(agora));
        var bloqueada = await svc.VerificarAsync("template", frames, 85, true);
        Assert.False(bloqueada.Ok);
        Assert.Equal(2, handler.Chamadas);
    }

    [Fact]
    public async Task CircuitBreakerDesabilitadoNaoBloqueia()
    {
        var agora = new DateTimeOffset(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);
        var handler = new HandlerQueFalha();
        var svc = Criar(handler, Config(falhas: 1, habilitado: false), () => agora);
        var frames = new[] { "QUJD", "REVG", "R0hJ" };

        for (var i = 0; i < 3; i++)
            Assert.False((await svc.VerificarAsync("template", frames, 85, true)).Ok);
        Assert.Equal(3, handler.Chamadas);
    }

    [Fact]
    public async Task CancelamentoDoClienteNaoContaComoFalhaDeCircuito()
    {
        var agora = new DateTimeOffset(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);
        var handler = new HandlerRoteado();
        var svc = Criar(handler, Config(falhas: 2), () => agora);
        var frames = new[] { "QUJD", "REVG", "R0hJ" };

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var r = await svc.VerificarAsync("template", frames, 85, true, cts.Token);

        Assert.False(r.Ok);
        Assert.Equal("Requisição cancelada.", r.Erro);
        Assert.Equal(0, svc.Circuito.FalhasConsecutivas);
        Assert.False(svc.Circuito.EstaAberto(agora));
    }

    [Fact]
    public async Task ExcecaoInesperadaNaMeiaAberturaNaoDeixaSondaPresa()
    {
        var agora = new DateTimeOffset(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);
        var handler = new HandlerRoteado
        {
            Responder = _ => throw new HttpRequestException("face-engine indisponível")
        };
        var svc = Criar(handler, Config(falhas: 1, abertoSegundos: 30), () => agora);
        var frames = new[] { "QUJD", "REVG", "R0hJ" };

        Assert.False((await svc.VerificarAsync("template", frames, 85, true)).Ok);
        Assert.True(svc.Circuito.EstaAberto(agora));

        agora = agora.AddSeconds(31);
        handler.Responder = _ => throw new InvalidOperationException("falha inesperada");
        await Assert.ThrowsAsync<InvalidOperationException>(() => svc.VerificarAsync("template", frames, 85, true));

        handler.Responder = _ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"score\":96,\"liveness\":true,\"engine\":\"face-engine-test\",\"modelVersion\":\"test-1.0\",\"quality\":91}", Encoding.UTF8, "application/json")
        };
        var recuperada = await svc.VerificarAsync("template", frames, 85, true);
        Assert.True(recuperada.Ok);
        Assert.Equal(3, handler.Chamadas);
    }

    [Fact]
    public async Task SaudeDoMotor_e_identificacao_de_placeholder()
    {
        var handler = new HandlerRoteado
        {
            Responder = _ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"status\":\"ok\",\"engine\":\"face-engine\",\"modelVersion\":\"v2.1\"}", Encoding.UTF8, "application/json")
            }
        };
        var svc = Criar(handler, Config(), () => DateTimeOffset.UtcNow);
        var saude = await svc.ObterSaudeAsync();
        Assert.True(saude.Ok);
        Assert.False(saude.IndicaPlaceholder);
        Assert.Equal("face-engine", saude.Engine);
        Assert.Equal("v2.1", saude.ModelVersion);

        Assert.True(FaceEngineHealth.Saudavel("face-engine-placeholder", "placeholder-1.0").IndicaPlaceholder);
        Assert.True(FaceEngineHealth.Saudavel("", "v1").IndicaPlaceholder);
        Assert.False(FaceEngineHealth.Falha("sem conexão").IndicaPlaceholder);
    }

    [Fact]
    public async Task SondaAntiStub_ReprovaStubDev()
    {
        var dev = new DevFaceBiometriaService();
        Assert.False(await dev.SondaAntiStubAsync());
    }

    [Fact]
    public async Task SondaAntiStub_AprovaEngineQueDiscrimina()
    {
        // Engine discriminante: enroll devolve tpl-A; verify com frames A aprova (96), com B reprova (10).
        var svc = Criar(new HandlerDiscriminante(), Config(), () => DateTimeOffset.UtcNow);
        Assert.True(await svc.SondaAntiStubAsync());
    }

    private sealed class HandlerDiscriminante : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri?.AbsolutePath ?? "";
            var body = request.Content == null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            if (path.Contains("enroll"))
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("{\"template\":\"tpl-A\",\"engine\":\"real\",\"modelVersion\":\"v2\",\"quality\":90}", Encoding.UTF8, "application/json")
                };
            // frames A em base64 contêm "U09OREEt" (SONDA-); B também — discrimina por "QS0" (A-) vs "Qj" (B)
            var ehA = body.Contains("U09OREEtQS0") || body.Contains("SONDA-A");
            var score = ehA ? 96 : 10;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent($"{{\"score\":{score},\"liveness\":true,\"engine\":\"real\",\"modelVersion\":\"v2\",\"quality\":91}}", Encoding.UTF8, "application/json")
            };
        }
    }

    [Fact]
    public void Opcoes_NormalizaValoresInvalidos()
    {
        var op = new FaceEngineOptions { TimeoutSeconds = 0, CircuitBreakerFalhasConsecutivas = 99, CircuitBreakerAbertoSegundos = 0 };
        op.Normalizar();
        Assert.Equal(15, op.TimeoutSeconds);
        Assert.Equal(5, op.CircuitBreakerFalhasConsecutivas);
        Assert.Equal(30, op.CircuitBreakerAbertoSegundos);
    }
}
