using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using NewWebEpi.Application;
using NewWebEpi.Domain;
using NewWebEpi.Infrastructure.Persistence;
using NewWebEpi.Web.Models;
using NewWebEpi.Web.Services;

namespace NewWebEpi.Web.Controllers;

[Route("biometria")]
public class BiometriaController : BaseController
{
    private readonly IBiometriaService _biometria;

    public BiometriaController(AppDbContext db, ITenantContext tenant, ICurrentUser user, IDateTimeProvider dt, IAuditService audit,
        PermissionService perm, IConfiguration cfg, IBiometriaService biometria) : base(db, tenant, user, dt, audit, perm, cfg)
    { _biometria = biometria; }

    [HttpGet("")]
    public async Task<IActionResult> Index(Guid? funcionarioId, CancellationToken ct)
    {
        if (!await PodeEditar("biometria")) return Negar();
        Pagina("Biometria facial", "Cadastro biométrico, consentimento, parâmetros e pontos de entrega", "biometria");

        var funcsQuery = Db.Funcionarios.AsNoTracking().Include(f => f.Setor).Where(f => f.EmpresaId == EmpresaId);
        if (Tenant.SetoresPermitidos is not null)
        {
            var ids = Tenant.SetoresPermitidos.ToList();
            funcsQuery = funcsQuery.Where(f => f.SetorId != null && ids.Contains(f.SetorId.Value));
        }
        var funcs = await funcsQuery.OrderBy(f => f.Nome).ToListAsync(ct);
        var funcIds = funcs.Select(f => f.Id).ToList();
        var bios = await Db.FuncionarioBiometrias.AsNoTracking()
            .Where(b => b.EmpresaId == EmpresaId && funcIds.Contains(b.FuncionarioId))
            .OrderByDescending(b => b.CriadoEmUtc).ToListAsync(ct);
        var porFunc = bios.GroupBy(b => b.FuncionarioId).ToDictionary(g => g.Key, g => g.ToList());

        var vm = new BiometriaVm
        {
            Config = await _biometria.ObterConfigAsync(EmpresaId, ct),
            Pontos = await Db.PontosEntrega.AsNoTracking().Where(p => p.EmpresaId == EmpresaId && p.RevogadoEmUtc == null).OrderBy(p => p.Nome).ToListAsync(ct),
            Armazens = await Db.Armazens.AsNoTracking().Where(a => a.EmpresaId == EmpresaId).OrderBy(a => a.Nome).ToListAsync(ct),
            CodigoPareamento = TempData["CodigoPareamento"] as string,
            CodigoPareamentoPontoNome = TempData["CodigoPareamentoPonto"] as string
        };
        vm.ArmazensNomes = vm.Armazens.ToDictionary(a => a.Id, a => a.Nome);
        if (DateTimeOffset.TryParse(TempData["CodigoPareamentoExpira"] as string, out var expira)) vm.CodigoPareamentoExpiraEmUtc = expira;
        foreach (var f in funcs)
        {
            var lista = porFunc.GetValueOrDefault(f.Id) ?? new();
            vm.Funcionarios.Add(new BiometriaFuncionarioVm
            {
                Funcionario = f,
                BiometriaAtiva = lista.FirstOrDefault(b => b.Status == StatusBiometria.Ativa),
                Ultima = lista.FirstOrDefault()
            });
        }
        vm.FuncionarioSelecionadoId = funcionarioId ?? vm.Funcionarios.FirstOrDefault(f => f.BiometriaAtiva == null)?.Funcionario.Id ?? vm.Funcionarios.FirstOrDefault()?.Funcionario.Id;
        vm.Selecionado = vm.Funcionarios.FirstOrDefault(x => x.Funcionario.Id == vm.FuncionarioSelecionadoId);
        return View(vm);
    }

    public sealed class BiometriaCapturaRequest
    {
        public bool ConsentimentoAceito { get; set; }
        public string? ConsentimentoVersao { get; set; }
        public List<string>? Frames { get; set; }
    }

