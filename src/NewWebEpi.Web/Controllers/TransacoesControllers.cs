using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using NewWebEpi.Application;
using NewWebEpi.Domain;
using NewWebEpi.Infrastructure.Persistence;
using NewWebEpi.Infrastructure.Services;
using NewWebEpi.Web.Models;
using NewWebEpi.Web.Services;

namespace NewWebEpi.Web.Controllers;

internal static class FiltrosHelper
{
    public static async Task<FiltroOpcoes> OpcoesAsync(AppDbContext db, Guid empresaId, IReadOnlyCollection<Guid>? setoresPermitidos, CancellationToken ct)
    {
        // BUG-127: filtros de listas/relatórios incluem funcionários Desligado (o rótulo [Desligado] aparece no dropdown).
        var funcs = db.Funcionarios.AsNoTracking().Where(f => f.EmpresaId == empresaId);
        var setores = db.Setores.AsNoTracking().Where(s => s.EmpresaId == empresaId);
        if (setoresPermitidos != null)
        {
            var ids = setoresPermitidos.ToList();
            funcs = funcs.Where(f => f.SetorId != null && ids.Contains(f.SetorId.Value));
            setores = setores.Where(s => ids.Contains(s.Id));
        }
        return new FiltroOpcoes
        {
            Funcionarios = await funcs.OrderBy(f => f.Nome).ToListAsync(ct),
            Setores = await setores.OrderBy(s => s.Nome).ToListAsync(ct),
            CentrosCusto = await db.CentrosCusto.AsNoTracking().Where(c => c.EmpresaId == empresaId).OrderBy(c => c.Nome).ToListAsync(ct),
            Produtos = await db.Produtos.AsNoTracking().Where(p => p.EmpresaId == empresaId).OrderBy(p => p.Nome).ToListAsync(ct),
            Armazens = await db.Armazens.AsNoTracking().Where(a => a.EmpresaId == empresaId).OrderBy(a => a.Nome).ToListAsync(ct),
            Grupos = await db.Grupos.AsNoTracking().Where(g => g.EmpresaId == empresaId).OrderBy(g => g.Nome).ToListAsync(ct),
            Treinamentos = await db.Treinamentos.AsNoTracking().Where(t => t.EmpresaId == empresaId).OrderBy(t => t.Nome).ToListAsync(ct)
        };
    }

    public static int ContarFiltros(RelatorioFiltro f) => new object?[]
    {
        f.Texto, f.FuncionarioId, f.SetorId, f.CentroCustoId, f.CentroCusto2Id, f.ProdutoId, f.ArmazemId, f.GrupoId, f.TreinamentoId, f.Status, f.TipoEntrega, f.Inicio, f.Fim, f.ComConfirmacao
    }.Count(v => v != null && !(v is string s && string.IsNullOrWhiteSpace(s)));

    /// <summary>Itens do funcionário por (produto, tamanho, CA) líquidos de devoluções/trocas (R07).
    /// BUG-049: o CA entra na chave; BUG-060: o lado novo da troca soma como disponível.</summary>
    public static async Task<List<ItemElegivelVm>> ElegiveisAsync(AppDbContext db, Guid empresaId, Guid funcionarioId, CancellationToken ct)
    {
        var retiradas = await db.Retiradas.AsNoTracking().Include(r => r.Itens).ThenInclude(i => i.Produto).Include(r => r.Itens).ThenInclude(i => i.Tamanho).Include(r => r.Itens).ThenInclude(i => i.Certificado)
            .Where(r => r.FuncionarioId == funcionarioId && r.EmpresaId == empresaId && r.Status == StatusRetirada.Entregue)
            .OrderByDescending(r => r.DataEntrega).ToListAsync(ct);
        var trocas = await db.Trocas.AsNoTracking().Include(t => t.Itens).ThenInclude(i => i.ProdutoNovo).Include(t => t.Itens).ThenInclude(i => i.ProdutoDevolvido)
            .Where(t => t.FuncionarioId == funcionarioId && t.EmpresaId == empresaId && t.Status == StatusRetirada.Entregue)
            .OrderByDescending(t => t.DataHora).ToListAsync(ct);
        var devolvidos = await (from d in db.Devolucoes
                                join it in db.DevolucaoItens on d.Id equals it.DevolucaoId
                                where d.FuncionarioId == funcionarioId && d.EmpresaId == empresaId && d.Status == StatusRetirada.Entregue
                                select new { it.ProdutoId, it.TamanhoId, it.CertificadoId, it.Quantidade }).ToListAsync(ct);
        var tamanhos = await db.ProdutoTamanhos.IgnoreQueryFilters().Where(t => t.EmpresaId == empresaId)
            .ToDictionaryAsync(t => t.Id, t => new { t.Nome, t.Codigo }, ct);
        var certificados = await db.ProdutoCertificados.IgnoreQueryFilters().Where(c => c.EmpresaId == empresaId)
            .ToDictionaryAsync(c => c.Id, c => c.Numero, ct);

        var chaves = new Dictionary<(Guid ProdutoId, Guid TamanhoId, Guid? CertificadoId), (decimal Saldo, DateTimeOffset Ultima, Produto? Produto, string? TamanhoNome, string? TamanhoCodigo, string? CaNumero)>();
        void Somar(Guid produtoId, Guid tamanhoId, Guid? certificadoId, decimal qtd, DateTimeOffset quando, Produto? produto, string? tamNome, string? tamCodigo, string? caNumero)
        {
            var chave = (produtoId, tamanhoId, certificadoId);
            if (chaves.TryGetValue(chave, out var atual))
                chaves[chave] = (atual.Saldo + qtd, quando > atual.Ultima ? quando : atual.Ultima, atual.Produto ?? produto, atual.TamanhoNome ?? tamNome, atual.TamanhoCodigo ?? tamCodigo, atual.CaNumero ?? caNumero);
            else
                chaves[chave] = (qtd, quando, produto, tamNome, tamCodigo, caNumero);
        }

        foreach (var r in retiradas)
            foreach (var it in r.Itens)
                Somar(it.ProdutoId, it.TamanhoId, it.CertificadoId, it.Quantidade, r.DataEntrega, it.Produto, it.Tamanho?.Nome, it.Tamanho?.Codigo, it.CaNumero ?? it.Certificado?.Numero);
        foreach (var t in trocas)
        {
            foreach (var ti in t.Itens)
            {
                var tamNovo = tamanhos.GetValueOrDefault(ti.TamanhoNovoId);
                var caNovo = ti.CertificadoNovoId.HasValue && certificados.TryGetValue(ti.CertificadoNovoId.Value, out var cn) ? cn : null;
                Somar(ti.ProdutoNovoId, ti.TamanhoNovoId, ti.CertificadoNovoId, ti.Quantidade, t.DataHora, ti.ProdutoNovo, tamNovo?.Nome, tamNovo?.Codigo, caNovo);
                var tamDev = tamanhos.GetValueOrDefault(ti.TamanhoDevolvidoId);
                var caDev = ti.CertificadoDevolvidoId.HasValue && certificados.TryGetValue(ti.CertificadoDevolvidoId.Value, out var cd) ? cd : null;
                Somar(ti.ProdutoDevolvidoId, ti.TamanhoDevolvidoId, ti.CertificadoDevolvidoId, -ti.Quantidade, t.DataHora, ti.ProdutoDevolvido, tamDev?.Nome, tamDev?.Codigo, caDev);
            }
        }
        foreach (var d in devolvidos)
            Somar(d.ProdutoId, d.TamanhoId, d.CertificadoId, -d.Quantidade, DateTimeOffset.MinValue, null, null, null, null);

        var saida = new List<ItemElegivelVm>();
        foreach (var (chave, valor) in chaves)
        {
            if (valor.Saldo <= 0) continue;
            saida.Add(new ItemElegivelVm
            {
                ProdutoId = chave.ProdutoId, TamanhoId = chave.TamanhoId, CertificadoId = chave.CertificadoId,
                ProdutoNome = valor.Produto?.Nome ?? "-", TamanhoNome = valor.TamanhoNome ?? "-", TamanhoCodigo = valor.TamanhoCodigo,
                CaNumero = valor.CaNumero, UltimaEntrega = valor.Ultima, Disponivel = valor.Saldo,
                PermiteDevolucao = valor.Produto?.PermiteDevolucao ?? true
            });
        }
        return saida.OrderBy(x => x.ProdutoNome).ThenBy(x => x.TamanhoNome).ThenBy(x => x.CaNumero).ToList();
    }
}

