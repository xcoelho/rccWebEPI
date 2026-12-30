using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using NewWebEpi.Application;
using NewWebEpi.Domain;
using NewWebEpi.Infrastructure.Persistence;
using NewWebEpi.Infrastructure.Services;
using NewWebEpi.Web.Infrastructure;
using NewWebEpi.Web.Models;
using NewWebEpi.Web.Services;

namespace NewWebEpi.Web.Controllers;

[Route("entrega")]
[ServiceFilter(typeof(PontoEntregaDeviceFilter))]
public class PontoEntregaController : BaseController
{
    private readonly IBiometriaService _biometria;
    private readonly ITransacaoService _transacao;
    private readonly IFaceBiometriaService _face;
    private readonly IBiometriaTemplateProtector _protector;
    private readonly RetiradaPreparoService _preparo;
    private readonly IWebHostEnvironment _env;

    public PontoEntregaController(AppDbContext db, ITenantContext tenant, ICurrentUser user, IDateTimeProvider dt, IAuditService audit,
        PermissionService perm, IConfiguration cfg, IBiometriaService biometria, ITransacaoService transacao,
        IFaceBiometriaService face, IBiometriaTemplateProtector protector, RetiradaPreparoService preparo, IWebHostEnvironment env)
        : base(db, tenant, user, dt, audit, perm, cfg)
    {
        _biometria = biometria; _transacao = transacao; _face = face; _protector = protector; _preparo = preparo; _env = env;
    }

    private PontoEntrega? PontoAtual => HttpContext.Items["PontoEntrega"] as PontoEntrega;

    private IActionResult JsonErro(int status, string erro, string mensagem)
    {
        Response.StatusCode = status;
        return Json(new { ok = false, erro, mensagem });
    }

    private async Task<EntregaPendente?> CarregarPendenteAsync(Guid id, CancellationToken ct)
    {
        var ponto = PontoAtual;
        if (ponto == null) return null;
        var q = Db.EntregasPendentes.AsNoTracking()
            .Include(e => e.Funcionario).ThenInclude(f => f!.Setor)
            .Include(e => e.Funcionario).ThenInclude(f => f!.Grupo)
            .Include(e => e.Armazem)
            .Include(e => e.Itens).ThenInclude(i => i.Produto)
            .Include(e => e.Itens).ThenInclude(i => i.Tamanho)
            .Include(e => e.Itens).ThenInclude(i => i.Certificado)
            .Where(e => e.Id == id && e.EmpresaId == EmpresaId && e.PontoEntregaId == ponto.Id);
        // BUG-134: a restrição de setores do nível vale também na conferência/confirmação/comprovante.
        if (Tenant.SetoresPermitidos is { } permitidos)
            q = q.Where(e => e.Funcionario != null && e.Funcionario.SetorId != null && permitidos.Contains(e.Funcionario.SetorId.Value));
        return await q.FirstOrDefaultAsync(ct);
    }

    // BUG-063: grava a tentativa recusada como Retirada Falha (fonte real do alerta ErroRetirada).
    private async Task RegistrarFalhaConfirmacaoAsync(EntregaPendente entrega, string motivo, CancellationToken ct)
    {
        try
        {
            var agora = Dt.UtcNow;
            var falha = new Retirada
            {
                EmpresaId = EmpresaId, FuncionarioId = entrega.FuncionarioId, ArmazemId = entrega.ArmazemId,
                Status = StatusRetirada.Cancelada, TipoEntrega = "Normal", StatusAprovacao = "Recusada",
                Origem = OrigemTransacao.PontoEntrega, StatusEntrega = StatusEntrega.Falha, DataEntrega = agora,
                Observacao = motivo, UsuarioRegistroId = UserAtual.Id, CriadoEmUtc = agora
            };
            foreach (var item in entrega.Itens)
            {
                falha.Itens.Add(new RetiradaItem
                {
                    EmpresaId = EmpresaId, RetiradaId = falha.Id, ProdutoId = item.ProdutoId, TamanhoId = item.TamanhoId,
                    CertificadoId = item.CertificadoId, Quantidade = item.Quantidade, TotalUnidades = item.Quantidade,
                    TamanhoAutorizado = item.TamanhoAutorizado, AutorizadoPor = item.AutorizadoPor, MotivoAutorizacao = item.MotivoAutorizacao
                });
            }
            Db.Retiradas.Add(falha);
            await Db.SaveChangesAsync(ct);
        }
        catch { /* registro da falha não deve mascarar o erro original */ }
    }

    private async Task MarcarExpiradaAsync(Guid id, CancellationToken ct)
    {
        var e = await Db.EntregasPendentes.FirstOrDefaultAsync(x => x.Id == id && x.EmpresaId == EmpresaId, ct);
        if (e != null && e.Status == StatusEntregaPendente.AguardandoConfirmacao)
        {
            e.Status = StatusEntregaPendente.Expirada;
            await Db.SaveChangesAsync(ct);
        }
    }

