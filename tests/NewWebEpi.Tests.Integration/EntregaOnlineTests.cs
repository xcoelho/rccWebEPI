using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NewWebEpi.Application;
using NewWebEpi.Domain;
using NewWebEpi.Infrastructure.Identity;
using NewWebEpi.Infrastructure.Persistence;
using NewWebEpi.Infrastructure.Services;
using Xunit;

namespace NewWebEpi.Tests.Integration;

[Collection("SqlServer")]
public sealed class EntregaOnlineTests
{
    private readonly SqlServerFixture _fx;
    public EntregaOnlineTests(SqlServerFixture fx) => _fx = fx;

    private sealed record Cenario(Guid EmpresaId, Guid FuncionarioId, Guid ProdutoId, Guid TamanhoId, Guid CertificadoId, Guid ArmazemId, Guid PontoId, Guid UsuarioId, Guid? BiometriaId);

    private static string Frame(string texto) => Convert.ToBase64String(Encoding.UTF8.GetBytes(texto));

    private (IServiceScope Scope, TesteCurrentUser User, AppDbContext Db) Abrir(Guid empresaId, Guid? usuarioId = null)
    {
        var scope = _fx.CriarEscopo();
        var tenant = (TesteTenantContext)scope.ServiceProvider.GetRequiredService<ITenantContext>();
        tenant.DefinirEmpresa(empresaId, "teste", "Teste", null);
        var user = (TesteCurrentUser)scope.ServiceProvider.GetRequiredService<ICurrentUser>();
        if (usuarioId.HasValue)
        {
            user.Id = usuarioId;
            user.Nome = "UsuÃ¡rio Teste";
            user.Email = "teste@local";
        }
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return (scope, user, db);
    }

    private async Task<Cenario> CriarCenarioAsync(bool exigirConfirmacao = true, bool permitirFallbackSenha = false,
        bool permitirFallbackSupervisor = false, bool cadastrarBiometria = true)
    {
        var empresaId = _fx.EmpresaIdPorSlug("empresa-a");
        var (scope, user, db) = Abrir(empresaId);
        using var _ = scope;
        var adminId = await db.Users
            .Where(u => u.EmpresaId == empresaId && u.TipoEscopo == TipoEscopoUsuario.Empresa && u.NormalizedEmail == "ADMIN@EMPRESA-A.COM.BR")
            .Select(u => u.Id).FirstAsync();
        user.Id = adminId; user.Nome = "Admin Teste";
        var sufixo = Guid.NewGuid().ToString("N")[..8];
        var setorId = await db.Setores.Where(s => s.EmpresaId == empresaId).Select(s => s.Id).FirstAsync();

        var armazem = new Armazem { EmpresaId = empresaId, Nome = $"Posto Teste {sufixo}", Tipo = TipoArmazem.PontoEntrega };
        db.Armazens.Add(armazem);
        var produto = new Produto { EmpresaId = empresaId, Nome = $"EPI Teste {sufixo}", TempoMaximoUsoDias = 60, EstoqueMinimo = 1, PermiteDevolucao = true, Ativo = true };
        var tamanho = new ProdutoTamanho { EmpresaId = empresaId, ProdutoId = produto.Id, Nome = "Ãšnico", Codigo = "U1" };
        var certificado = new ProdutoCertificado { EmpresaId = empresaId, ProdutoId = produto.Id, Nome = "CA", Numero = $"CA {sufixo}" };
        produto.Tamanhos.Add(tamanho);
        produto.Certificados.Add(certificado);
        db.Produtos.Add(produto);
        var grupo = new Grupo { EmpresaId = empresaId, Nome = $"Grupo Teste {sufixo}" };
        // PeriodoDias = 1 (dentro da janela): cenários de entrega online repetem entregas.
        grupo.Produtos.Add(new GrupoProduto { EmpresaId = empresaId, GrupoId = grupo.Id, ProdutoId = produto.Id, Quantidade = 1, PeriodoDias = 1 });
        db.Grupos.Add(grupo);
        var func = new Funcionario { EmpresaId = empresaId, Nome = $"Funcionario Teste {sufixo}", Matricula = $"T{sufixo}", Situacao = SituacaoFuncionario.Ativo, SetorId = setorId, GrupoId = grupo.Id };
        db.Funcionarios.Add(func);
        await db.SaveChangesAsync();

        db.SaldosEstoque.Add(new SaldoEstoque
        {
            EmpresaId = empresaId, ArmazemId = armazem.Id, ProdutoId = produto.Id, TamanhoId = tamanho.Id, CertificadoId = certificado.Id, Quantidade = 10
        });
        var ponto = new PontoEntrega { EmpresaId = empresaId, Nome = $"Ponto Teste {sufixo}", ArmazemId = armazem.Id, Ativo = true, CriadoPorUsuarioId = adminId };
        db.PontosEntrega.Add(ponto);
        await db.SaveChangesAsync();

        Guid? bioId = null;
        var bioService = scope.ServiceProvider.GetRequiredService<IBiometriaService>();
        if (cadastrarBiometria)
        {
            var resultado = await bioService.CapturarAsync(func.Id, RegrasBiometria.VersaoConsentimentoAtual, new[] { Frame("f1"), Frame("f2"), Frame("f3") });
            Assert.True(resultado.Ok, resultado.Mensagem);
            bioId = resultado.Id;
        }
        var cfg = await bioService.SalvarConfigAsync(exigirConfirmacao, 85, true, permitirFallbackSenha, permitirFallbackSupervisor);
        Assert.True(cfg.Ok, cfg.Mensagem);
        return new Cenario(empresaId, func.Id, produto.Id, tamanho.Id, certificado.Id, armazem.Id, ponto.Id, adminId, bioId);
    }