public class RetiradasController : BaseController
{
    private readonly ITransacaoService _transacao;
    private readonly ExportacaoDadosService _exportDados;
    private readonly IJobScheduler _jobs;
    private readonly RetiradaPreparoService _preparo;

    public RetiradasController(AppDbContext db, ITenantContext tenant, ICurrentUser user, IDateTimeProvider dt, IAuditService audit,
        PermissionService perm, IConfiguration cfg, ITransacaoService transacao, ExportacaoDadosService exportDados, IJobScheduler jobs, RetiradaPreparoService preparo)
        : base(db, tenant, user, dt, audit, perm, cfg)
    { _transacao = transacao; _exportDados = exportDados; _jobs = jobs; _preparo = preparo; }

    private async Task<RetiradasListaVm> MontarListaAsync(RelatorioFiltro f, int pagina, bool relatorio, CancellationToken ct)
    {
        var q = Db.Retiradas.AsNoTracking().Include(r => r.Funcionario).ThenInclude(x => x!.Setor)
            .Include(r => r.Funcionario).ThenInclude(x => x!.CentroCusto)
            .Include(r => r.Armazem).Include(r => r.Itens).ThenInclude(i => i.Produto).Include(r => r.Itens).ThenInclude(i => i.Tamanho)
            .Where(r => r.EmpresaId == EmpresaId);
        if (f.FuncionarioId.HasValue) q = q.Where(r => r.FuncionarioId == f.FuncionarioId.Value);
        if (f.SetorId.HasValue) q = q.Where(r => r.Funcionario!.SetorId == f.SetorId.Value);
        if (f.CentroCustoId.HasValue) q = q.Where(r => r.Funcionario!.CentroCustoId == f.CentroCustoId.Value);
        if (f.ArmazemId.HasValue) q = q.Where(r => r.ArmazemId == f.ArmazemId.Value);
        if (f.ProdutoId.HasValue) q = q.Where(r => r.Itens.Any(i => i.ProdutoId == f.ProdutoId.Value));
        if (f.Status.HasValue) q = q.Where(r => (int)r.Status == f.Status.Value);
        if (!string.IsNullOrWhiteSpace(f.TipoEntrega)) q = q.Where(r => r.TipoEntrega == f.TipoEntrega);
        if (f.ComConfirmacao.HasValue)
            q = f.ComConfirmacao.Value
                ? q.Where(r => Db.ConfirmacoesEntrega.Any(c => c.EmpresaId == EmpresaId && c.RetiradaId == r.Id))
                : q.Where(r => !Db.ConfirmacoesEntrega.Any(c => c.EmpresaId == EmpresaId && c.RetiradaId == r.Id));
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
        if (f.Inicio.HasValue) { var i = InicioDiaUtc(f.Inicio.Value); q = q.Where(r => r.DataEntrega >= i); }
        if (f.Fim.HasValue) { var fi = InicioDiaUtc(f.Fim.Value.AddDays(1)); q = q.Where(r => r.DataEntrega < fi); }
        var total = await q.CountAsync(ct);
        var tp = Math.Max(1, (int)Math.Ceiling(total / 20.0));
        pagina = Math.Clamp(pagina, 1, tp);
        var itens = await q.OrderByDescending(r => r.DataEntrega).Skip((pagina - 1) * 20).Take(20).ToListAsync(ct);
        var retiradaIds = itens.Select(i => i.Id).ToList();
        var confirmacoes = retiradaIds.Count == 0
            ? new List<ConfirmacaoEntrega>()
            : await Db.ConfirmacoesEntrega.AsNoTracking().Where(c => c.EmpresaId == EmpresaId && retiradaIds.Contains(c.RetiradaId)).ToListAsync(ct);
        return new RetiradasListaVm
        {
            Itens = itens,
            Confirmacoes = confirmacoes.GroupBy(c => c.RetiradaId).ToDictionary(g => g.Key, g => g.First()),
            Filtro = f, Pagina = pagina, TotalPaginas = tp, Total = total,
            Opcoes = await FiltrosHelper.OpcoesAsync(Db, EmpresaId, Tenant.SetoresPermitidos, ct),
            PodeEditar = await PodeEditar("retiradas"), EhRelatorio = relatorio, FilterCount = FiltrosHelper.ContarFiltros(f)
        };
    }

