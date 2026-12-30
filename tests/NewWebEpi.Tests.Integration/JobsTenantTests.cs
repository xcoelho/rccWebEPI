using Xunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using NewWebEpi.Domain;
using NewWebEpi.Infrastructure.Jobs;
using NewWebEpi.Infrastructure.Persistence;

namespace NewWebEpi.Tests.Integration;

/// <summary>
/// BUG-100: jobs Hangfire rodam em escopo DI novo, SEM tenant da request e SEM bypass pré-setado
/// (como o ativator do Hangfire). Antes da correção, a RLS fail-closed + o filtro global vazio
/// faziam os jobs enxergarem 0 linhas (webhook nunca entregue, expiradas nunca marcadas).
/// </summary>
[Collection("SqlServer")]
public sealed class JobsTenantTests
{
    private readonly SqlServerFixture _fx;
    public JobsTenantTests(SqlServerFixture fx) => _fx = fx;

    private static void Descartar(AppDbContext db)
    {
        foreach (var s in db.GetScopes()) s.Dispose();
    }

    [Fact]
    public async Task EntregarWebhook_EmEscopoSemTenant_ProcessaEntregaDaEmpresa()
    {
        var empresaId = _fx.EmpresaIdPorSlug("empresa-a");
        var webhookId = Guid.NewGuid();
        var entregaId = Guid.NewGuid();

        // Semeia webhook + entrega pendente da empresa A (com tenant definido, como na request real).
        var dbSeed = _fx.CriarDb(empresaId);
        try
        {
            dbSeed.Webhooks.Add(new Webhook
            {
                Id = webhookId, EmpresaId = empresaId, Nome = "Teste BUG-100",
                Url = "http://127.0.0.1:9/hook", SegredoCriptografado = "", Eventos = "retirada.criada",
                Ativo = true, CriadoEmUtc = DateTimeOffset.UtcNow
            });
            dbSeed.WebhookEntregas.Add(new WebhookEntrega
            {
                Id = entregaId, EmpresaId = empresaId, WebhookId = webhookId, Evento = "retirada.criada",
                PayloadJson = "{\"teste\":true}", Status = StatusEnvio.Pendente, CriadoEmUtc = DateTimeOffset.UtcNow
            });
            await dbSeed.SaveChangesAsync();
        }
        finally { Descartar(dbSeed); }

        // Executa o job em escopo NOVO, sem definir empresa/bypass (padrão Hangfire).
        using var escopo = _fx.CriarEscopo();
        var jobs = escopo.ServiceProvider.GetRequiredService<ExportacaoJobs>();
        await jobs.EntregarWebhook(entregaId);

        // A entrega deve ter sido processada (tentativa registrada) — antes da correção ficava Pendente intacta.
        var dbCheck = _fx.CriarDb(empresaId);
        try
        {
            var entrega = await dbCheck.WebhookEntregas.AsNoTracking().FirstOrDefaultAsync(e => e.Id == entregaId);
            Assert.NotNull(entrega);
            Assert.True(entrega!.Tentativas >= 1, "Job não processou a entrega (tenant ausente → RLS bloqueou a leitura).");
            Assert.NotEqual(StatusEnvio.Pendente, entrega.Status);
        }
        finally { Descartar(dbCheck); }
    }

    [Fact]
    public async Task LimparEntregasExpiradas_EmEscopoSemTenant_MarcaExpiradasDeTodasEmpresas()
    {
        var empresaId = _fx.EmpresaIdPorSlug("empresa-a");
        var dbSeed = _fx.CriarDb(empresaId);
        Guid entregaId;
        try
        {
            var ponto = await dbSeed.PontosEntrega.AsNoTracking().FirstOrDefaultAsync(p => p.EmpresaId == empresaId);
            var func = await dbSeed.Funcionarios.AsNoTracking().FirstOrDefaultAsync(f => f.EmpresaId == empresaId);
            var arm = await dbSeed.Armazens.AsNoTracking().FirstOrDefaultAsync(a => a.EmpresaId == empresaId);
            Assert.NotNull(func); Assert.NotNull(arm);
            if (ponto == null)
            {
                // Autossuficiência: o seed não cria PontoEntrega (antes dependia de resíduo de outra rodada).
                ponto = new PontoEntrega { EmpresaId = empresaId, Nome = $"Ponto Job {Guid.NewGuid():N}", ArmazemId = arm!.Id, Ativo = true };
                dbSeed.PontosEntrega.Add(ponto);
                await dbSeed.SaveChangesAsync();
            }
            var entrega = new EntregaPendente
            {
                EmpresaId = empresaId, FuncionarioId = func!.Id, ArmazemId = arm!.Id, PontoEntregaId = ponto.Id,
                OperadorUsuarioId = Guid.NewGuid(), Status = StatusEntregaPendente.AguardandoConfirmacao,
                Origem = OrigemEntrega.Online, CriadaEmUtc = DateTimeOffset.UtcNow.AddMinutes(-20),
                ExpiraEmUtc = DateTimeOffset.UtcNow.AddMinutes(-5)
            };
            dbSeed.EntregasPendentes.Add(entrega);
            await dbSeed.SaveChangesAsync();
            entregaId = entrega.Id;
        }
        finally { Descartar(dbSeed); }

        using var escopo = _fx.CriarEscopo();
        var manut = escopo.ServiceProvider.GetRequiredService<ManutencaoJobs>();
        await manut.LimparEntregasExpiradas();

        var dbCheck = _fx.CriarDb(empresaId);
        try
        {
            var marcada = await dbCheck.EntregasPendentes.AsNoTracking().FirstOrDefaultAsync(e => e.Id == entregaId);
            Assert.NotNull(marcada);
            Assert.Equal(StatusEntregaPendente.Expirada, marcada!.Status);
        }
        finally { Descartar(dbCheck); }
    }
}