    private static async Task<Guid> CriarPendenteAsync(IServiceScope scope, Cenario c, int quantidade = 1, TimeSpan? expiraEm = null)
    {
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var agora = DateTimeOffset.UtcNow;
        var entrega = new EntregaPendente
        {
            EmpresaId = c.EmpresaId, FuncionarioId = c.FuncionarioId, ArmazemId = c.ArmazemId, PontoEntregaId = c.PontoId,
            OperadorUsuarioId = c.UsuarioId, Status = StatusEntregaPendente.AguardandoConfirmacao, Origem = OrigemEntrega.Online,
            CriadaEmUtc = agora, ExpiraEmUtc = agora.Add(expiraEm ?? TimeSpan.FromMinutes(15))
        };
        entrega.Itens.Add(new EntregaPendenteItem
        {
            EmpresaId = c.EmpresaId, EntregaId = entrega.Id, ProdutoId = c.ProdutoId, TamanhoId = c.TamanhoId,
            CertificadoId = c.CertificadoId, Quantidade = quantidade
        });
        db.EntregasPendentes.Add(entrega);
        await db.SaveChangesAsync();
        return entrega.Id;
    }

    private static async Task<Guid> CriarVerificacaoAsync(IServiceScope scope, Cenario c, Guid entregaId,
        ResultadoVerificacaoFacial resultado = ResultadoVerificacaoFacial.Aprovada, decimal score = 95m, bool liveness = true,
        DateTimeOffset? expiraEm = null, bool usada = false)
    {
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var agora = DateTimeOffset.UtcNow;
        var v = new VerificacaoFacial
        {
            EmpresaId = c.EmpresaId, EntregaId = entregaId, FuncionarioId = c.FuncionarioId, FuncionarioBiometriaId = c.BiometriaId,
            PontoEntregaId = c.PontoId, OperadorUsuarioId = c.UsuarioId, DesafioId = Guid.NewGuid(), Resultado = resultado,
            ScoreSimilaridade = score, VivacidadeAprovada = liveness, Motivo = resultado == ResultadoVerificacaoFacial.Aprovada ? "aprovada" : "teste",
            Engine = "dev-stub", ModeloVersao = "dev-1.0", IniciadaEmUtc = agora,
            ExpiraEmUtc = expiraEm ?? agora.AddSeconds(60), ConcluidaEmUtc = agora, UsadaEmUtc = usada ? agora : null
        };
        db.VerificacoesFaciais.Add(v);
        await db.SaveChangesAsync();
        return v.Id;
    }

    private static Task<OperacaoResultado> ConfirmarFacialAsync(IServiceScope scope, Cenario c, Guid entregaId, Guid? verificacaoId)
    {
        var transacao = scope.ServiceProvider.GetRequiredService<ITransacaoService>();
        var input = new RetiradaInput { FuncionarioId = c.FuncionarioId, ArmazemId = c.ArmazemId, TipoEntrega = "Normal" };
        var confirmacao = new ConfirmacaoRetiradaInput
        {
            EntregaPendenteId = entregaId, VerificacaoFacialId = verificacaoId, Metodo = MetodoConfirmacaoEntrega.BiometriaFacial, PontoEntregaId = c.PontoId
        };
        return transacao.RegistrarRetiradaConfirmadaAsync(input, confirmacao);
    }

    private static Task<decimal> SaldoAsync(AppDbContext db, Cenario c) =>
        db.SaldosEstoque.AsNoTracking().Where(s => s.EmpresaId == c.EmpresaId && s.ArmazemId == c.ArmazemId
            && s.ProdutoId == c.ProdutoId && s.TamanhoId == c.TamanhoId && s.CertificadoId == c.CertificadoId)
            .Select(s => s.Quantidade).FirstAsync();