    // ---------- Pareamento do tablet ----------
    [AllowAnonymous]
    [HttpGet("parear")]
    public IActionResult Parear() => View(new ParearVm());

    [AllowAnonymous]
    [HttpPost("parear")]
    [EnableRateLimiting("login")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Parear(string codigo, CancellationToken ct)
    {
        var resultado = await _biometria.ParearAsync(codigo ?? "", ct);
        if (!resultado.Ok)
        {
            Response.StatusCode = 400;
            return View(new ParearVm { Erro = resultado.Erro ?? "Código inválido ou expirado." });
        }
        Response.Cookies.Append(PontoEntregaDeviceFilter.CookieName, resultado.Token!, new CookieOptions
        {
            HttpOnly = true,
            Secure = !_env.IsDevelopment(),
            SameSite = SameSiteMode.Strict,
            IsEssential = true,
            Expires = DateTimeOffset.UtcNow.AddDays(180)
        });
        if (UserAtual.IsAuthenticated) return Redirect("/entrega");
        return Redirect("/entrar?returnUrl=" + Uri.EscapeDataString("/entrega"));
    }

    // ---------- Fila do posto ----------
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        if (!await PodeEditar("ponto_entrega")) return Negar();
        var ponto = PontoAtual!;
        var agora = Dt.UtcNow;
        var entregasQ = Db.EntregasPendentes.AsNoTracking()
            .Include(e => e.Funcionario).ThenInclude(f => f!.Setor)
            .Include(e => e.Itens).ThenInclude(i => i.Produto)
            .Include(e => e.Itens).ThenInclude(i => i.Tamanho)
            .Where(e => e.EmpresaId == EmpresaId && e.PontoEntregaId == ponto.Id
                && e.Status == StatusEntregaPendente.AguardandoConfirmacao && e.ExpiraEmUtc > agora);
        // BUG-134: fila do posto respeita os setores permitidos do nível de acesso.
        if (Tenant.SetoresPermitidos is { } permitidosFila)
            entregasQ = entregasQ.Where(e => e.Funcionario != null && e.Funcionario.SetorId != null && permitidosFila.Contains(e.Funcionario.SetorId.Value));
        var entregas = await entregasQ.OrderBy(e => e.CriadaEmUtc).ToListAsync(ct);
        var funcIds = entregas.Select(e => e.FuncionarioId).Distinct().ToList();
        var bioAtiva = (await Db.FuncionarioBiometrias.AsNoTracking()
            .Where(b => b.EmpresaId == EmpresaId && b.Status == StatusBiometria.Ativa && funcIds.Contains(b.FuncionarioId))
            .Select(b => b.FuncionarioId).ToListAsync(ct)).ToHashSet();
        var config = await _biometria.ObterConfigAsync(EmpresaId, ct);
        ViewBag.PageTitle = "Entregas pendentes";
        ViewBag.PageSub = ponto.Nome;
        return View(new PontoEntregaFilaVm { Entregas = entregas, BiometriaAtiva = bioAtiva, HttpsOk = Request.IsHttps, ExigirConfirmacao = config.ExigirConfirmacao });
    }

    // ---------- Preparar entrega ----------
    [HttpGet("preparar")]
    public async Task<IActionResult> Preparar(Guid? funcionarioId, CancellationToken ct)
    {
        if (!await PodeEditar("ponto_entrega")) return Negar();
        var ponto = PontoAtual!;
        var resultado = await _preparo.PrepararAsync(funcionarioId, ponto.ArmazemId, ct);
        var vm = resultado.ParaVm();
        var armazem = vm.Armazens.FirstOrDefault(a => a.Id == ponto.ArmazemId);
        vm.Armazens = armazem != null ? new() { armazem } : new();
        vm.ArmazemId = ponto.ArmazemId;
        ViewBag.PontoNome = ponto.Nome;
        ViewBag.ArmazemNome = armazem?.Nome ?? "Armazém do posto";
        ViewBag.PageTitle = "Preparar entrega";
        return View(vm);
    }