    [HttpGet]
    public async Task<IActionResult> Index([FromQuery] RelatorioFiltro f, int pagina = 1, CancellationToken ct = default)
    {
        if (!await PodeVer("retiradas")) return Negar();
        Pagina("Retiradas", "Histórico de entregas de EPI", "retiradas");
        return View(await MontarListaAsync(f, pagina, false, ct));
    }

    [HttpGet]
    public async Task<IActionResult> Relatorio([FromQuery] RelatorioFiltro f, int pagina = 1, CancellationToken ct = default)
    {
        if (!await PodeVer("relatorios") && !await PodeVer("retiradas")) return Negar();
        Pagina("Relatório de Retiradas", "Análise de retiradas por período, setor, funcionário e produto", "rel-retiradas");
        return View("Index", await MontarListaAsync(f, pagina, true, ct));
    }

    [HttpGet]
    public async Task<IActionResult> Nova(Guid? funcionarioId, Guid? armazemId, CancellationToken ct)
    {
        if (!await PodeEditar("retiradas")) return Negar();
        if (await Db.ConfiguracoesBiometria.AnyAsync(c => c.EmpresaId == EmpresaId && c.ExigirConfirmacao, ct))
        {
            Erro("Esta empresa exige confirmação no Ponto de Entrega. Use a tela Ponto de Entrega.");
            return Redirect("/entrega");
        }
        Pagina("Nova retirada", "Registre a entrega de EPIs para um funcionário", "retiradas");
        return View(await MontarNovaAsync(funcionarioId, armazemId, ct));
    }

    private async Task<RetiradaNovaVm> MontarNovaAsync(Guid? funcionarioId, Guid? armazemId, CancellationToken ct)
        => (await _preparo.PrepararAsync(funcionarioId, armazemId, ct)).ParaVm();