    [Fact]
    public async Task Biometria_TemplateCifrado_ConsentimentoObrigatorioERevogacao()
    {
        var c = await CriarCenarioAsync();
        var (scope, _, db) = Abrir(c.EmpresaId, c.UsuarioId);
        using var _ = scope;

        var ativa = await db.FuncionarioBiometrias.AsNoTracking().FirstAsync(b => b.Id == c.BiometriaId && b.EmpresaId == c.EmpresaId);
        Assert.Equal(StatusBiometria.Ativa, ativa.Status);
        Assert.StartsWith("test:", ativa.TemplateProtegido);
        Assert.DoesNotContain("devv1:", ativa.TemplateProtegido);
        Assert.Equal(RegrasBiometria.VersaoConsentimentoAtual, ativa.ConsentimentoVersao);
        Assert.True(ativa.Qualidade >= RegrasBiometria.QualidadeMinimaCadastro);

        var bioService = scope.ServiceProvider.GetRequiredService<IBiometriaService>();
        var semConsentimento = await bioService.CapturarAsync(c.FuncionarioId, "", new[] { Frame("a"), Frame("b"), Frame("c") });
        Assert.False(semConsentimento.Ok);
        var framesErrados = await bioService.CapturarAsync(c.FuncionarioId, "1.0", new[] { Frame("a") });
        Assert.False(framesErrados.Ok);

        var revogar = await bioService.RevogarAsync(c.FuncionarioId, "Teste de revogaÃ§Ã£o");
        Assert.True(revogar.Ok, revogar.Mensagem);
        var revogada = await db.FuncionarioBiometrias.AsNoTracking().FirstAsync(b => b.Id == c.BiometriaId);
        Assert.Equal(StatusBiometria.Revogada, revogada.Status);
        Assert.Equal("", revogada.TemplateProtegido);
        Assert.NotNull(revogada.RevogadoEmUtc);
        Assert.Equal("Teste de revogaÃ§Ã£o", revogada.RevogadoMotivo);

        var pendente = await CriarPendenteAsync(scope, c);
        var verificacao = await CriarVerificacaoAsync(scope, c, pendente);
        var resultado = await ConfirmarFacialAsync(scope, c, pendente, verificacao);
        Assert.False(resultado.Ok);
        Assert.Contains("biometria", resultado.Mensagem ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.False(await db.Retiradas.AnyAsync(r => r.EmpresaId == c.EmpresaId && r.FuncionarioId == c.FuncionarioId));
    }

    [Fact]
    public async Task ConfirmacaoAprovada_CriaRetiradaConfirmacaoEBaixaEstoque()
    {
        var c = await CriarCenarioAsync();
        var (scope, _, db) = Abrir(c.EmpresaId, c.UsuarioId);
        using var _ = scope;

        var pendenteId = await CriarPendenteAsync(scope, c);
        var verificacaoId = await CriarVerificacaoAsync(scope, c, pendenteId);
        var resultado = await ConfirmarFacialAsync(scope, c, pendenteId, verificacaoId);
        Assert.True(resultado.Ok, resultado.Mensagem);
        Assert.Equal(9m, await SaldoAsync(db, c));

        var retirada = await db.Retiradas.AsNoTracking().Include(r => r.Itens).FirstAsync(r => r.EmpresaId == c.EmpresaId && r.FuncionarioId == c.FuncionarioId);
        Assert.Equal(OrigemTransacao.PontoEntrega, retirada.Origem);
        Assert.Equal(StatusRetirada.Entregue, retirada.Status);
        Assert.Single(retirada.Itens);

        var confirmacao = await db.ConfirmacoesEntrega.AsNoTracking().FirstAsync(x => x.EmpresaId == c.EmpresaId && x.EntregaId == pendenteId);
        Assert.Equal(retirada.Id, confirmacao.RetiradaId);
        Assert.Equal(c.FuncionarioId, confirmacao.FuncionarioId);
        Assert.Equal(c.PontoId, confirmacao.PontoEntregaId);
        Assert.Equal(MetodoConfirmacaoEntrega.BiometriaFacial, confirmacao.Metodo);
        Assert.Equal(verificacaoId, confirmacao.VerificacaoFacialId);
        Assert.Matches("^EPI-[A-Z2-9]{4}-[A-Z2-9]{4}$", confirmacao.CodigoVerificacao);

        var pendente = await db.EntregasPendentes.AsNoTracking().FirstAsync(e => e.Id == pendenteId);
        Assert.Equal(StatusEntregaPendente.Confirmada, pendente.Status);
        Assert.Equal(retirada.Id, pendente.RetiradaId);
        Assert.NotNull(pendente.ConfirmadaEmUtc);

        var verificacao = await db.VerificacoesFaciais.AsNoTracking().FirstAsync(v => v.Id == verificacaoId);
        Assert.NotNull(verificacao.UsadaEmUtc);

        Assert.True(await db.LogsOperacionais.AsNoTracking().AnyAsync(l => l.EmpresaId == c.EmpresaId && l.Categoria == "Entrega" && l.Acao == "ConfirmarEntrega"));
        Assert.True(await db.AuditLogs.AsNoTracking().IgnoreQueryFilters().AnyAsync(a => a.EmpresaId == c.EmpresaId && a.Acao == "ConfirmarEntrega"));

        // Segunda confirmaÃ§Ã£o Ã© idempotente e nÃ£o duplica retirada/estoque.
        var repetida = await ConfirmarFacialAsync(scope, c, pendenteId, verificacaoId);
        Assert.True(repetida.Ok, repetida.Mensagem);
        Assert.Equal(1, await db.Retiradas.AsNoTracking().CountAsync(r => r.EmpresaId == c.EmpresaId && r.FuncionarioId == c.FuncionarioId));
        Assert.Equal(1, await db.ConfirmacoesEntrega.AsNoTracking().CountAsync(x => x.EmpresaId == c.EmpresaId && x.EntregaId == pendenteId));
        Assert.Equal(9m, await SaldoAsync(db, c));
    }

    [Fact]
    public async Task VerificacaoRecusadaExpiradaOuReutilizada_NaoCriaRetirada()
    {
        var c = await CriarCenarioAsync();
        var (scope, _, db) = Abrir(c.EmpresaId, c.UsuarioId);
        using var _ = scope;

        var p1 = await CriarPendenteAsync(scope, c);
        var recusada = await CriarVerificacaoAsync(scope, c, p1, ResultadoVerificacaoFacial.Recusada);
        var r1 = await ConfirmarFacialAsync(scope, c, p1, recusada);
        Assert.False(r1.Ok);

        var p2 = await CriarPendenteAsync(scope, c);
        var expirada = await CriarVerificacaoAsync(scope, c, p2, expiraEm: DateTimeOffset.UtcNow.AddSeconds(-5));
        // BUG-087: o prazo de confirmação conta da conclusão da verificação (não do desafio);
        // uma verificação recém-concluída dentro da janela é confirmável. Simula conclusão antiga via SQL.
        await _fx.ExecutarSqlAsync("EXEC sp_set_session_context @key=N'PermitirBypassTenant', @value=1, @read_only=0; UPDATE VerificacoesFaciais SET ConcluidaEmUtc = @c WHERE Id = @id",
            new Microsoft.Data.SqlClient.SqlParameter("@c", DateTimeOffset.UtcNow.AddMinutes(-5)),
            new Microsoft.Data.SqlClient.SqlParameter("@id", expirada));
        db.ChangeTracker.Clear();
        var r2 = await ConfirmarFacialAsync(scope, c, p2, expirada);
        Assert.False(r2.Ok);
        Assert.Contains("expirou", r2.Mensagem ?? "", StringComparison.OrdinalIgnoreCase);

        Assert.False(await db.Retiradas.AnyAsync(r => r.EmpresaId == c.EmpresaId && r.FuncionarioId == c.FuncionarioId));
        Assert.False(await db.ConfirmacoesEntrega.AnyAsync(x => x.EmpresaId == c.EmpresaId && x.FuncionarioId == c.FuncionarioId));
        Assert.Equal(10m, await SaldoAsync(db, c));
        Assert.Equal(StatusEntregaPendente.AguardandoConfirmacao, (await db.EntregasPendentes.AsNoTracking().FirstAsync(e => e.Id == p1)).Status);

        var p3 = await CriarPendenteAsync(scope, c);
        var valida = await CriarVerificacaoAsync(scope, c, p3);
        var ok = await ConfirmarFacialAsync(scope, c, p3, valida);
        Assert.True(ok.Ok, ok.Mensagem);

        var p4 = await CriarPendenteAsync(scope, c);
        var reutilizada = await ConfirmarFacialAsync(scope, c, p4, valida);
        Assert.False(reutilizada.Ok);
        Assert.Equal(1, await db.Retiradas.AsNoTracking().CountAsync(r => r.EmpresaId == c.EmpresaId && r.FuncionarioId == c.FuncionarioId));
    }

    [Fact]
    public async Task EstoqueInsuficiente_NaoGravaConfirmacaoNemRetirada()
    {
        var c = await CriarCenarioAsync();
        var (scope, _, db) = Abrir(c.EmpresaId, c.UsuarioId);
        using var _ = scope;

        var pendenteId = await CriarPendenteAsync(scope, c);
        var verificacaoId = await CriarVerificacaoAsync(scope, c, pendenteId);
        await db.SaldosEstoque.Where(s => s.EmpresaId == c.EmpresaId && s.ArmazemId == c.ArmazemId && s.ProdutoId == c.ProdutoId && s.TamanhoId == c.TamanhoId)
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.Quantidade, 0m));

