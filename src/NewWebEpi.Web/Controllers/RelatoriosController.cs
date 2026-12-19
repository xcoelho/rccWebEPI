using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NewWebEpi.Application;
using NewWebEpi.Domain;
using NewWebEpi.Infrastructure.Persistence;
using NewWebEpi.Infrastructure.Services;
using NewWebEpi.Web.Models;
using NewWebEpi.Web.Services;

namespace NewWebEpi.Web.Controllers;

public class RelatoriosController : BaseController
{
    private readonly ITransacaoService _transacao;
    private readonly ExportacaoDadosService _exportDados;
    private readonly IJobScheduler _jobs;

    public RelatoriosController(AppDbContext db, ITenantContext tenant, ICurrentUser user, IDateTimeProvider dt, IAuditService audit,
        PermissionService perm, IConfiguration cfg, ITransacaoService transacao, ExportacaoDadosService exportDados, IJobScheduler jobs)
        : base(db, tenant, user, dt, audit, perm, cfg)
    { _transacao = transacao; _exportDados = exportDados; _jobs = jobs; }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        if (!await PodeVer("relatorios")) return Negar();
        Pagina("Relatórios", "Relatórios operacionais e exportações", "relatorios");
        return View();
    }

    [HttpGet]
    public IActionResult Retiradas([FromQuery] RelatorioFiltro f) => Redirect("/retiradas/relatorio" + Request.QueryString);

    [HttpGet]
    public IActionResult Devolucoes([FromQuery] RelatorioFiltro f) => Redirect("/devolucoes/relatorio" + Request.QueryString);

    [HttpGet]
    public IActionResult Trocas([FromQuery] RelatorioFiltro f) => Redirect("/trocas/relatorio" + Request.QueryString);

    [HttpGet("/relatorios/registros-treinamento")]
    public async Task<IActionResult> RegistrosTreinamento([FromQuery] RelatorioFiltro f, int pagina = 1, CancellationToken ct = default)
    {
        if (!await PodeVer("relatorios") && !await PodeVer("treinamentos")) return Negar();
        Pagina("Registros de Treinamento", "Histórico de treinamentos realizados pelos funcionários", "rel-treinamentos");
        var q = Db.TreinamentoRegistros.AsNoTracking().Include(r => r.Treinamento).Include(r => r.Funcionario).ThenInclude(x => x!.Setor)
            .Where(r => r.EmpresaId == EmpresaId);
        if (f.TreinamentoId.HasValue) q = q.Where(r => r.TreinamentoId == f.TreinamentoId.Value);
        if (f.FuncionarioId.HasValue) q = q.Where(r => r.FuncionarioId == f.FuncionarioId.Value);
        if (f.GrupoId.HasValue) q = q.Where(r => r.Funcionario!.GrupoId == f.GrupoId.Value);
        if (f.SetorId.HasValue) q = q.Where(r => r.Funcionario!.SetorId == f.SetorId.Value);
        if (f.Status.HasValue) q = q.Where(r => (int)r.Status == f.Status.Value);
        if (!string.IsNullOrWhiteSpace(f.Texto))
        {
            var t = f.Texto.Trim();
            q = q.Where(r => r.Funcionario!.Nome.Contains(t) || r.Funcionario.Matricula.Contains(t));
        }
        if (Tenant.SetoresPermitidos is not null)
        {
            var ids = Tenant.SetoresPermitidos.ToList();
            q = q.Where(r => r.Funcionario!.SetorId != null && ids.Contains(r.Funcionario.SetorId.Value));
        }
        if (f.Inicio.HasValue) { var i = InicioDiaUtc(f.Inicio.Value); q = q.Where(r => r.DataHora >= i); }
        if (f.Fim.HasValue) { var fi = InicioDiaUtc(f.Fim.Value.AddDays(1)); q = q.Where(r => r.DataHora < fi); }
        var total = await q.CountAsync(ct);
        var tp = Math.Max(1, (int)Math.Ceiling(total / 20.0));
        pagina = Math.Clamp(pagina, 1, tp);
        var vm = new TreinamentosRegVm
        {
            Itens = await q.OrderByDescending(r => r.DataHora).Skip((pagina - 1) * 20).Take(20).ToListAsync(ct),
            Filtro = f, Pagina = pagina, TotalPaginas = tp, Total = total,
            Opcoes = await FiltrosHelper.OpcoesAsync(Db, EmpresaId, Tenant.SetoresPermitidos, ct)
        };
        return View(vm);
    }

    [HttpGet("/relatorios/tempo-uso")]
    public async Task<IActionResult> TempoUso([FromQuery] RelatorioFiltro f, int pagina = 1, CancellationToken ct = default)
    {
        if (!await PodeVer("relatorios") && !await PodeVer("funcionarios")) return Negar();
        Pagina("Tempo de Uso de EPI", "EPIs vencidos, a vencer e em dia por funcionário", "rel-tempo-uso");
        ViewBag.PodeRecalcular = await PodeEditar("relatorios");
        var q = Db.TempoUsoEpiSnapshots.AsNoTracking().Include(s => s.Funcionario).ThenInclude(x => x!.Setor).Include(s => s.Produto)
            .Where(s => s.EmpresaId == EmpresaId);
        if (f.FuncionarioId.HasValue) q = q.Where(s => s.FuncionarioId == f.FuncionarioId.Value);
        if (f.SetorId.HasValue) q = q.Where(s => s.Funcionario!.SetorId == f.SetorId.Value);
        if (f.ProdutoId.HasValue) q = q.Where(s => s.ProdutoId == f.ProdutoId.Value);
        if (f.Status.HasValue) q = q.Where(s => (int)s.Status == f.Status.Value);
        if (!string.IsNullOrWhiteSpace(f.Texto))
        {
            var t = f.Texto.Trim();
            q = q.Where(s => s.Funcionario!.Nome.Contains(t) || s.Funcionario.Matricula.Contains(t));
        }
        if (Tenant.SetoresPermitidos is not null)
        {
            var ids = Tenant.SetoresPermitidos.ToList();
            q = q.Where(s => s.Funcionario!.SetorId != null && ids.Contains(s.Funcionario.SetorId.Value));
        }
        var total = await q.CountAsync(ct);
        var tp = Math.Max(1, (int)Math.Ceiling(total / 20.0));
        pagina = Math.Clamp(pagina, 1, tp);
        var funcs = Db.Funcionarios.AsNoTracking().Where(x => x.EmpresaId == EmpresaId && x.Situacao == SituacaoFuncionario.Ativo && x.GrupoId != null);
        if (Tenant.SetoresPermitidos is not null) { var ids = Tenant.SetoresPermitidos.ToList(); funcs = funcs.Where(x => x.SetorId != null && ids.Contains(x.SetorId.Value)); }
        var vm = new TempoUsoVm
        {
            Itens = await q.OrderBy(s => s.DiasRestantes).Skip((pagina - 1) * 20).Take(20).ToListAsync(ct),
            Filtro = f, Pagina = pagina, TotalPaginas = tp, Total = total,
            Vencidos = await q.CountAsync(s => s.Status == StatusUsoEpi.Vencido, ct),
            AVencer = await q.CountAsync(s => s.Status == StatusUsoEpi.AVencer, ct),
            Funcionarios = await funcs.OrderBy(x => x.Nome).ToListAsync(ct),
            AtualizadoEm = await Db.TempoUsoEpiSnapshots.Where(s => s.EmpresaId == EmpresaId).MaxAsync(s => (DateTimeOffset?)s.CalculadoEmUtc, ct)
        };
        return View(vm);
    }

    [HttpPost("/relatorios/recalcular-tempo-uso")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RecalcularTempoUso([FromForm] RelatorioFiltro f, CancellationToken ct)
    {
        if (!await PodeEditar("relatorios")) return Negar();
        var total = await _transacao.RecalcularTempoUsoAsync(EmpresaId, ct);
        await Audit.RegistrarAsync("Recalcular", "TempoUso", null, $"Cálculo de tempo de uso executado ({total} registros).");
        Ok($"Tempo de uso recalculado: {total} registro(s).");
        return Redirect("/relatorios/tempo-uso");
    }

    [HttpGet("/relatorios/exportar-registros-treinamento")]
    public async Task<IActionResult> ExportarRegistrosTreinamento(int formato = 1, Guid? treinamentoId = null, Guid? funcionarioId = null, Guid? setorId = null,
        Guid? grupoId = null, int? status = null, DateOnly? inicio = null, DateOnly? fim = null, string? texto = null, CancellationToken ct = default)
    {
        if (!await PodeVer("relatorios") && !await PodeVer("treinamentos")) return Negar();
        var f = new RelatorioFiltro
        {
            TreinamentoId = treinamentoId, FuncionarioId = funcionarioId, SetorId = setorId, GrupoId = grupoId, Status = status,
            Inicio = inicio, Fim = fim, Texto = texto, Formato = formato, SetoresPermitidos = Tenant.SetoresPermitidos?.ToList()
        };
        var arquivo = await _exportDados.ExportarAsync(EmpresaId, "treinamentos", f, ct);
        await Audit.RegistrarAsync("Exportar", "TreinamentoRegistros", null, $"Exportação de registros de treinamento ({arquivo.NomeArquivo}).");
        return File(arquivo.Bytes, arquivo.ContentType, arquivo.NomeArquivo);
    }

    [HttpGet("/relatorios/exportar-tempo-uso")]
    public async Task<IActionResult> ExportarTempoUso(int formato = 1, Guid? funcionarioId = null, Guid? setorId = null, Guid? produtoId = null, int? status = null,
        string? texto = null, CancellationToken ct = default)
    {
        if (!await PodeVer("relatorios") && !await PodeVer("funcionarios")) return Negar();
        var f = new RelatorioFiltro
        {
            FuncionarioId = funcionarioId, SetorId = setorId, ProdutoId = produtoId, Status = status, Texto = texto,
            Formato = formato, SetoresPermitidos = Tenant.SetoresPermitidos?.ToList()
        };
        var arquivo = await _exportDados.ExportarAsync(EmpresaId, "tempo_uso", f, ct);
        await Audit.RegistrarAsync("Exportar", "TempoUso", null, $"Exportação de tempo de uso ({arquivo.NomeArquivo}).");
        return File(arquivo.Bytes, arquivo.ContentType, arquivo.NomeArquivo);
    }

    // BUG-068: mapa tipo → permissão exigida (espelha os controllers dedicados).
    private static readonly Dictionary<string, string> PermissaoPorTipo = new(StringComparer.OrdinalIgnoreCase)
    {
        ["retiradas"] = "retiradas",
        ["devolucoes"] = "devolucoes",
        ["trocas"] = "trocas",
        ["treinamentos"] = "treinamentos",
        ["tempo_uso"] = "funcionarios",
        ["funcionarios"] = "funcionarios",
        ["produtos"] = "produtos",
        ["estoque"] = "estoque",
        ["movimentacoes"] = "movimentacoes",
        ["logs_auditoria"] = "logs_auditoria",
        ["logs_operacionais"] = "logs_operacionais"
    };

    [HttpPost("/relatorios/agendar")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Agendar(string tipo, int formato = 1, [FromForm] RelatorioFiltro filtro = null!, CancellationToken ct = default)
    {
        if (!await PodeVer("relatorios")) return Negar();
        if (!PermissaoPorTipo.TryGetValue(tipo ?? "", out var entidade)) { Erro("Tipo de exportação inválido."); return Redirect("/relatorios"); }
        if (!await PodeVer(entidade)) return Negar();
        filtro ??= new RelatorioFiltro();
        filtro.Formato = formato;
        filtro.SetoresPermitidos = Tenant.SetoresPermitidos?.ToList();
        var exp = new Exportacao
        {
            EmpresaId = EmpresaId, Tipo = tipo, ParametrosJson = JsonSerializer.Serialize(filtro), Status = StatusExportacao.Pendente,
            UsuarioId = UserAtual.Id, CriadoEmUtc = Dt.UtcNow
        };
        Db.Exportacoes.Add(exp);
        await Db.SaveChangesAsync(ct);
        _jobs.AgendarExportacao(exp.Id);
        await Audit.RegistrarAsync("AgendarExportacao", "Exportacao", exp.Id.ToString(), $"Exportação em segundo plano agendada ({tipo}).");
        Ok("Exportação agendada. Acompanhe o progresso em Exportações.");
        return Redirect("/exportacoes");
    }
}