    [HttpPost("{funcionarioId:guid}/capturar")]
    [EnableRateLimiting("facial")]
    public async Task<IActionResult> Capturar(Guid funcionarioId, [FromBody] BiometriaCapturaRequest? req, CancellationToken ct)
    {
        if (!await PodeEditar("biometria")) return StatusCode(403, new { ok = false, erro = "sem_permissao", mensagem = "Você não tem permissão de Biometria Facial." });
        if (!await FuncionarioNoEscopoAsync(funcionarioId, ct)) return StatusCode(403, new { ok = false, erro = "sem_permissao", mensagem = "Funcionário fora dos setores permitidos para o seu nível de acesso." });
        if (req == null || !req.ConsentimentoAceito)
            return BadRequest(new { ok = false, erro = "consentimento_obrigatorio", mensagem = "O aceite do termo de consentimento é obrigatório para o cadastro biométrico." });
        var versao = string.IsNullOrWhiteSpace(req.ConsentimentoVersao) ? RegrasBiometria.VersaoConsentimentoAtual : req.ConsentimentoVersao.Trim();
        var resultado = await _biometria.CapturarAsync(funcionarioId, versao, req.Frames ?? new(), ct);
        if (!resultado.Ok) return BadRequest(new { ok = false, erro = "captura_recusada", mensagem = resultado.Mensagem });
        var bio = resultado.Id.HasValue ? await Db.FuncionarioBiometrias.AsNoTracking().FirstOrDefaultAsync(b => b.Id == resultado.Id.Value && b.EmpresaId == EmpresaId, ct) : null;
        return Ok(new { ok = true, mensagem = resultado.Mensagem, biometriaId = resultado.Id, quality = bio?.Qualidade, engine = bio?.Engine, modelVersion = bio?.ModeloVersao });
    }

    [HttpPost("{funcionarioId:guid}/revogar")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Revogar(Guid funcionarioId, string? motivo, CancellationToken ct)
    {
        if (!await PodeEditar("biometria")) return Negar();
        if (!await FuncionarioNoEscopoAsync(funcionarioId, ct)) return Negar();
        var resultado = await _biometria.RevogarAsync(funcionarioId, motivo, ct);
        if (resultado.Ok) Ok(resultado.Mensagem ?? "Biometria revogada."); else Erro(resultado.Mensagem ?? "Não foi possível revogar a biometria.");
        return Redirect($"/biometria?funcionarioId={funcionarioId}");
    }

    [HttpPost("config")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Config(bool exigirConfirmacao, int limiarSimilaridade, bool exigirVivacidade,
        bool permitirFallbackSenha, bool permitirFallbackSupervisor, CancellationToken ct)
    {
        if (!await PodeEditar("biometria")) return Negar();
        var resultado = await _biometria.SalvarConfigAsync(exigirConfirmacao, limiarSimilaridade, exigirVivacidade, permitirFallbackSenha, permitirFallbackSupervisor, ct);
        if (resultado.Ok) Ok(resultado.Mensagem ?? "Parâmetros salvos."); else Erro(resultado.Mensagem ?? "Não foi possível salvar os parâmetros.");
        return Redirect("/biometria#parametros");
    }

    [HttpPost("pontos/salvar")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SalvarPonto(Guid? id, string nome, Guid armazemId, CancellationToken ct)
    {
        if (!await PodeEditar("biometria")) return Negar();
        var resultado = await _biometria.SalvarPontoAsync(id, nome, armazemId, ct);
        if (resultado.Ok) Ok(resultado.Mensagem ?? "Ponto de entrega salvo."); else Erro(resultado.Mensagem ?? "Não foi possível salvar o ponto de entrega.");
        return Redirect("/biometria#pontos");
    }

    [HttpPost("pontos/{id:guid}/codigo")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> GerarCodigo(Guid id, CancellationToken ct)
    {
        if (!await PodeEditar("biometria")) return Negar();
        var resultado = await _biometria.GerarCodigoPareamentoAsync(id, ct);
        if (resultado.Ok && resultado.Codigo != null)
        {
            var ponto = await Db.PontosEntrega.AsNoTracking().Where(p => p.Id == id && p.EmpresaId == EmpresaId).Select(p => p.Nome).FirstOrDefaultAsync(ct);
            TempData["CodigoPareamento"] = resultado.Codigo;
            TempData["CodigoPareamentoPonto"] = ponto ?? "";
            TempData["CodigoPareamentoExpira"] = Dt.UtcNow.AddMinutes(15).ToString("O");
            Ok("Código de pareamento gerado. Ele vale por 15 minutos e só pode ser usado uma vez.");
        }
        else Erro(resultado.Erro ?? "Não foi possível gerar o código de pareamento.");
        return Redirect("/biometria#pontos");
    }

    [HttpPost("pontos/{id:guid}/revogar")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RevogarPonto(Guid id, CancellationToken ct)
    {
        if (!await PodeEditar("biometria")) return Negar();
        var resultado = await _biometria.RevogarPontoAsync(id, ct);
        if (resultado.Ok) Ok(resultado.Mensagem ?? "Ponto de entrega revogado."); else Erro(resultado.Mensagem ?? "Não foi possível revogar o ponto de entrega.");
        return Redirect("/biometria#pontos");
    }
}