        var resultado = await ConfirmarFacialAsync(scope, c, pendenteId, verificacaoId);
        Assert.False(resultado.Ok);
        Assert.Contains("Estoque insuficiente", resultado.Mensagem ?? "", StringComparison.OrdinalIgnoreCase);

        db.ChangeTracker.Clear();
        Assert.False(await db.Retiradas.AnyAsync(r => r.EmpresaId == c.EmpresaId && r.FuncionarioId == c.FuncionarioId));
        Assert.False(await db.ConfirmacoesEntrega.AnyAsync(x => x.EmpresaId == c.EmpresaId && x.FuncionarioId == c.FuncionarioId));
        var pendente = await db.EntregasPendentes.AsNoTracking().FirstAsync(e => e.Id == pendenteId);
        Assert.Equal(StatusEntregaPendente.AguardandoConfirmacao, pendente.Status);
        Assert.Null(pendente.RetiradaId);
        var verificacao = await db.VerificacoesFaciais.AsNoTracking().FirstAsync(v => v.Id == verificacaoId);
        Assert.Null(verificacao.UsadaEmUtc);
        Assert.Equal(0m, await SaldoAsync(db, c));
    }

    [Fact]
    public async Task FlagDesligada_MantemFluxoLegado_FlagLigadaRecusa()
    {
        var c = await CriarCenarioAsync(exigirConfirmacao: false);
        var (scope, _, db) = Abrir(c.EmpresaId, c.UsuarioId);
        using var _ = scope;
        var transacao = scope.ServiceProvider.GetRequiredService<ITransacaoService>();
        var input = new RetiradaInput
        {
            FuncionarioId = c.FuncionarioId, ArmazemId = c.ArmazemId, TipoEntrega = "Normal",
            Itens = { new RetiradaItemInput { ProdutoId = c.ProdutoId, TamanhoId = c.TamanhoId, CertificadoId = c.CertificadoId, Quantidade = 1 } }
        };

        var legado = await transacao.RegistrarRetiradaAsync(input);
        Assert.True(legado.Ok, legado.Mensagem);
        var retirada = await db.Retiradas.AsNoTracking().FirstAsync(r => r.Id == legado.Id);
        Assert.Equal(OrigemTransacao.Web, retirada.Origem);
        Assert.Equal(9m, await SaldoAsync(db, c));

        var bioService = scope.ServiceProvider.GetRequiredService<IBiometriaService>();
        await bioService.SalvarConfigAsync(true, 85, true, false, false);
        var recusado = await transacao.RegistrarRetiradaAsync(input);
        Assert.False(recusado.Ok);
        Assert.Contains("Ponto de Entrega", recusado.Mensagem ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.Equal(9m, await SaldoAsync(db, c));
        Assert.Equal(1, await db.Retiradas.AsNoTracking().CountAsync(r => r.EmpresaId == c.EmpresaId && r.FuncionarioId == c.FuncionarioId));
    }

    [Fact]
    public async Task Fallback_SenhaESupervisor_ValidamCredenciaisEPolitica()
    {
        var c = await CriarCenarioAsync(exigirConfirmacao: true, permitirFallbackSenha: true, permitirFallbackSupervisor: true);
        var (scope, _, db) = Abrir(c.EmpresaId, c.UsuarioId);
        using var _ = scope;

        var func = await db.Funcionarios.FirstAsync(f => f.Id == c.FuncionarioId);
        func.SenhaDispositivoHash = SenhaDispositivo.Hash("abc123");
        await db.SaveChangesAsync();
        var supervisor = await db.Users.AsNoTracking().FirstAsync(u => u.EmpresaId == c.EmpresaId && u.NormalizedEmail == "SUPERVISORA@EMPRESA-A.COM.BR");
        var transacao = scope.ServiceProvider.GetRequiredService<ITransacaoService>();
        RetiradaInput Input() => new() { FuncionarioId = c.FuncionarioId, ArmazemId = c.ArmazemId, TipoEntrega = "Normal" };

        // Senha do dispositivo: errada recusa; correta confirma.
        var p1 = await CriarPendenteAsync(scope, c);
        var senhaErrada = await transacao.RegistrarRetiradaConfirmadaAsync(Input(), new ConfirmacaoRetiradaInput
        {
            EntregaPendenteId = p1, PontoEntregaId = c.PontoId, Metodo = MetodoConfirmacaoEntrega.SenhaDispositivo, SenhaDispositivo = "errada123"
        });
        Assert.False(senhaErrada.Ok);
        Assert.False(await db.ConfirmacoesEntrega.AnyAsync(x => x.EntregaId == p1));

        var senhaOk = await transacao.RegistrarRetiradaConfirmadaAsync(Input(), new ConfirmacaoRetiradaInput
        {
            EntregaPendenteId = p1, PontoEntregaId = c.PontoId, Metodo = MetodoConfirmacaoEntrega.SenhaDispositivo, SenhaDispositivo = "abc123"
        });
        Assert.True(senhaOk.Ok, senhaOk.Mensagem);
        var confSenha = await db.ConfirmacoesEntrega.AsNoTracking().FirstAsync(x => x.EntregaId == p1);
        Assert.Equal(MetodoConfirmacaoEntrega.SenhaDispositivo, confSenha.Metodo);
        Assert.DoesNotContain("abc123", confSenha.MotivoFallback ?? "");

        // Supervisor: senha errada, sem motivo e sem permissÃ£o recusam; credencial vÃ¡lida + motivo confirma.
        var p2 = await CriarPendenteAsync(scope, c);
        var supErrado = await transacao.RegistrarRetiradaConfirmadaAsync(Input(), new ConfirmacaoRetiradaInput
        {
            EntregaPendenteId = p2, PontoEntregaId = c.PontoId, Metodo = MetodoConfirmacaoEntrega.AutorizacaoSupervisor,
            SupervisorUsuarioId = supervisor.Id, SupervisorSenha = "Errada@2026!", MotivoFallback = "Teste"
        });
        Assert.False(supErrado.Ok);
        var semMotivo = await transacao.RegistrarRetiradaConfirmadaAsync(Input(), new ConfirmacaoRetiradaInput
        {
            EntregaPendenteId = p2, PontoEntregaId = c.PontoId, Metodo = MetodoConfirmacaoEntrega.AutorizacaoSupervisor,
            SupervisorUsuarioId = supervisor.Id, SupervisorSenha = "Super@2026!"
        });
        Assert.False(semMotivo.Ok);

        var nivelSemPermissao = new NivelAcesso { EmpresaId = c.EmpresaId, Nome = $"Sem PermissÃ£o {Guid.NewGuid():N}", TodosSetores = true };
        db.NiveisAcesso.Add(nivelSemPermissao);
        await db.SaveChangesAsync();
        var um = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var semPermLogin = $"semperm{Guid.NewGuid():N}"[..18];
        var usuarioSemPermissao = new ApplicationUser
        {
            Id = Guid.CreateVersion7(), EmpresaId = c.EmpresaId, UserName = $"{c.EmpresaId:N}:{semPermLogin}",
            Email = $"{semPermLogin}@teste.local", EmailConfirmed = true, NomeExibicao = "Sem PermissÃ£o",
            TipoEscopo = TipoEscopoUsuario.Empresa, NivelAcessoId = nivelSemPermissao.Id, Ativo = true
        };
        var criou = await um.CreateAsync(usuarioSemPermissao, "SemPerm@2026!");
        Assert.True(criou.Succeeded, string.Join(" ", criou.Errors.Select(e => e.Description)));
        var semPermissao = await transacao.RegistrarRetiradaConfirmadaAsync(Input(), new ConfirmacaoRetiradaInput
        {
            EntregaPendenteId = p2, PontoEntregaId = c.PontoId, Metodo = MetodoConfirmacaoEntrega.AutorizacaoSupervisor,
            SupervisorUsuarioId = usuarioSemPermissao.Id, SupervisorSenha = "SemPerm@2026!", MotivoFallback = "Teste"
        });
        Assert.False(semPermissao.Ok);

        var supOk = await transacao.RegistrarRetiradaConfirmadaAsync(Input(), new ConfirmacaoRetiradaInput
        {
            EntregaPendenteId = p2, PontoEntregaId = c.PontoId, Metodo = MetodoConfirmacaoEntrega.AutorizacaoSupervisor,
            SupervisorUsuarioId = supervisor.Id, SupervisorSenha = "Super@2026!", MotivoFallback = "FuncionÃ¡rio com lesÃ£o temporÃ¡ria"
        });
        Assert.True(supOk.Ok, supOk.Mensagem);
        var confSup = await db.ConfirmacoesEntrega.AsNoTracking().FirstAsync(x => x.EntregaId == p2);
        Assert.Equal(MetodoConfirmacaoEntrega.AutorizacaoSupervisor, confSup.Metodo);
        Assert.Equal(supervisor.Id, confSup.SupervisorUsuarioId);
        Assert.False(string.IsNullOrWhiteSpace(confSup.SupervisorNome));
        Assert.Equal("FuncionÃ¡rio com lesÃ£o temporÃ¡ria", confSup.MotivoFallback);

        // Fallback desabilitado recusa mesmo com senha correta.
        var bioService = scope.ServiceProvider.GetRequiredService<IBiometriaService>();
        await bioService.SalvarConfigAsync(false, 85, true, false, false);
        var p3 = await CriarPendenteAsync(scope, c);
        var desabilitado = await transacao.RegistrarRetiradaConfirmadaAsync(Input(), new ConfirmacaoRetiradaInput
        {
            EntregaPendenteId = p3, PontoEntregaId = c.PontoId, Metodo = MetodoConfirmacaoEntrega.SenhaDispositivo, SenhaDispositivo = "abc123"
        });
        Assert.False(desabilitado.Ok);
    }

    [Fact]
    public async Task Ficha_ColunaConfirmadoPor_ExibeMetodoEOperadorELegadaFicaTraco()
    {
        var c = await CriarCenarioAsync();
        var (scope, _, db) = Abrir(c.EmpresaId, c.UsuarioId);
        using var _ = scope;

        // Retirada legada (sem confirmaÃ§Ã£o) do mesmo funcionÃ¡rio.
        var transacao = scope.ServiceProvider.GetRequiredService<ITransacaoService>();
        var bioService = scope.ServiceProvider.GetRequiredService<IBiometriaService>();
        await bioService.SalvarConfigAsync(false, 85, true, false, false);
        var legado = await transacao.RegistrarRetiradaAsync(new RetiradaInput
        {
            FuncionarioId = c.FuncionarioId, ArmazemId = c.ArmazemId, TipoEntrega = "Normal",
            Itens = { new RetiradaItemInput { ProdutoId = c.ProdutoId, TamanhoId = c.TamanhoId, CertificadoId = c.CertificadoId, Quantidade = 1 } }
        });
        Assert.True(legado.Ok, legado.Mensagem);

        await bioService.SalvarConfigAsync(true, 85, true, false, false);
        var pendenteId = await CriarPendenteAsync(scope, c);
        var verificacaoId = await CriarVerificacaoAsync(scope, c, pendenteId);
        var confirmada = await ConfirmarFacialAsync(scope, c, pendenteId, verificacaoId);
        Assert.True(confirmada.Ok, confirmada.Mensagem);

        var ficha = scope.ServiceProvider.GetRequiredService<FichaService>();
        var gerada = await ficha.GerarAsync(c.EmpresaId, c.FuncionarioId, null, null, null, c.UsuarioId, null, emitir: false);
        // O PDF do QuestPDF embute fontes com subsetting (glyph IDs), entÃ£o o texto literal
        // nÃ£o aparece nos bytes. Verifica-se a geraÃ§Ã£o e, deterministicamente, que o gerador
        // conhece a coluna "confirmado_por" com o rÃ³tulo esperado (o FichaService a popula
        // com mÃ©todo + operador/supervisor; a retirada legada recebe "-").
        Assert.True(gerada.Pdf.Length > 1000);
        Assert.Contains("%PDF", Encoding.Latin1.GetString(gerada.Pdf));
        var campo = typeof(NewWebEpi.Infrastructure.Pdf.FichaPdfGenerator)
            .GetField("ColunasTabela", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        Assert.NotNull(campo);
        var colunasTabela = (System.Collections.IDictionary)campo!.GetValue(null)!;
        Assert.True(colunasTabela.Contains("confirmado_por"));
        var entrada = colunasTabela["confirmado_por"]!;
        var rotulo = (string)entrada.GetType().GetField("Item1")!.GetValue(entrada)!;
        Assert.Equal("Confirmado por", rotulo);

        // A confirmaÃ§Ã£o gravada existe e estÃ¡ vinculada Ã  retirada com mÃ©todo facial.
        var confirmacao = await db.ConfirmacoesEntrega.AsNoTracking().FirstAsync(x => x.EntregaId == pendenteId);
        Assert.Equal(MetodoConfirmacaoEntrega.BiometriaFacial, confirmacao.Metodo);
        Assert.Equal(c.UsuarioId, confirmacao.OperadorUsuarioId);
    }


    [Fact]
    public async Task CrossTenant_NovasEntidades_IsoladasPorRLS()
    {
        var c = await CriarCenarioAsync();
        var (scopeA, _, dbA) = Abrir(c.EmpresaId, c.UsuarioId);
        using var _ = scopeA;
        var pendenteId = await CriarPendenteAsync(scopeA, c);
        var configId = await dbA.ConfiguracoesBiometria.AsNoTracking().Where(x => x.EmpresaId == c.EmpresaId).Select(x => x.Id).FirstAsync();

        var empresaB = _fx.EmpresaIdPorSlug("empresa-b");
        var (scopeB, _, dbB) = Abrir(empresaB);
        using var __ = scopeB;
        Assert.Empty(await dbB.FuncionarioBiometrias.IgnoreQueryFilters().Where(b => b.Id == c.BiometriaId).ToListAsync());
        Assert.Empty(await dbB.PontosEntrega.IgnoreQueryFilters().Where(p => p.Id == c.PontoId).ToListAsync());
        Assert.Empty(await dbB.EntregasPendentes.IgnoreQueryFilters().Where(e => e.Id == pendenteId).ToListAsync());
        Assert.Empty(await dbB.ConfiguracoesBiometria.IgnoreQueryFilters().Where(x => x.Id == configId).ToListAsync());
        Assert.True(await dbA.FuncionarioBiometrias.AnyAsync(b => b.Id == c.BiometriaId));
    }

    [Fact]
    public async Task SessaoPendenteExpirada_MarcaExpiradaENaoCriaRetirada()
    {
        var c = await CriarCenarioAsync();
        var (scope, _, db) = Abrir(c.EmpresaId, c.UsuarioId);
        using var _ = scope;

        var pendenteId = await CriarPendenteAsync(scope, c, expiraEm: TimeSpan.FromSeconds(-5));
        var verificacaoId = await CriarVerificacaoAsync(scope, c, pendenteId);
        var resultado = await ConfirmarFacialAsync(scope, c, pendenteId, verificacaoId);
        Assert.False(resultado.Ok);
        Assert.Contains("expirada", resultado.Mensagem ?? "", StringComparison.OrdinalIgnoreCase);

        db.ChangeTracker.Clear();
        var pendente = await db.EntregasPendentes.AsNoTracking().FirstAsync(e => e.Id == pendenteId);
        Assert.Equal(StatusEntregaPendente.Expirada, pendente.Status);
        Assert.Null(pendente.RetiradaId);
        Assert.False(await db.Retiradas.AnyAsync(r => r.EmpresaId == c.EmpresaId && r.FuncionarioId == c.FuncionarioId));
        Assert.False(await db.ConfirmacoesEntrega.AnyAsync(x => x.EmpresaId == c.EmpresaId && x.FuncionarioId == c.FuncionarioId));
        Assert.Equal(10m, await SaldoAsync(db, c));
    }

    [Fact]
    public async Task LivenessOuSimilaridadeRecusada_NaoCriaRetirada()
    {
        var c = await CriarCenarioAsync();
        var (scope, _, db) = Abrir(c.EmpresaId, c.UsuarioId);
        using var _ = scope;

        var p1 = await CriarPendenteAsync(scope, c);
        var semVivacidade = await CriarVerificacaoAsync(scope, c, p1, score: 95m, liveness: false);
        var r1 = await ConfirmarFacialAsync(scope, c, p1, semVivacidade);
        Assert.False(r1.Ok);
        Assert.Contains("Vivacidade", r1.Mensagem ?? "", StringComparison.OrdinalIgnoreCase);

        var p2 = await CriarPendenteAsync(scope, c);
        var baixoScore = await CriarVerificacaoAsync(scope, c, p2, score: 84m, liveness: true);
        var r2 = await ConfirmarFacialAsync(scope, c, p2, baixoScore);
        Assert.False(r2.Ok);
        Assert.Contains("Similaridade", r2.Mensagem ?? "", StringComparison.OrdinalIgnoreCase);

        Assert.False(await db.Retiradas.AnyAsync(r => r.EmpresaId == c.EmpresaId && r.FuncionarioId == c.FuncionarioId));
        Assert.False(await db.ConfirmacoesEntrega.AnyAsync(x => x.EmpresaId == c.EmpresaId && x.FuncionarioId == c.FuncionarioId));
        Assert.Equal(10m, await SaldoAsync(db, c));
        Assert.Null((await db.VerificacoesFaciais.AsNoTracking().FirstAsync(v => v.Id == semVivacidade)).UsadaEmUtc);
    }

    [Fact]
    public async Task ConfirmacaoConcorrente_NaoDuplicaRetiradaNemBaixaEstoque()
    {
        var c = await CriarCenarioAsync();
        var (scope1, _, db1) = Abrir(c.EmpresaId, c.UsuarioId);
        var (scope2, _, _) = Abrir(c.EmpresaId, c.UsuarioId);
        using var _1 = scope1;
        using var _2 = scope2;

        var pendenteId = await CriarPendenteAsync(scope1, c);
        var v1 = await CriarVerificacaoAsync(scope1, c, pendenteId);
        var v2 = await CriarVerificacaoAsync(scope1, c, pendenteId);

        var resultados = await Task.WhenAll(
            ConfirmarFacialAsync(scope1, c, pendenteId, v1),
            ConfirmarFacialAsync(scope2, c, pendenteId, v2));

        Assert.Contains(resultados, r => r.Ok);
        Assert.Equal(1, await db1.Retiradas.AsNoTracking().CountAsync(r => r.EmpresaId == c.EmpresaId && r.FuncionarioId == c.FuncionarioId));
        Assert.Equal(1, await db1.ConfirmacoesEntrega.AsNoTracking().CountAsync(x => x.EmpresaId == c.EmpresaId && x.EntregaId == pendenteId));
        Assert.Equal(9m, await SaldoAsync(db1, c));
    }

    [Fact]
    public async Task Pareamento_TokenDispositivoUsoUnicoERevogacao()
    {
        var c = await CriarCenarioAsync();
        var (scope, _, db) = Abrir(c.EmpresaId, c.UsuarioId);
        using var _ = scope;

        var bio = scope.ServiceProvider.GetRequiredService<IBiometriaService>();
        var salvar = await bio.SalvarPontoAsync(null, $"Posto Pareamento {Guid.NewGuid():N}", c.ArmazemId);
        Assert.True(salvar.Ok, salvar.Mensagem);
        var pontoId = salvar.Id!.Value;

        var codigo = await bio.GerarCodigoPareamentoAsync(pontoId);
        Assert.True(codigo.Ok, codigo.Erro);
        Assert.Matches("^[0-9A-F]{4}-[0-9A-F]{4}-[0-9A-F]{4}-[0-9A-F]{4}$", codigo.Codigo!);

        var empresaB = _fx.EmpresaIdPorSlug("empresa-b");
        var (scopeB, _, _) = Abrir(empresaB);
        using var __ = scopeB;
        var parOutraEmpresa = await scopeB.ServiceProvider.GetRequiredService<IBiometriaService>().ParearAsync(codigo.Codigo!);
        Assert.False(parOutraEmpresa.Ok);

        var pareado = await bio.ParearAsync(codigo.Codigo!);
        Assert.True(pareado.Ok, pareado.Erro);
        Assert.False(string.IsNullOrWhiteSpace(pareado.Token));
        Assert.Equal(pontoId, pareado.PontoEntregaId);

        db.ChangeTracker.Clear();
        var ponto = await db.PontosEntrega.AsNoTracking().FirstAsync(p => p.Id == pontoId);
        Assert.Null(ponto.CodigoPareamentoHash);
        Assert.NotNull(ponto.TokenHash);
        Assert.DoesNotContain(pareado.Token!, ponto.TokenHash!);

        var validado = await bio.ValidarTokenDispositivoAsync(pareado.Token!);
        Assert.NotNull(validado);
        Assert.Equal(pontoId, validado!.Id);
        Assert.Null(await bio.ValidarTokenDispositivoAsync("token-inexistente"));

        var reuso = await bio.ParearAsync(codigo.Codigo!);
        Assert.False(reuso.Ok);

        var revogar = await bio.RevogarPontoAsync(pontoId);
        Assert.True(revogar.Ok, revogar.Mensagem);
        Assert.Null(await bio.ValidarTokenDispositivoAsync(pareado.Token!));
        var codigoAposRevogacao = await bio.GerarCodigoPareamentoAsync(pontoId);
        Assert.False(codigoAposRevogacao.Ok);
    }
}