    [HttpPost]
    // BUG-105/BUG-125: contenção própria das transações (60/min por usuário), separada do login;
    // tentativas de senha do supervisor R03 têm contador à parte em LimiteTentativasSupervisorR03.
    [EnableRateLimiting("transacoes")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Registrar(Guid funcionarioId, Guid armazemId, string? observacao, IFormCollection form, CancellationToken ct)
    {
        if (!await PodeEditar("retiradas")) return Negar();
        if (await Db.ConfiguracoesBiometria.AnyAsync(c => c.EmpresaId == EmpresaId && c.ExigirConfirmacao, ct))
        {
            Erro("Esta empresa exige confirmação no Ponto de Entrega.");
            return Redirect("/entrega");
        }
        if (!await FuncionarioNoEscopoAsync(funcionarioId, ct)) return Negar();
        var input = RetiradaFormHelper.Montar(funcionarioId, armazemId, observacao, form);
        if (input.Itens.Count == 0) { Erro("Selecione ao menos um item para retirada."); return Redirect($"/retiradas/nova?funcionarioId={funcionarioId}&armazemId={armazemId}"); }
        var resultado = await _transacao.RegistrarRetiradaAsync(input, ct);
        if (resultado.Ok)
        {
            await Audit.RegistrarAsync("Criar", "Retirada", resultado.Id?.ToString(), resultado.Mensagem);
            Ok(resultado.Mensagem ?? "Retirada registrada com sucesso.");
            return Redirect("/retiradas");
        }
        Erro(resultado.Mensagem ?? "Não foi possível registrar a retirada.");
        return Redirect($"/retiradas/nova?funcionarioId={funcionarioId}&armazemId={armazemId}");
    }

    [HttpGet]
    public async Task<IActionResult> Detalhes(Guid id, CancellationToken ct)
    {
        if (!await PodeVer("retiradas")) return Forbid();
        var r = await Db.Retiradas.AsNoTracking().Include(x => x.Funcionario).ThenInclude(f => f!.Setor)
            .Include(x => x.Funcionario).ThenInclude(f => f!.CentroCusto).Include(x => x.Armazem)
            .Include(x => x.Itens).ThenInclude(i => i.Produto).Include(x => x.Itens).ThenInclude(i => i.Tamanho).Include(x => x.Itens).ThenInclude(i => i.Certificado)
            .FirstOrDefaultAsync(x => x.Id == id && x.EmpresaId == EmpresaId, ct);
        if (r == null) return NotFound();
        if (!SetorPermitido(r.Funcionario?.SetorId)) return Negar();
        var confirmacao = await Db.ConfirmacoesEntrega.AsNoTracking().FirstOrDefaultAsync(c => c.EmpresaId == EmpresaId && c.RetiradaId == id, ct);
        if (confirmacao != null)
        {
            ViewBag.Confirmacao = confirmacao;
            ViewBag.ConfirmacaoPonto = await Db.PontosEntrega.IgnoreQueryFilters()
                .Where(p => p.Id == confirmacao.PontoEntregaId && p.EmpresaId == EmpresaId).Select(p => p.Nome).FirstOrDefaultAsync(ct);
            ViewBag.ConfirmacaoOperador = await Db.Users.AsNoTracking()
                .Where(u => u.Id == confirmacao.OperadorUsuarioId).Select(u => u.NomeExibicao ?? u.Email ?? u.UserName).FirstOrDefaultAsync(ct);
            ViewBag.ConfirmacaoVerificacao = confirmacao.VerificacaoFacialId.HasValue
                ? await Db.VerificacoesFaciais.AsNoTracking().FirstOrDefaultAsync(v => v.Id == confirmacao.VerificacaoFacialId.Value && v.EmpresaId == EmpresaId, ct)
                : null;
        }
        return PartialView("_Detalhes", r);
    }

    private RelatorioFiltro FiltroExport(Guid? funcionarioId, Guid? setorId, Guid? centroCustoId, Guid? produtoId, Guid? armazemId, int? status, string? tipoEntrega, string? texto, DateOnly? inicio, DateOnly? fim, int formato, bool? comConfirmacao = null)
        => new()
        {
            FuncionarioId = funcionarioId, SetorId = setorId, CentroCustoId = centroCustoId, ProdutoId = produtoId, ArmazemId = armazemId,
            Status = status, TipoEntrega = string.IsNullOrWhiteSpace(tipoEntrega) ? null : tipoEntrega, Texto = texto, Inicio = inicio, Fim = fim,
            ComConfirmacao = comConfirmacao,
            Formato = formato, SetoresPermitidos = Tenant.SetoresPermitidos?.ToList()
        };

    [HttpGet]
    public async Task<IActionResult> Exportar(int formato = 1, Guid? funcionarioId = null, Guid? setorId = null, Guid? centroCustoId = null, Guid? produtoId = null,
        Guid? armazemId = null, int? status = null, string? tipoEntrega = null, string? texto = null, DateOnly? inicio = null, DateOnly? fim = null, bool? comConfirmacao = null, CancellationToken ct = default)
    {
        if (!await PodeVer("retiradas") && !await PodeVer("relatorios")) return Negar();
        var f = FiltroExport(funcionarioId, setorId, centroCustoId, produtoId, armazemId, status, tipoEntrega, texto, inicio, fim, formato, comConfirmacao);
        var arquivo = await _exportDados.ExportarAsync(EmpresaId, "retiradas", f, ct);
        await Audit.RegistrarAsync("Exportar", "Retiradas", null, $"Exportação de retiradas ({arquivo.NomeArquivo}).");
        return File(arquivo.Bytes, arquivo.ContentType, arquivo.NomeArquivo);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ExportarBackground([FromForm] RelatorioFiltro f, CancellationToken ct)
    {
        if (!await PodeVer("retiradas") && !await PodeVer("relatorios")) return Negar();
        f.SetoresPermitidos = Tenant.SetoresPermitidos?.ToList();
        var exp = new Exportacao
        {
            EmpresaId = EmpresaId, Tipo = "retiradas", ParametrosJson = JsonSerializer.Serialize(f), Status = StatusExportacao.Pendente,
            UsuarioId = UserAtual.Id, CriadoEmUtc = Dt.UtcNow
        };
        Db.Exportacoes.Add(exp);
        await Db.SaveChangesAsync(ct);
        _jobs.AgendarExportacao(exp.Id);
        Ok("Exportação agendada. Acompanhe o progresso em Exportações.");
        return Redirect("/exportacoes");
    }
}

public class DevolucoesController : BaseController
{
    private readonly ITransacaoService _transacao;
    private readonly ExportacaoDadosService _exportDados;
    private readonly IJobScheduler _jobs;

    public DevolucoesController(AppDbContext db, ITenantContext tenant, ICurrentUser user, IDateTimeProvider dt, IAuditService audit,
        PermissionService perm, IConfiguration cfg, ITransacaoService transacao, ExportacaoDadosService exportDados, IJobScheduler jobs)
        : base(db, tenant, user, dt, audit, perm, cfg)
    { _transacao = transacao; _exportDados = exportDados; _jobs = jobs; }

    private async Task<DevolucoesListaVm> MontarListaAsync(RelatorioFiltro f, int pagina, bool relatorio, CancellationToken ct)
    {
        var q = Db.Devolucoes.AsNoTracking().Include(d => d.Funcionario).ThenInclude(x => x!.Setor).Include(d => d.Armazem)
            .Include(d => d.Itens).ThenInclude(i => i.Produto).Include(d => d.Itens).ThenInclude(i => i.Tamanho)
            .Where(d => d.EmpresaId == EmpresaId);
        if (f.FuncionarioId.HasValue) q = q.Where(d => d.FuncionarioId == f.FuncionarioId.Value);
        if (f.SetorId.HasValue) q = q.Where(d => d.Funcionario!.SetorId == f.SetorId.Value);
        if (f.ArmazemId.HasValue) q = q.Where(d => d.ArmazemId == f.ArmazemId.Value);
        if (f.ProdutoId.HasValue) q = q.Where(d => d.Itens.Any(i => i.ProdutoId == f.ProdutoId.Value));
        if (f.Status.HasValue) q = q.Where(d => (int)d.Status == f.Status.Value);
        if (!string.IsNullOrWhiteSpace(f.Texto))
        {
            var t = f.Texto.Trim();
            q = q.Where(d => d.Funcionario!.Nome.Contains(t) || d.Funcionario.Matricula.Contains(t));
        }
        if (Tenant.SetoresPermitidos is not null)
        {
            var ids = Tenant.SetoresPermitidos.ToList();
            q = q.Where(d => d.Funcionario!.SetorId != null && ids.Contains(d.Funcionario.SetorId.Value));
        }
        if (f.Inicio.HasValue) { var i = InicioDiaUtc(f.Inicio.Value); q = q.Where(d => d.DataHora >= i); }
        if (f.Fim.HasValue) { var fi = InicioDiaUtc(f.Fim.Value.AddDays(1)); q = q.Where(d => d.DataHora < fi); }
        var total = await q.CountAsync(ct);
        var tp = Math.Max(1, (int)Math.Ceiling(total / 20.0));
        pagina = Math.Clamp(pagina, 1, tp);
        var itens = await q.OrderByDescending(d => d.DataHora).Skip((pagina - 1) * 20).Take(20).ToListAsync(ct);
        return new DevolucoesListaVm
        {
            Itens = itens, Filtro = f, Pagina = pagina, TotalPaginas = tp, Total = total,
            Opcoes = await FiltrosHelper.OpcoesAsync(Db, EmpresaId, Tenant.SetoresPermitidos, ct),
            PodeEditar = await PodeEditar("devolucoes"), EhRelatorio = relatorio
        };
    }

    [HttpGet]
    public async Task<IActionResult> Index([FromQuery] RelatorioFiltro f, int pagina = 1, CancellationToken ct = default)
    {
        if (!await PodeVer("devolucoes")) return Negar();
        Pagina("Devoluções", "Histórico de devoluções de EPI", "devolucoes");
        return View(await MontarListaAsync(f, pagina, false, ct));
    }

    [HttpGet]
    public async Task<IActionResult> Relatorio([FromQuery] RelatorioFiltro f, int pagina = 1, CancellationToken ct = default)
    {
        if (!await PodeVer("relatorios") && !await PodeVer("devolucoes")) return Negar();
        Pagina("Relatório de Devoluções", "Análise de devoluções por período, setor, funcionário e produto", "rel-devolucoes");
        return View("Index", await MontarListaAsync(f, pagina, true, ct));
    }

    private async Task<DevolucaoNovaVm> MontarNovaAsync(Guid? funcionarioId, Guid? armazemId, CancellationToken ct)
    {
        // BUG-127: devolução inclui funcionários Desligado (podem devolver EPI); retirada/troca seguem bloqueadas no serviço.
        var funcs = Db.Funcionarios.Include(f => f.Setor).Where(f => f.EmpresaId == EmpresaId);
        if (Tenant.SetoresPermitidos is not null)
        {
            var ids = Tenant.SetoresPermitidos.ToList();
            funcs = funcs.Where(f => f.SetorId != null && ids.Contains(f.SetorId.Value));
        }
        var vm = new DevolucaoNovaVm
        {
            Funcionarios = await funcs.OrderBy(f => f.Nome).ToListAsync(ct),
            Armazens = await Db.Armazens.Where(a => a.EmpresaId == EmpresaId && a.Ativo).OrderBy(a => a.Nome).ToListAsync(ct),
            FuncionarioId = funcionarioId, ArmazemId = armazemId
        };
        if (vm.ArmazemId == null && vm.Armazens.Count > 0) vm.ArmazemId = vm.Armazens[0].Id;
        if (!funcionarioId.HasValue) return vm;
        var func = await Db.Funcionarios.FirstOrDefaultAsync(f => f.Id == funcionarioId.Value && f.EmpresaId == EmpresaId, ct);
        if (func == null) { vm.Erro = "Funcionário não encontrado."; return vm; }
        if (!SetorPermitido(func.SetorId)) { vm.Erro = "Funcionário fora dos setores permitidos para o seu nível de acesso."; return vm; }
        vm.Funcionario = func;
        vm.Itens = await FiltrosHelper.ElegiveisAsync(Db, EmpresaId, func.Id, ct);
        return vm;
    }

    [HttpGet]
    public async Task<IActionResult> Nova(Guid? funcionarioId, Guid? armazemId, CancellationToken ct)
    {
        if (!await PodeEditar("devolucoes")) return Negar();
        Pagina("Nova devolução", "Devolva ao estoque os EPIs retirados pelo funcionário", "devolucoes");
        return View(await MontarNovaAsync(funcionarioId, armazemId, ct));
    }

    [HttpPost]
    // BUG-125: política própria das transações (não compartilha o limite do login).
    [EnableRateLimiting("transacoes")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Registrar(Guid funcionarioId, Guid armazemId, string? observacao, IFormCollection form, CancellationToken ct)
    {
        if (!await PodeEditar("devolucoes")) return Negar();
        if (!await FuncionarioNoEscopoAsync(funcionarioId, ct)) return Negar();
        var input = new DevolucaoInput
        {
            FuncionarioId = funcionarioId, ArmazemId = armazemId,
            Observacao = string.IsNullOrWhiteSpace(observacao) ? null : observacao.Trim(),
            ChaveIdempotencia = Guid.TryParse(form["idempotencyKey"], out var chaveDev) ? chaveDev : null
        };
        foreach (var idx in form["sel"].Where(v => !string.IsNullOrWhiteSpace(v)))
        {
            if (!Guid.TryParse(form[$"produto_{idx}"], out var produtoId)) continue;
            var tamanhoId = Guid.TryParse(form[$"tamanho_{idx}"], out var t) ? t : Guid.Empty;
            Guid? certId = Guid.TryParse(form[$"certificado_{idx}"], out var c) ? c : null;
            var qtd = QuantidadeParse.Tentar(form[$"quantidade_{idx}"], out var q) ? q : 0m;
            input.Itens.Add(new DevolucaoItemInput { ProdutoId = produtoId, TamanhoId = tamanhoId, CertificadoId = certId, Quantidade = qtd });
        }
        if (input.Itens.Count == 0) { Erro("Selecione ao menos um item para devolução."); return Redirect($"/devolucoes/nova?funcionarioId={funcionarioId}&armazemId={armazemId}"); }
        var resultado = await _transacao.RegistrarDevolucaoAsync(input, ct);
        if (resultado.Ok)
        {
            await Audit.RegistrarAsync("Criar", "Devolucao", resultado.Id?.ToString(), resultado.Mensagem);
            Ok(resultado.Mensagem ?? "Devolução registrada com sucesso.");
            return Redirect("/devolucoes");
        }
        Erro(resultado.Mensagem ?? "Não foi possível registrar a devolução.");
        return Redirect($"/devolucoes/nova?funcionarioId={funcionarioId}&armazemId={armazemId}");
    }

    [HttpGet]
    public async Task<IActionResult> Detalhes(Guid id, CancellationToken ct)
    {
        if (!await PodeVer("devolucoes")) return Forbid();
        var d = await Db.Devolucoes.AsNoTracking().Include(x => x.Funcionario).Include(x => x.Armazem)
            .Include(x => x.Itens).ThenInclude(i => i.Produto).Include(x => x.Itens).ThenInclude(i => i.Tamanho)
            .FirstOrDefaultAsync(x => x.Id == id && x.EmpresaId == EmpresaId, ct);
        if (d == null) return NotFound();
        if (!SetorPermitido(d.Funcionario?.SetorId)) return Negar();
        return PartialView("_Detalhes", d);
    }

    [HttpGet]
    public async Task<IActionResult> Exportar(int formato = 1, Guid? funcionarioId = null, Guid? setorId = null, Guid? produtoId = null, Guid? armazemId = null,
        int? status = null, DateOnly? inicio = null, DateOnly? fim = null, string? texto = null, CancellationToken ct = default)
    {
        if (!await PodeVer("devolucoes") && !await PodeVer("relatorios")) return Negar();
        var f = new RelatorioFiltro
        {
            FuncionarioId = funcionarioId, SetorId = setorId, ProdutoId = produtoId, ArmazemId = armazemId, Status = status,
            Inicio = inicio, Fim = fim, Texto = texto, Formato = formato, SetoresPermitidos = Tenant.SetoresPermitidos?.ToList()
        };
        var arquivo = await _exportDados.ExportarAsync(EmpresaId, "devolucoes", f, ct);
        await Audit.RegistrarAsync("Exportar", "Devolucoes", null, $"Exportação de devoluções ({arquivo.NomeArquivo}).");
        return File(arquivo.Bytes, arquivo.ContentType, arquivo.NomeArquivo);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ExportarBackground([FromForm] RelatorioFiltro f, CancellationToken ct)
    {
        if (!await PodeVer("devolucoes") && !await PodeVer("relatorios")) return Negar();
        f.SetoresPermitidos = Tenant.SetoresPermitidos?.ToList();
        var exp = new Exportacao
        {
            EmpresaId = EmpresaId, Tipo = "devolucoes", ParametrosJson = JsonSerializer.Serialize(f), Status = StatusExportacao.Pendente,
            UsuarioId = UserAtual.Id, CriadoEmUtc = Dt.UtcNow
        };
        Db.Exportacoes.Add(exp);
        await Db.SaveChangesAsync(ct);
        _jobs.AgendarExportacao(exp.Id);
        Ok("Exportação agendada. Acompanhe o progresso em Exportações.");
        return Redirect("/exportacoes");
    }
}

public class TrocasController : BaseController
{
    private readonly ITransacaoService _transacao;
    private readonly ExportacaoDadosService _exportDados;

    public TrocasController(AppDbContext db, ITenantContext tenant, ICurrentUser user, IDateTimeProvider dt, IAuditService audit,
        PermissionService perm, IConfiguration cfg, ITransacaoService transacao, ExportacaoDadosService exportDados)
        : base(db, tenant, user, dt, audit, perm, cfg)
    { _transacao = transacao; _exportDados = exportDados; }

    private async Task<TrocasListaVm> MontarListaAsync(RelatorioFiltro f, int pagina, bool relatorio, CancellationToken ct)
    {
        var q = Db.Trocas.AsNoTracking().Include(t => t.Funcionario).ThenInclude(x => x!.Setor).Include(t => t.Armazem)
            .Include(t => t.Itens).ThenInclude(i => i.ProdutoDevolvido).Include(t => t.Itens).ThenInclude(i => i.ProdutoNovo)
            .Where(t => t.EmpresaId == EmpresaId);
        if (f.FuncionarioId.HasValue) q = q.Where(t => t.FuncionarioId == f.FuncionarioId.Value);
        if (f.SetorId.HasValue) q = q.Where(t => t.Funcionario!.SetorId == f.SetorId.Value);
        if (f.ArmazemId.HasValue) q = q.Where(t => t.ArmazemId == f.ArmazemId.Value);
        if (f.ProdutoId.HasValue) q = q.Where(t => t.Itens.Any(i => i.ProdutoDevolvidoId == f.ProdutoId.Value || i.ProdutoNovoId == f.ProdutoId.Value));
        if (!string.IsNullOrWhiteSpace(f.Texto))
        {
            var termo = f.Texto.Trim();
            q = q.Where(x => x.Funcionario!.Nome.Contains(termo) || x.Funcionario.Matricula.Contains(termo));
        }
        if (Tenant.SetoresPermitidos is not null)
        {
            var ids = Tenant.SetoresPermitidos.ToList();
            q = q.Where(x => x.Funcionario!.SetorId != null && ids.Contains(x.Funcionario.SetorId.Value));
        }
        if (f.Inicio.HasValue) { var i = InicioDiaUtc(f.Inicio.Value); q = q.Where(x => x.DataHora >= i); }
        if (f.Fim.HasValue) { var fi = InicioDiaUtc(f.Fim.Value.AddDays(1)); q = q.Where(x => x.DataHora < fi); }
        var total = await q.CountAsync(ct);
        var tp = Math.Max(1, (int)Math.Ceiling(total / 20.0));
        pagina = Math.Clamp(pagina, 1, tp);
        var itens = await q.OrderByDescending(t => t.DataHora).Skip((pagina - 1) * 20).Take(20).ToListAsync(ct);
        return new TrocasListaVm
        {
            Itens = itens, Filtro = f, Pagina = pagina, TotalPaginas = tp, Total = total,
            Opcoes = await FiltrosHelper.OpcoesAsync(Db, EmpresaId, Tenant.SetoresPermitidos, ct),
            EhRelatorio = relatorio,
            Tamanhos = await Db.ProdutoTamanhos.IgnoreQueryFilters().Where(x => x.EmpresaId == EmpresaId).ToDictionaryAsync(x => x.Id, x => x.Nome, ct)
        };
    }

    [HttpGet]
    public async Task<IActionResult> Index([FromQuery] RelatorioFiltro f, int pagina = 1, CancellationToken ct = default)
    {
        if (!await PodeVer("trocas")) return Negar();
        Pagina("Trocas", "Histórico de trocas de EPI", "trocas");
        return View(await MontarListaAsync(f, pagina, false, ct));
    }

    [HttpGet]
    public async Task<IActionResult> Relatorio([FromQuery] RelatorioFiltro f, int pagina = 1, CancellationToken ct = default)
    {
        if (!await PodeVer("relatorios") && !await PodeVer("trocas")) return Negar();
        Pagina("Relatório de Trocas", "Análise de trocas por período, setor, funcionário e produto", "rel-trocas");
        return View("Index", await MontarListaAsync(f, pagina, true, ct));
    }

    private async Task<TrocaNovaVm> MontarNovaAsync(Guid? funcionarioId, Guid? armazemId, CancellationToken ct)
    {
        var funcs = Db.Funcionarios.Include(f => f.Setor).Where(f => f.EmpresaId == EmpresaId && f.Situacao != SituacaoFuncionario.Desligado);
        if (Tenant.SetoresPermitidos is not null)
        {
            var ids = Tenant.SetoresPermitidos.ToList();
            funcs = funcs.Where(f => f.SetorId != null && ids.Contains(f.SetorId.Value));
        }
        // BUG-118: candidatos a supervisor da R03 na troca (mesma regra da retirada).
        // BUG-137: só quem tem ponto_entrega Editar (mesmo critério de ValidarSupervisorR03Async).
        var supervisores = await (from u in Db.Users.AsNoTracking()
            where u.EmpresaId == EmpresaId && u.Ativo && u.TipoEscopo == TipoEscopoUsuario.Empresa
                && u.NivelAcessoId != null
                && Db.NiveisAcessoPermissoes.Any(p => p.EmpresaId == EmpresaId && p.NivelAcessoId == u.NivelAcessoId.Value && p.Entidade == "ponto_entrega" && p.Editar)
            orderby u.NomeExibicao
            select new SupervisorOpcao(u.Id, u.NomeExibicao ?? u.Email ?? u.UserName ?? "Supervisor")).ToListAsync(ct);
        var vm = new TrocaNovaVm
        {
            Supervisores = supervisores,
            Funcionarios = await funcs.OrderBy(f => f.Nome).ToListAsync(ct),
            Armazens = await Db.Armazens.Where(a => a.EmpresaId == EmpresaId && a.Ativo).OrderBy(a => a.Nome).ToListAsync(ct),
            FuncionarioId = funcionarioId, ArmazemId = armazemId,
            Produtos = await Db.Produtos.Include(p => p.Tamanhos).Include(p => p.Certificados).Where(p => p.EmpresaId == EmpresaId && p.Ativo).OrderBy(p => p.Nome).ToListAsync(ct)
        };
        if (vm.ArmazemId == null && vm.Armazens.Count > 0) vm.ArmazemId = vm.Armazens[0].Id;
        if (!funcionarioId.HasValue) return vm;
        var func = await Db.Funcionarios.FirstOrDefaultAsync(f => f.Id == funcionarioId.Value && f.EmpresaId == EmpresaId, ct);
        if (func == null) { vm.Erro = "Funcionário não encontrado."; return vm; }
        if (!SetorPermitido(func.SetorId)) { vm.Erro = "Funcionário fora dos setores permitidos para o seu nível de acesso."; return vm; }
        vm.Funcionario = func;
        vm.ItensElegiveis = await FiltrosHelper.ElegiveisAsync(Db, EmpresaId, func.Id, ct);
        return vm;
    }

    [HttpGet]
    public async Task<IActionResult> Nova(Guid? funcionarioId, Guid? armazemId, CancellationToken ct)
    {
        if (!await PodeEditar("trocas")) return Negar();
        // BUG-138: com confirmação obrigatória a troca web já é bloqueada aqui (antes só no POST,
        // depois de o operador preencher a tela inteira).
        if (await Db.ConfiguracoesBiometria.AnyAsync(c => c.EmpresaId == EmpresaId && c.ExigirConfirmacao, ct))
        {
            Erro("Esta empresa exige confirmação no Ponto de Entrega. A troca pela web está bloqueada.");
            return Redirect("/trocas");
        }
        Pagina("Nova troca", "Registre a troca de um EPI retirado por outro produto ou tamanho", "trocas");
        return View(await MontarNovaAsync(funcionarioId, armazemId, ct));
    }

    [HttpPost]
    // BUG-105/BUG-125: contenção própria das transações (separada do login); BUG-106: troca bloqueada com confirmação obrigatória.
    [EnableRateLimiting("transacoes")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Registrar(Guid funcionarioId, Guid armazemId, string? observacao, IFormCollection form, CancellationToken ct)
    {
        if (!await PodeEditar("trocas")) return Negar();
        if (await Db.ConfiguracoesBiometria.AnyAsync(c => c.EmpresaId == EmpresaId && c.ExigirConfirmacao, ct))
        {
            Erro("Esta empresa exige confirmação no Ponto de Entrega. A troca pela web está bloqueada.");
            return Redirect($"/trocas/nova?funcionarioId={funcionarioId}&armazemId={armazemId}");
        }
        if (!await FuncionarioNoEscopoAsync(funcionarioId, ct)) return Negar();
        var input = new TrocaInput
        {
            FuncionarioId = funcionarioId, ArmazemId = armazemId,
            Observacao = string.IsNullOrWhiteSpace(observacao) ? null : observacao.Trim(),
            ChaveIdempotencia = Guid.TryParse(form["idempotencyKey"], out var chaveTro) ? chaveTro : null
        };
        foreach (var idx in form["sel"].Where(v => !string.IsNullOrWhiteSpace(v)))
        {
            if (!Guid.TryParse(form[$"devProduto_{idx}"], out var devProdutoId)) continue;
            var devTamanhoId = Guid.TryParse(form[$"devTamanho_{idx}"], out var dt) ? dt : Guid.Empty;
            Guid? devCertId = Guid.TryParse(form[$"devCertificado_{idx}"], out var dc) ? dc : null;
            // BUG-135: linha marcada sem produto/tamanho novo é erro visível (antes era ignorada em silêncio).
            if (!Guid.TryParse(form[$"novoProduto_{idx}"], out var novoProdutoId) || novoProdutoId == Guid.Empty
                || !Guid.TryParse(form[$"novoTamanho_{idx}"], out var novoTamanhoId) || novoTamanhoId == Guid.Empty)
            {
                Erro("Selecione o produto novo e o tamanho para cada item marcado.");
                return Redirect($"/trocas/nova?funcionarioId={funcionarioId}&armazemId={armazemId}");
            }
            Guid? novoCertId = Guid.TryParse(form[$"novoCertificado_{idx}"], out var nc) ? nc : null;
            var qtd = QuantidadeParse.Tentar(form[$"quantidade_{idx}"], out var q) ? q : 0m;
            // BUG-118: R03 na troca (supervisor/senha/motivo) + "o novo tamanho passa a ser o fixado".
            var aut = form[$"autorizado_{idx}"].ToString();
            var autorizado = aut is "true" or "on" or "1";
            Guid? supId = Guid.TryParse(form[$"supervisor_{idx}"], out var s) ? s : null;
            var fixarTxt = form[$"fixarTamanho_{idx}"].ToString();
            var fixar = fixarTxt is "true" or "on" or "1";
            input.Itens.Add(new TrocaItemInput
            {
                ProdutoDevolvidoId = devProdutoId, TamanhoDevolvidoId = devTamanhoId, CertificadoDevolvidoId = devCertId,
                ProdutoNovoId = novoProdutoId, TamanhoNovoId = novoTamanhoId, CertificadoNovoId = novoCertId, Quantidade = qtd,
                TamanhoAutorizado = autorizado, AutorizadoPor = form[$"autorizadoPor_{idx}"],
                MotivoAutorizacao = form[$"motivo_{idx}"], SupervisorUsuarioId = supId,
                SupervisorSenha = form[$"supervisorSenha_{idx}"], FixarTamanho = fixar
            });
        }
        if (input.Itens.Count == 0) { Erro("Selecione ao menos um item para troca."); return Redirect($"/trocas/nova?funcionarioId={funcionarioId}&armazemId={armazemId}"); }
        var resultado = await _transacao.RegistrarTrocaAsync(input, ct);
        if (resultado.Ok)
        {
            await Audit.RegistrarAsync("Criar", "Troca", resultado.Id?.ToString(), resultado.Mensagem);
            Ok(resultado.Mensagem ?? "Troca registrada com sucesso.");
            return Redirect("/trocas");
        }
        Erro(resultado.Mensagem ?? "Não foi possível registrar a troca.");
        return Redirect($"/trocas/nova?funcionarioId={funcionarioId}&armazemId={armazemId}");
    }

    [HttpGet]
    public async Task<IActionResult> Detalhes(Guid id, CancellationToken ct)
    {
        if (!await PodeVer("trocas")) return Forbid();
        var t = await Db.Trocas.AsNoTracking().Include(x => x.Funcionario).Include(x => x.Armazem)
            .Include(x => x.Itens).ThenInclude(i => i.ProdutoDevolvido).Include(x => x.Itens).ThenInclude(i => i.ProdutoNovo)
            .FirstOrDefaultAsync(x => x.Id == id && x.EmpresaId == EmpresaId, ct);
        if (t == null) return NotFound();
        if (!SetorPermitido(t.Funcionario?.SetorId)) return Negar();
        ViewBag.Tamanhos = await Db.ProdutoTamanhos.IgnoreQueryFilters().Where(x => x.EmpresaId == EmpresaId).ToDictionaryAsync(x => x.Id, x => x.Nome, ct);
        return PartialView("_Detalhes", t);
    }

    [HttpGet]
    public async Task<IActionResult> Exportar(int formato = 1, Guid? funcionarioId = null, Guid? setorId = null, Guid? produtoId = null, Guid? armazemId = null,
        DateOnly? inicio = null, DateOnly? fim = null, string? texto = null, CancellationToken ct = default)
    {
        if (!await PodeVer("trocas") && !await PodeVer("relatorios")) return Negar();
        var f = new RelatorioFiltro
        {
            FuncionarioId = funcionarioId, SetorId = setorId, ProdutoId = produtoId, ArmazemId = armazemId,
            Inicio = inicio, Fim = fim, Texto = texto, Formato = formato, SetoresPermitidos = Tenant.SetoresPermitidos?.ToList()
        };
        var arquivo = await _exportDados.ExportarAsync(EmpresaId, "trocas", f, ct);
        await Audit.RegistrarAsync("Exportar", "Trocas", null, $"Exportação de trocas ({arquivo.NomeArquivo}).");
        return File(arquivo.Bytes, arquivo.ContentType, arquivo.NomeArquivo);
    }
}