    [HttpPost("preparar")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Preparar(Guid funcionarioId, string? observacao, IFormCollection form, CancellationToken ct)
    {
        if (!await PodeEditar("ponto_entrega")) return Negar();
        var ponto = PontoAtual!;
        if (!await FuncionarioNoEscopoAsync(funcionarioId, ct)) return Negar();
        var input = RetiradaFormHelper.Montar(funcionarioId, ponto.ArmazemId, observacao, form);
        if (input.Itens.Count == 0)
        {
            Erro("Selecione ao menos um item para a entrega.");
            return Redirect($"/entrega/preparar?funcionarioId={funcionarioId}");
        }
        var validacao = await _transacao.ValidarRetiradaAsync(input, ct);
        if (!validacao.Ok)
        {
            Erro(validacao.Mensagem ?? "Não foi possível preparar a entrega.");
            return Redirect($"/entrega/preparar?funcionarioId={funcionarioId}");
        }
        var minutos = Math.Clamp(Cfg.GetValue("Entrega:ExpiracaoMinutos", 15), 1, 120);
        var agora = Dt.UtcNow;
        var entrega = new EntregaPendente
        {
            EmpresaId = EmpresaId, FuncionarioId = funcionarioId, ArmazemId = ponto.ArmazemId, PontoEntregaId = ponto.Id,
            OperadorUsuarioId = UserAtual.Id ?? Guid.Empty, Status = StatusEntregaPendente.AguardandoConfirmacao,
            Observacao = input.Observacao, Origem = OrigemEntrega.Online, CriadaEmUtc = agora, ExpiraEmUtc = agora.AddMinutes(minutos)
        };
        foreach (var item in input.Itens)
        {
            entrega.Itens.Add(new EntregaPendenteItem
            {
                EmpresaId = EmpresaId, EntregaId = entrega.Id, ProdutoId = item.ProdutoId, TamanhoId = item.TamanhoId,
                CertificadoId = item.CertificadoId, Quantidade = item.Quantidade, TamanhoAutorizado = item.TamanhoAutorizado,
                // BUG-101: nome/id do supervisor AUTENTICADO na validação da preparação (o serviço já
                // substituiu AutorizadoPor pelo nome real); hora da autorização definida pelo servidor.
                AutorizadoPor = item.TamanhoAutorizado ? item.AutorizadoPor?.Trim() : null,
                MotivoAutorizacao = item.TamanhoAutorizado ? item.MotivoAutorizacao?.Trim() : null,
                SupervisorUsuarioId = item.TamanhoAutorizado ? item.SupervisorUsuarioId : null,
                SupervisorNome = item.TamanhoAutorizado ? item.AutorizadoPor?.Trim() : null,
                AutorizadoEmUtc = item.TamanhoAutorizado ? agora : null
            });
        }
        Db.EntregasPendentes.Add(entrega);
        await Db.SaveChangesAsync(ct);
        await Audit.RegistrarAsync("PrepararEntrega", "EntregaPendente", entrega.Id.ToString(),
            $"Entrega preparada no ponto {ponto.Nome} ({entrega.Itens.Count} item(ns)); expira em {minutos} minutos.",
            empresaId: EmpresaId, ct: ct);
        return Redirect($"/entrega/{entrega.Id}/confirmar");
    }

    // ---------- Conferência + câmera ----------
    [HttpGet("{id:guid}/confirmar")]
    public async Task<IActionResult> Confirmar(Guid id, CancellationToken ct)
    {
        if (!await PodeEditar("ponto_entrega")) return Negar();
        var ponto = PontoAtual!;
        var entrega = await CarregarPendenteAsync(id, ct);
        if (entrega == null) return NotFound();
        var agora = Dt.UtcNow;
        if (entrega.Status == StatusEntregaPendente.Confirmada) return Redirect($"/entrega/{id}/comprovante");
        if (entrega.Status == StatusEntregaPendente.AguardandoConfirmacao && entrega.ExpiraEmUtc <= agora)
        {
            await MarcarExpiradaAsync(id, ct);
            Erro("Sessão de entrega expirada. Prepare a entrega novamente.");
            return Redirect("/entrega");
        }
        if (entrega.Status != StatusEntregaPendente.AguardandoConfirmacao)
        {
            Erro("Esta sessão de entrega não está mais aguardando confirmação.");
            return Redirect("/entrega");
        }

        var config = await _biometria.ObterConfigAsync(EmpresaId, ct);
        var bio = await Db.FuncionarioBiometrias.AsNoTracking()
            .FirstOrDefaultAsync(b => b.EmpresaId == EmpresaId && b.FuncionarioId == entrega.FuncionarioId && b.Status == StatusBiometria.Ativa, ct);
        // BUG-087: GET não cria desafio (F5 não gera linha); criação é por POST /desafio ao iniciar a câmera.
        var vm = new ConfirmarEntregaVm
        {
            Entrega = entrega, Ponto = ponto, Config = config,
            PodeFacial = bio != null,
            ExigirVivacidade = config.ExigirVivacidade,
            PodeFallbackSenha = RegrasBiometria.PodeUsarFallbackSenha(config.PermitirFallbackSenha, entrega.Funcionario?.SenhaDispositivoHash),
            PodeFallbackSupervisor = RegrasBiometria.PodeUsarFallbackSupervisor(config.PermitirFallbackSupervisor),
            DesafioId = null, VerificacaoId = null, DesafioExpiraEmUtc = agora.AddSeconds(RegrasBiometria.ExpiracaoVerificacaoSegundos),
            FuncionarioPrimeiroNome = (entrega.Funcionario?.Nome ?? "Funcionário").Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "Funcionário"
        };
        ViewBag.PageTitle = "Confirmar entrega";
        return View(vm);
    }

    // BUG-087: cria o desafio por POST (início da captura), não no GET.
    [HttpPost("{id:guid}/desafio")]
    [EnableRateLimiting("facial")]
    public async Task<IActionResult> CriarDesafio(Guid id, CancellationToken ct)
    {
        if (!await PodeEditar("ponto_entrega")) return JsonErro(403, "sem_permissao", "Você não tem permissão para operar o Ponto de Entrega.");
        var ponto = PontoAtual!;
        var entrega = await CarregarPendenteAsync(id, ct);
        if (entrega == null) return JsonErro(404, "entrega_nao_encontrada", "Sessão de entrega não encontrada.");
        if (entrega.Status != StatusEntregaPendente.AguardandoConfirmacao) return JsonErro(400, "sessao_invalida", "Esta sessão de entrega não está mais aguardando confirmação.");
        var agora = Dt.UtcNow;
        if (entrega.ExpiraEmUtc <= agora) { await MarcarExpiradaAsync(id, ct); return JsonErro(400, "sessao_expirada", "Sessão de entrega expirada. Prepare a entrega novamente."); }
        var bio = await Db.FuncionarioBiometrias.AsNoTracking()
            .FirstOrDefaultAsync(b => b.EmpresaId == EmpresaId && b.FuncionarioId == entrega.FuncionarioId && b.Status == StatusBiometria.Ativa, ct);
        if (bio == null) return JsonErro(400, "sem_cadastro", "Biometria facial não cadastrada para este funcionário.");
        var verificacao = new VerificacaoFacial
        {
            EmpresaId = EmpresaId, EntregaId = entrega.Id, FuncionarioId = entrega.FuncionarioId, FuncionarioBiometriaId = bio.Id,
            PontoEntregaId = ponto.Id, OperadorUsuarioId = UserAtual.Id ?? entrega.OperadorUsuarioId, DesafioId = Guid.NewGuid(),
            Resultado = ResultadoVerificacaoFacial.Pendente, IniciadaEmUtc = agora,
            ExpiraEmUtc = agora.AddSeconds(RegrasBiometria.ExpiracaoVerificacaoSegundos)
        };
        Db.VerificacoesFaciais.Add(verificacao);
        await Db.SaveChangesAsync(ct);
        return Ok(new { ok = true, desafioId = verificacao.DesafioId, verificacaoId = verificacao.Id, expiraEmUtc = verificacao.ExpiraEmUtc });
    }

    public sealed class FacialRequest
    {
        public string? DesafioId { get; set; }
        public List<string>? Frames { get; set; }
    }

    [HttpPost("{id:guid}/facial")]
    [EnableRateLimiting("facial")]
    public async Task<IActionResult> Facial(Guid id, [FromBody] FacialRequest? req, CancellationToken ct)
    {
        if (!await PodeEditar("ponto_entrega")) return JsonErro(403, "sem_permissao", "Você não tem permissão para operar o Ponto de Entrega.");
        var ponto = PontoAtual!;
        var entrega = await CarregarPendenteAsync(id, ct);
        if (entrega == null) return JsonErro(404, "entrega_nao_encontrada", "Sessão de entrega não encontrada.");
        if (entrega.Status == StatusEntregaPendente.Confirmada) return JsonErro(409, "ja_confirmada", "Esta entrega já foi confirmada.");
        if (entrega.Status != StatusEntregaPendente.AguardandoConfirmacao) return JsonErro(400, "sessao_invalida", "Esta sessão de entrega não está mais aguardando confirmação.");
        var agora = Dt.UtcNow;
        if (entrega.ExpiraEmUtc <= agora)
        {
            await MarcarExpiradaAsync(id, ct);
            return JsonErro(400, "sessao_expirada", "Sessão de entrega expirada. Prepare a entrega novamente.");
        }

        var config = await _biometria.ObterConfigAsync(EmpresaId, ct);
        var maxTentativas = Math.Clamp(Cfg.GetValue("Entrega:MaxTentativasFaciais", RegrasBiometria.MaxTentativasFaciais), 1, 20);
        // BUG-087: contador por funcionário/ponto (não por sessão) e sem falhas de infra/entrada.
        var desdeTentativas = agora.AddHours(-1);
        var recentes = await Db.VerificacoesFaciais.AsNoTracking()
            .Where(v => v.EmpresaId == EmpresaId && v.FuncionarioId == entrega.FuncionarioId && v.PontoEntregaId == ponto.Id
                && v.Resultado != ResultadoVerificacaoFacial.Pendente && v.IniciadaEmUtc >= desdeTentativas)
            .Select(v => new { v.Motivo, v.Resultado }).ToListAsync(ct);
        var tentativas = recentes.Count(v => RegrasBiometria.ContaTentativaFacial(v.Motivo, v.Resultado));
        if (RegrasBiometria.TentativasExcedidas(tentativas, maxTentativas))
            return JsonErro(429, "limite_tentativas", "Limite de tentativas de reconhecimento facial atingido. Use outra forma de confirmação ou cancele a entrega.");

        // BUG-144: o fluxo exige o desafio explícito criado por POST /desafio; sem ele não se
        // cria verificação avulsa. Exceção: funcionário sem biometria (não há como criar desafio)
        // registra a tentativa e responde sem_cadastro.
        var bio = await Db.FuncionarioBiometrias.AsNoTracking()
            .FirstOrDefaultAsync(b => b.EmpresaId == EmpresaId && b.FuncionarioId == entrega.FuncionarioId && b.Status == StatusBiometria.Ativa, ct);
        if (bio == null)
        {
            var semBio = new VerificacaoFacial
            {
                EmpresaId = EmpresaId, EntregaId = id, FuncionarioId = entrega.FuncionarioId, PontoEntregaId = ponto.Id,
                OperadorUsuarioId = UserAtual.Id ?? entrega.OperadorUsuarioId, DesafioId = Guid.NewGuid(),
                Resultado = ResultadoVerificacaoFacial.Recusada, Motivo = "sem_cadastro",
                IniciadaEmUtc = agora, ConcluidaEmUtc = agora,
                ExpiraEmUtc = agora.AddSeconds(RegrasBiometria.ExpiracaoVerificacaoSegundos)
            };
            Db.VerificacoesFaciais.Add(semBio);
            await Db.SaveChangesAsync(ct);
            return Ok(new
            {
                ok = true, aprovado = false, motivo = "sem_cadastro",
                mensagem = "Biometria facial não cadastrada para este funcionário. Peça o cadastro ao administrador ou use outra forma de confirmação.",
                verificacaoId = semBio.Id, expiraEm = semBio.ExpiraEmUtc
            });
        }
        if (!Guid.TryParse(req?.DesafioId, out var desafioId))
            return JsonErro(400, "desafio_invalido", "Desafio de verificação inválido. Recarregue a tela e tente novamente.");
        var verificacao = await Db.VerificacoesFaciais.FirstOrDefaultAsync(v => v.DesafioId == desafioId && v.EmpresaId == EmpresaId && v.EntregaId == id, ct);
        if (verificacao == null) return JsonErro(400, "desafio_invalido", "Desafio de verificação inválido. Recarregue a tela e tente novamente.");
        if (verificacao.Resultado != ResultadoVerificacaoFacial.Pendente) return JsonErro(409, "desafio_utilizado", "Este desafio já foi utilizado. Inicie uma nova tentativa.");
        if (verificacao.ExpiraEmUtc <= agora)
        {
            // BUG-087: expiração não consome tentativa (motivo excluído da contagem).
            verificacao.Resultado = ResultadoVerificacaoFacial.Recusada;
            verificacao.Motivo = "desafio_expirado";
            verificacao.ConcluidaEmUtc = agora;
            await Db.SaveChangesAsync(ct);
            return JsonErro(400, "desafio_expirado", "O desafio de verificação expirou. Tente novamente.");
        }
        verificacao.FuncionarioBiometriaId = bio.Id;
        verificacao.Engine = bio.Engine;
        verificacao.ModeloVersao = bio.ModeloVersao;

        var frames = req?.Frames;
        // BUG-084: valida base64/tamanho ANTES do engine (erro de entrada não toca o breaker global).
        static bool FrameValido(string? f) => !string.IsNullOrWhiteSpace(f) && f.Length <= 5_600_000 && ehBase64(f.Trim());
        static bool ehBase64(string s)
        {
            var limpo = s.StartsWith("data:") && s.Contains(',') ? s[(s.IndexOf(',') + 1)..] : s;
            if (limpo.Length == 0) return false;
            try { return Convert.FromBase64String(limpo).Length > 0; } catch { return false; }
        }
        if (frames == null || frames.Count != 3 || frames.Any(f => !FrameValido(f)))
        {
            verificacao.Resultado = ResultadoVerificacaoFacial.Recusada;
            verificacao.Motivo = "frames_invalidos";
            verificacao.ConcluidaEmUtc = agora;
            await Db.SaveChangesAsync(ct);
            return Ok(new
            {
                ok = true, aprovado = false, motivo = "frames_invalidos",
                mensagem = "Não foi possível capturar os 3 frames da câmera. Tente novamente.",
                verificacaoId = verificacao.Id, expiraEm = verificacao.ExpiraEmUtc
            });
        }

        string template;
        try { template = _protector.Unprotect(bio.TemplateProtegido); }
        catch
        {
            verificacao.Resultado = ResultadoVerificacaoFacial.Erro;
            verificacao.Motivo = "template_invalido";
            verificacao.ConcluidaEmUtc = agora;
            await Db.SaveChangesAsync(ct);
            return Ok(new
            {
                ok = true, aprovado = false, motivo = "template_invalido",
                mensagem = "O template biométrico não pôde ser lido. Solicite recadastro ao administrador.",
                verificacaoId = verificacao.Id, expiraEm = verificacao.ExpiraEmUtc
            });
        }

        FaceVerifyResult resultado;
        try { resultado = await _face.VerificarAsync(template, frames, config.LimiarSimilaridade, config.ExigirVivacidade, ct); }
        catch { resultado = FaceVerifyResult.Falha("Motor facial indisponível."); }
        verificacao.Engine = resultado.Engine ?? bio.Engine;
        verificacao.ModeloVersao = resultado.ModelVersion ?? bio.ModeloVersao;

        if (!resultado.Ok)
        {
            verificacao.Resultado = ResultadoVerificacaoFacial.Erro;
            verificacao.Motivo = "engine_indisponivel";
            verificacao.ConcluidaEmUtc = agora;
            await Db.SaveChangesAsync(ct);
            return Ok(new
            {
                ok = true, aprovado = false, motivo = "erro_engine",
                mensagem = "O serviço de reconhecimento facial está indisponível no momento. Tente novamente ou use outra forma de confirmação.",
                verificacaoId = verificacao.Id, expiraEm = verificacao.ExpiraEmUtc
            });
        }

        verificacao.ScoreSimilaridade = resultado.Score;
        verificacao.VivacidadeAprovada = resultado.Liveness;
        verificacao.ConcluidaEmUtc = agora;
        var livenessOk = RegrasBiometria.LivenessAprovada(resultado.Liveness, config.ExigirVivacidade);
        var scoreOk = RegrasBiometria.ScoreAprovado(resultado.Score, config.LimiarSimilaridade);

        if (!livenessOk)
        {
            verificacao.Resultado = ResultadoVerificacaoFacial.Recusada;
            verificacao.Motivo = "vivacidade";
            await Db.SaveChangesAsync(ct);
            return Ok(new
            {
                ok = true, aprovado = false, score = resultado.Score, vivacidade = resultado.Liveness, motivo = "vivacidade",
                mensagem = "A vivacidade não foi aprovada. Retire boné, óculos escuros ou objetos que bloqueiem o rosto e tente novamente.",
                verificacaoId = verificacao.Id, expiraEm = verificacao.ExpiraEmUtc
            });
        }
        if (!scoreOk)
        {
            verificacao.Resultado = ResultadoVerificacaoFacial.Recusada;
            verificacao.Motivo = "similaridade";
            await Db.SaveChangesAsync(ct);
            return Ok(new
            {
                ok = true, aprovado = false, score = resultado.Score, vivacidade = resultado.Liveness, motivo = "similaridade",
                mensagem = "Similaridade facial abaixo do limiar configurado. Tente novamente em local bem iluminado.",
                verificacaoId = verificacao.Id, expiraEm = verificacao.ExpiraEmUtc
            });
        }

        verificacao.Resultado = ResultadoVerificacaoFacial.Aprovada;
        verificacao.Motivo = "aprovada";
        await Db.SaveChangesAsync(ct);
        return Ok(new
        {
            ok = true, aprovado = true, score = resultado.Score, vivacidade = resultado.Liveness, motivo = "aprovada",
            mensagem = "Identidade confirmada.", verificacaoId = verificacao.Id, expiraEm = verificacao.ExpiraEmUtc
        });
    }

    public sealed class ConfirmarRequest
    {
        public Guid? VerificacaoId { get; set; }
    }

    [HttpPost("{id:guid}/confirmar")]
    [EnableRateLimiting("confirmacao")]
    public async Task<IActionResult> Confirmar(Guid id, [FromBody] ConfirmarRequest? req, CancellationToken ct)
    {
        if (!await PodeEditar("ponto_entrega")) return JsonErro(403, "sem_permissao", "Você não tem permissão para operar o Ponto de Entrega.");
        var ponto = PontoAtual!;
        var entrega = await CarregarPendenteAsync(id, ct);
        if (entrega == null) return JsonErro(404, "entrega_nao_encontrada", "Sessão de entrega não encontrada.");
        var input = new RetiradaInput
        {
            FuncionarioId = entrega.FuncionarioId, ArmazemId = entrega.ArmazemId,
            Observacao = entrega.Observacao, TipoEntrega = "Normal"
        };
        var confirmacao = new ConfirmacaoRetiradaInput
        {
            EntregaPendenteId = id, VerificacaoFacialId = req?.VerificacaoId, Metodo = MetodoConfirmacaoEntrega.BiometriaFacial,
            PontoEntregaId = ponto.Id
        };
        var resultado = await _transacao.RegistrarRetiradaConfirmadaAsync(input, confirmacao, ct);
        if (!resultado.Ok)
        {
            await RegistrarFalhaConfirmacaoAsync(entrega, resultado.Mensagem ?? "Confirmação recusada.", ct);
            return JsonErro(400, "confirmacao_recusada", resultado.Mensagem ?? "Não foi possível confirmar a entrega.");
        }
        var conf = await Db.ConfirmacoesEntrega.AsNoTracking().FirstOrDefaultAsync(c => c.EmpresaId == EmpresaId && c.EntregaId == id, ct);
        return Ok(new
        {
            ok = true, retiradaId = resultado.Id, codigoVerificacao = conf?.CodigoVerificacao,
            mensagem = resultado.Mensagem, comprovanteUrl = $"/entrega/{id}/comprovante"
        });
    }

    public sealed class FallbackRequest
    {
        public string? Metodo { get; set; }
        public string? SenhaDispositivo { get; set; }
        public string? SupervisorEmail { get; set; }
        public string? SupervisorSenha { get; set; }
        public string? Motivo { get; set; }
    }

    [HttpPost("{id:guid}/fallback")]
    [EnableRateLimiting("confirmacao")]
    public async Task<IActionResult> Fallback(Guid id, [FromBody] FallbackRequest? req, CancellationToken ct)
    {
        if (!await PodeEditar("ponto_entrega")) return JsonErro(403, "sem_permissao", "Você não tem permissão para operar o Ponto de Entrega.");
        var ponto = PontoAtual!;
        var entrega = await CarregarPendenteAsync(id, ct);
        if (entrega == null) return JsonErro(404, "entrega_nao_encontrada", "Sessão de entrega não encontrada.");
        if (entrega.Status == StatusEntregaPendente.Confirmada)
            return Ok(new { ok = true, comprovanteUrl = $"/entrega/{id}/comprovante", mensagem = "Entrega já confirmada." });
        if (entrega.Status != StatusEntregaPendente.AguardandoConfirmacao)
            return JsonErro(400, "sessao_invalida", "Esta sessão de entrega não está mais aguardando confirmação.");
        if (entrega.ExpiraEmUtc <= Dt.UtcNow)
        {
            await MarcarExpiradaAsync(id, ct);
            return JsonErro(400, "sessao_expirada", "Sessão de entrega expirada. Prepare a entrega novamente.");
        }

        var maxTentativasFallback = Math.Clamp(Cfg.GetValue("Entrega:MaxTentativasFallback", 5), 1, 20);
        var tentativaConsumida = await Db.EntregasPendentes
            .Where(e => e.Id == id && e.EmpresaId == EmpresaId && e.Status == StatusEntregaPendente.AguardandoConfirmacao
                && e.TentativasFallback < maxTentativasFallback)
            .ExecuteUpdateAsync(u => u.SetProperty(e => e.TentativasFallback, e => e.TentativasFallback + 1), ct);
        if (tentativaConsumida == 0)
            return JsonErro(429, "limite_tentativas", "Limite de tentativas de confirmação alternada atingido. Prepare a entrega novamente ou use outra forma de confirmação.");

        var metodo = (req?.Metodo ?? "").Trim().ToLowerInvariant();
        var confirmacao = new ConfirmacaoRetiradaInput { EntregaPendenteId = id, PontoEntregaId = ponto.Id };
        if (metodo is "senha" or "senhadispositivo" or "senha_dispositivo")
        {
            confirmacao.Metodo = MetodoConfirmacaoEntrega.SenhaDispositivo;
            confirmacao.SenhaDispositivo = req?.SenhaDispositivo;
        }
        else if (metodo is "supervisor" or "autorizacaosupervisor" or "autorizacao_supervisor")
        {
            confirmacao.Metodo = MetodoConfirmacaoEntrega.AutorizacaoSupervisor;
            confirmacao.MotivoFallback = req?.Motivo;
            confirmacao.SupervisorSenha = req?.SupervisorSenha;
            var identificador = (req?.SupervisorEmail ?? "").Trim();
            if (identificador.Length == 0) return JsonErro(400, "supervisor_obrigatorio", "Informe o e-mail ou login do supervisor.");
            var identUpper = identificador.ToUpperInvariant();
            var userNameUpper = $"{EmpresaId:N}:{identificador}".ToUpperInvariant();
            var supervisor = await Db.Users.AsNoTracking().FirstOrDefaultAsync(u =>
                u.EmpresaId == EmpresaId && u.TipoEscopo == TipoEscopoUsuario.Empresa && u.Ativo
                && (u.NormalizedEmail == identUpper || u.NormalizedUserName == identUpper || u.NormalizedUserName == userNameUpper), ct);
            if (supervisor == null) return JsonErro(400, "supervisor_invalido", "Supervisor não encontrado ou inativo nesta empresa.");
            confirmacao.SupervisorUsuarioId = supervisor.Id;
        }
        else
        {
            return JsonErro(400, "metodo_invalido", "Método de confirmação inválido.");
        }

        var input = new RetiradaInput
        {
            FuncionarioId = entrega.FuncionarioId, ArmazemId = entrega.ArmazemId,
            Observacao = entrega.Observacao, TipoEntrega = "Normal"
        };
        var resultado = await _transacao.RegistrarRetiradaConfirmadaAsync(input, confirmacao, ct);
        if (!resultado.Ok)
        {
            await RegistrarFalhaConfirmacaoAsync(entrega, resultado.Mensagem ?? "Confirmação recusada.", ct);
            return JsonErro(400, "fallback_recusado", resultado.Mensagem ?? "Não foi possível confirmar a entrega.");
        }
        var conf = await Db.ConfirmacoesEntrega.AsNoTracking().FirstOrDefaultAsync(c => c.EmpresaId == EmpresaId && c.EntregaId == id, ct);
        return Ok(new
        {
            ok = true, retiradaId = resultado.Id, codigoVerificacao = conf?.CodigoVerificacao,
            mensagem = resultado.Mensagem, comprovanteUrl = $"/entrega/{id}/comprovante"
        });
    }

    [HttpPost("{id:guid}/cancelar")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancelar(Guid id, CancellationToken ct)
    {
        if (!await PodeEditar("ponto_entrega")) return Negar();
        var ponto = PontoAtual!;
        var entrega = await Db.EntregasPendentes.FirstOrDefaultAsync(e => e.Id == id && e.EmpresaId == EmpresaId && e.PontoEntregaId == ponto.Id, ct);
        if (entrega == null) return NotFound();
        // BUG-134: cancelar também respeita a restrição de setores do operador.
        if (!await FuncionarioNoEscopoAsync(entrega.FuncionarioId, ct)) return Negar();
        if (entrega.Status == StatusEntregaPendente.Confirmada)
        {
            Erro("Entrega já confirmada; não pode ser cancelada.");
            return Redirect($"/entrega/{id}/comprovante");
        }
        if (entrega.Status == StatusEntregaPendente.AguardandoConfirmacao)
        {
            entrega.Status = StatusEntregaPendente.Cancelada;
            entrega.CanceladaEmUtc = Dt.UtcNow;
            await Db.SaveChangesAsync(ct);
            await Audit.RegistrarAsync("CancelarEntrega", "EntregaPendente", entrega.Id.ToString(), "Sessão de entrega cancelada pelo operador.", empresaId: EmpresaId, ct: ct);
            Ok("Entrega cancelada.");
        }
        else Erro("Esta sessão de entrega não está mais aguardando confirmação.");
        return Redirect("/entrega");
    }

    [HttpGet("{id:guid}/comprovante")]
    public async Task<IActionResult> Comprovante(Guid id, CancellationToken ct)
    {
        if (!await PodeEditar("ponto_entrega")) return Negar();
        var ponto = PontoAtual!;
        var entrega = await CarregarPendenteAsync(id, ct);
        if (entrega == null) return NotFound();
        if (entrega.Status != StatusEntregaPendente.Confirmada)
        {
            Erro("Comprovante disponível apenas após a confirmação da entrega.");
            return Redirect($"/entrega/{id}/confirmar");
        }
        var confirmacao = await Db.ConfirmacoesEntrega.AsNoTracking().FirstOrDefaultAsync(c => c.EmpresaId == EmpresaId && c.EntregaId == id, ct);
        if (confirmacao == null) return NotFound();
        var retirada = await Db.Retiradas.AsNoTracking()
            .Include(r => r.Itens).ThenInclude(i => i.Produto)
            .Include(r => r.Itens).ThenInclude(i => i.Tamanho)
            .Include(r => r.Itens).ThenInclude(i => i.Certificado)
            .FirstOrDefaultAsync(r => r.Id == confirmacao.RetiradaId && r.EmpresaId == EmpresaId, ct);
        var operador = await Db.Users.AsNoTracking().Where(u => u.Id == confirmacao.OperadorUsuarioId)
            .Select(u => u.NomeExibicao ?? u.Email ?? u.UserName).FirstOrDefaultAsync(ct) ?? "Operador";
        VerificacaoFacial? verificacao = confirmacao.VerificacaoFacialId.HasValue
            ? await Db.VerificacoesFaciais.AsNoTracking().FirstOrDefaultAsync(v => v.Id == confirmacao.VerificacaoFacialId.Value && v.EmpresaId == EmpresaId, ct)
            : null;
        ViewBag.PageTitle = "Comprovante de entrega";
        return View(new ComprovanteEntregaVm
        {
            Entrega = entrega, Confirmacao = confirmacao, Ponto = ponto, Retirada = retirada,
            OperadorNome = operador, Verificacao = verificacao
        });
    }
}
