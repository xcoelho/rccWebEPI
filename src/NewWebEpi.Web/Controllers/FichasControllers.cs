using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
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

public class FichasController : BaseController
{
    private readonly FichaService _fichas;
    private readonly IFileStorageService _storage;
    private readonly IJobScheduler _jobs;
    private readonly WebhookDispatcher _webhooks;

    public FichasController(AppDbContext db, ITenantContext tenant, ICurrentUser user, IDateTimeProvider dt, IAuditService audit,
        PermissionService perm, IConfiguration cfg, FichaService fichas, IFileStorageService storage, IJobScheduler jobs, WebhookDispatcher webhooks)
        : base(db, tenant, user, dt, audit, perm, cfg)
    { _fichas = fichas; _storage = storage; _jobs = jobs; _webhooks = webhooks; }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        if (!await PodeVer("modelos_ficha")) return Negar();
        Pagina("Modelos de Ficha", "Modelos de ficha de controle de EPI com editor visual e PDF", "fichas");
        var modelos = await Db.ModelosFicha.Include(m => m.Secoes).Where(m => m.EmpresaId == EmpresaId).OrderByDescending(m => m.Padrao).ThenBy(m => m.Nome).ToListAsync(ct);
        ViewBag.PodeEditar = await PodeEditar("modelos_ficha");
        ViewBag.Emitidas = await Db.FichasEmitidas.Where(f => f.EmpresaId == EmpresaId).GroupBy(f => f.ModeloId).Select(g => new { g.Key, Total = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Total, ct);
        return View(modelos);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Novo(string nome, CancellationToken ct)
    {
        if (!await PodeEditar("modelos_ficha")) return Negar();
        nome = (nome ?? "").Trim();
        if (nome.Length == 0 || nome.Length > 120) { Erro("Informe um nome de 1 a 120 caracteres para o modelo."); return Redirect("/fichas"); }
        if (await Db.ModelosFicha.AnyAsync(m => m.EmpresaId == EmpresaId && m.Nome.ToLower() == nome.ToLower(), ct)) { Erro("Já existe um modelo com este nome."); return Redirect("/fichas"); }
        var baseModelo = await Db.ModelosFicha.Include(m => m.Secoes).FirstOrDefaultAsync(m => m.EmpresaId == EmpresaId && m.Padrao, ct)
                         ?? await Db.ModelosFicha.Include(m => m.Secoes).FirstOrDefaultAsync(m => m.EmpresaId == EmpresaId, ct);
        var modelo = new ModeloFicha
        {
            EmpresaId = EmpresaId, Nome = nome, Titulo = baseModelo?.Titulo ?? "Ficha de Controle de EPI",
            Pagina = baseModelo?.Pagina ?? "A4", Orientacao = baseModelo?.Orientacao ?? "Portrait",
            MargemSuperior = baseModelo?.MargemSuperior ?? 36, MargemInferior = baseModelo?.MargemInferior ?? 36, MargemLateral = baseModelo?.MargemLateral ?? 36,
            CorPrimaria = baseModelo?.CorPrimaria ?? "#127a3c", CorSecundaria = baseModelo?.CorSecundaria ?? "#10273d", Fonte = baseModelo?.Fonte ?? "Arial", Padrao = false
        };
        if (baseModelo != null)
        {
            var ordem = 1;
            foreach (var s in baseModelo.Secoes.OrderBy(x => x.Ordem))
                modelo.Secoes.Add(new ModeloFichaSecao { EmpresaId = EmpresaId, ModeloId = modelo.Id, Ordem = ordem++, Tipo = s.Tipo, OpcoesJson = s.OpcoesJson });
        }
        else
        {
            modelo.Secoes.Add(new ModeloFichaSecao { EmpresaId = EmpresaId, ModeloId = modelo.Id, Ordem = 1, Tipo = TipoSecaoFicha.Cabecalho, OpcoesJson = "{\"titulo\":\"Ficha de Controle de EPI\",\"mostrarLogo\":true,\"mostrarCodigo\":true}" });
            modelo.Secoes.Add(new ModeloFichaSecao { EmpresaId = EmpresaId, ModeloId = modelo.Id, Ordem = 2, Tipo = TipoSecaoFicha.DadosFuncionario, OpcoesJson = "{\"campos\":[\"nome\",\"matricula\",\"funcao\",\"setor\",\"centro_custo\",\"data_admissao\"]}" });
            modelo.Secoes.Add(new ModeloFichaSecao { EmpresaId = EmpresaId, ModeloId = modelo.Id, Ordem = 3, Tipo = TipoSecaoFicha.TabelaTransacoes, OpcoesJson = "{\"colunas\":[\"produto\",\"codigo\",\"tamanho\",\"certificado\",\"data\",\"tempo_max\",\"local\",\"autorizacao\"],\"tipos\":[\"retirada\",\"devolucao\",\"troca\"],\"agrupado\":false,\"ordenacao\":\"data_desc\",\"mostrarHorario\":true,\"mostrarRotulos\":true}" });
            modelo.Secoes.Add(new ModeloFichaSecao { EmpresaId = EmpresaId, ModeloId = modelo.Id, Ordem = 4, Tipo = TipoSecaoFicha.Assinatura, OpcoesJson = "{\"assinantes\":[\"funcionario\",\"supervisor\"],\"rotuloFuncionario\":\"Assinatura do Funcionário\",\"rotuloSupervisor\":\"Assinatura do Supervisor\",\"mostrarData\":true,\"novaPagina\":false}" });
        }
        Db.ModelosFicha.Add(modelo);
        await Db.SaveChangesAsync(ct);
        await Audit.RegistrarAsync("Criar", "ModeloFicha", modelo.Id.ToString(), $"Modelo de ficha {nome} criado.");
        Ok("Modelo criado.");
        return Redirect($"/fichas/{modelo.Id}/editor");
    }

    private async Task<ModeloFicha?> CarregarModeloAsync(Guid id, CancellationToken ct)
        => await Db.ModelosFicha.Include(m => m.Secoes).FirstOrDefaultAsync(m => m.Id == id && m.EmpresaId == EmpresaId, ct);

    [HttpGet("/fichas/{id:guid}/editor")]
    public async Task<IActionResult> Editor(Guid id, CancellationToken ct)
    {
        if (!await PodeVer("modelos_ficha")) return Negar();
        var modelo = await CarregarModeloAsync(id, ct);
        if (modelo == null) return NotFound();
        Pagina("Editor de Ficha", $"Modelo: {modelo.Nome}", "fichas");
        ViewBag.PodeEditar = await PodeEditar("modelos_ficha");
        var secoes = modelo.Secoes.OrderBy(s => s.Ordem).Select(s => new
        {
            id = s.Id.ToString(), tipo = (int)s.Tipo, ordem = s.Ordem,
            opcoes = string.IsNullOrWhiteSpace(s.OpcoesJson) ? "{}" : s.OpcoesJson
        });
        return View(new FichaEditorVm { Modelo = modelo, SecoesJson = JsonSerializer.Serialize(secoes) });
    }

    [HttpPost("/fichas/{id:guid}/editor")]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(8 * 1024 * 1024)]
    public async Task<IActionResult> Salvar(Guid id, string nome, string titulo, string pagina, string orientacao, int margemSuperior, int margemInferior,
        int margemLateral, string corPrimaria, string corSecundaria, string fonte, string? secoesJson, IFormFile? logo, CancellationToken ct)
    {
        if (!await PodeEditar("modelos_ficha")) return Negar();
        var modelo = await CarregarModeloAsync(id, ct);
        if (modelo == null) return NotFound();
        nome = (nome ?? "").Trim(); titulo = (titulo ?? "").Trim();
        if (nome.Length == 0 || nome.Length > 120) { Erro("Informe um nome de 1 a 120 caracteres."); return Redirect($"/fichas/{id}/editor"); }
        if (titulo.Length == 0 || titulo.Length > 150) { Erro("Informe um título de 1 a 150 caracteres."); return Redirect($"/fichas/{id}/editor"); }
        if (await Db.ModelosFicha.AnyAsync(m => m.EmpresaId == EmpresaId && m.Id != id && m.Nome.ToLower() == nome.ToLower(), ct)) { Erro("Já existe um modelo com este nome."); return Redirect($"/fichas/{id}/editor"); }
        var novaSecoes = new List<ModeloFichaSecao>();
        try
        {
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(secoesJson) ? "[]" : secoesJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Array) throw new InvalidOperationException("Formato de seções inválido.");
            var ordem = 1;
            foreach (var el in doc.RootElement.EnumerateArray())
            {
                if (!el.TryGetProperty("tipo", out var tipoEl) || !tipoEl.TryGetInt32(out var tipoInt) || !Enum.IsDefined(typeof(TipoSecaoFicha), tipoInt))
                    throw new InvalidOperationException("Tipo de seção inválido.");
                string opcoesJson = "{}";
                if (el.TryGetProperty("opcoes", out var opEl))
                {
                    if (opEl.ValueKind == JsonValueKind.String)
                    {
                        var txt = opEl.GetString();
                        if (!string.IsNullOrWhiteSpace(txt)) { using var _ = JsonDocument.Parse(txt); opcoesJson = txt; }
                    }
                    else if (opEl.ValueKind is JsonValueKind.Object or JsonValueKind.Array)
                    {
                        opcoesJson = opEl.GetRawText();
                    }
                }
                if (opcoesJson.Length > 8000) throw new InvalidOperationException("Opções da seção excedem o limite.");
                novaSecoes.Add(new ModeloFichaSecao { EmpresaId = EmpresaId, ModeloId = id, Ordem = ordem++, Tipo = (TipoSecaoFicha)tipoInt, OpcoesJson = opcoesJson });
            }
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            Erro("Não foi possível salvar as seções: " + ex.Message);
            return Redirect($"/fichas/{id}/editor");
        }
        if (novaSecoes.Count == 0) { Erro("Adicione ao menos uma seção ao modelo."); return Redirect($"/fichas/{id}/editor"); }
        if (novaSecoes.Count > 30) { Erro("O modelo permite no máximo 30 seções."); return Redirect($"/fichas/{id}/editor"); }

        if (logo != null && logo.Length > 0)
        {
            var erroImg = ArquivoValidacao.ValidarImagem(logo);
            if (erroImg != null) { Erro(erroImg); return Redirect($"/fichas/{id}/editor"); }
            await using var ms = new MemoryStream();
            await logo.CopyToAsync(ms, ct);
            var ext = Path.GetExtension(logo.FileName).ToLowerInvariant();
            ms.Position = 0;
            var key = await _storage.SalvarAsync(EmpresaId, "fichas", ms, ext == ".png" ? ".png" : ".jpg", ct);
            if (!string.IsNullOrWhiteSpace(modelo.LogoStorageKey)) { try { await _storage.ExcluirAsync(modelo.LogoStorageKey, ct); } catch { } }
            modelo.LogoStorageKey = key;
        }

        string Cor(string? c, string padrao) => !string.IsNullOrWhiteSpace(c) && Regex.IsMatch(c.Trim(), "^#[0-9a-fA-F]{6}$") ? c.Trim().ToLowerInvariant() : padrao;
        modelo.Nome = nome; modelo.Titulo = titulo;
        modelo.Pagina = pagina is "A4" or "Letter" ? pagina : "A4";
        modelo.Orientacao = orientacao is "Landscape" or "Portrait" ? orientacao : "Portrait";
        modelo.MargemSuperior = Math.Clamp(margemSuperior, 0, 150); modelo.MargemInferior = Math.Clamp(margemInferior, 0, 150); modelo.MargemLateral = Math.Clamp(margemLateral, 0, 150);
        modelo.CorPrimaria = Cor(corPrimaria, "#127a3c"); modelo.CorSecundaria = Cor(corSecundaria, "#10273d");
        modelo.Fonte = new[] { "Arial", "Helvetica", "Times New Roman", "Courier New", "Georgia", "Verdana", "Tahoma" }.Contains(fonte) ? fonte : "Arial";
        modelo.AtualizadoEmUtc = Dt.UtcNow;

        await using var tx = await Db.Database.BeginTransactionAsync(ct);
        if (modelo.Secoes.Count > 0)
        {
            Db.ModeloFichaSecoes.RemoveRange(modelo.Secoes);
            await Db.SaveChangesAsync(ct);
        }
        Db.ModeloFichaSecoes.AddRange(novaSecoes);
        await Db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        await Audit.RegistrarAsync("Atualizar", "ModeloFicha", id.ToString(), $"Modelo de ficha {nome} atualizado ({novaSecoes.Count} seções).");
        Ok("Modelo salvo com sucesso.");
        return Redirect($"/fichas/{id}/editor");
    }

    [HttpPost("/fichas/{id:guid}/excluir")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Excluir(Guid id, CancellationToken ct)
    {
        if (!await PodeEditar("modelos_ficha")) return Negar();
        var modelo = await CarregarModeloAsync(id, ct);
        if (modelo == null) return NotFound();
        if (await Db.ModelosFicha.CountAsync(m => m.EmpresaId == EmpresaId, ct) <= 1) { Erro("Não é possível excluir o único modelo da empresa."); return Redirect("/fichas"); }
        if (modelo.Padrao) { Erro("Defina outro modelo como padrão antes de excluir este."); return Redirect("/fichas"); }
        Db.ModeloFichaSecoes.RemoveRange(modelo.Secoes);
        await Db.SaveChangesAsync(ct);
        Db.ModelosFicha.Remove(modelo);
        await Db.SaveChangesAsync(ct);
        if (!string.IsNullOrWhiteSpace(modelo.LogoStorageKey)) { try { await _storage.ExcluirAsync(modelo.LogoStorageKey, ct); } catch { } }
        await Audit.RegistrarAsync("Excluir", "ModeloFicha", id.ToString(), $"Modelo de ficha {modelo.Nome} excluído.");
        Ok("Modelo excluído.");
        return Redirect("/fichas");
    }

    [HttpPost("/fichas/{id:guid}/definir-padrao")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DefinirPadrao(Guid id, CancellationToken ct)
    {
        if (!await PodeEditar("modelos_ficha")) return Negar();
        var modelo = await CarregarModeloAsync(id, ct);
        if (modelo == null) return NotFound();
        await using var tx = await Db.Database.BeginTransactionAsync(ct);
        var todos = await Db.ModelosFicha.Where(m => m.EmpresaId == EmpresaId && m.Padrao).ToListAsync(ct);
        foreach (var m in todos) m.Padrao = false;
        await Db.SaveChangesAsync(ct);
        modelo.Padrao = true;
        modelo.AtualizadoEmUtc = Dt.UtcNow;
        await Db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        await Audit.RegistrarAsync("DefinirPadrao", "ModeloFicha", id.ToString(), $"Modelo {modelo.Nome} definido como padrão.");
        Ok("Modelo definido como padrão.");
        return Redirect("/fichas");
    }

    private async Task<Guid?> EscolherFuncionarioAsync(Guid? funcionarioId, CancellationToken ct)
    {
        if (funcionarioId.HasValue)
        {
            var setorIdFunc = await Db.Funcionarios.Where(f => f.Id == funcionarioId && f.EmpresaId == EmpresaId).Select(f => (Guid?)f.SetorId).FirstOrDefaultAsync(ct);
            if (await Db.Funcionarios.AnyAsync(f => f.Id == funcionarioId && f.EmpresaId == EmpresaId, ct) && SetorPermitido(setorIdFunc)) return funcionarioId;
        }
        var comMovQ = Db.Retiradas.Where(r => r.EmpresaId == EmpresaId);
        if (Tenant.SetoresPermitidos is not null)
        {
            var ids = Tenant.SetoresPermitidos.ToList();
            comMovQ = comMovQ.Where(r => r.Funcionario!.SetorId != null && ids.Contains(r.Funcionario.SetorId.Value));
        }
        var comMov = await comMovQ.Select(r => (Guid?)r.FuncionarioId).FirstOrDefaultAsync(ct);
        if (comMov.HasValue) return comMov;
        var funcsQ = Db.Funcionarios.Where(f => f.EmpresaId == EmpresaId);
        if (Tenant.SetoresPermitidos is not null)
        {
            var ids = Tenant.SetoresPermitidos.ToList();
            funcsQ = funcsQ.Where(f => f.SetorId != null && ids.Contains(f.SetorId.Value));
        }
        return await funcsQ.OrderBy(f => f.Nome).Select(f => (Guid?)f.Id).FirstOrDefaultAsync(ct);
    }

    [HttpGet("/fichas/{id:guid}/teste-pdf")]
    public async Task<IActionResult> TestePdf(Guid id, Guid? funcionarioId, CancellationToken ct)
    {
        if (!await PodeVer("modelos_ficha")) return Negar();
        if (await CarregarModeloAsync(id, ct) == null) return NotFound();
        if (funcionarioId.HasValue)
        {
            var f = await Db.Funcionarios.FirstOrDefaultAsync(x => x.Id == funcionarioId && x.EmpresaId == EmpresaId, ct);
            if (f == null) return NotFound();
            if (!SetorPermitido(f.SetorId)) return Negar();
        }
        var funcId = await EscolherFuncionarioAsync(funcionarioId, ct);
        if (!funcId.HasValue) { Erro("Cadastre ao menos um funcionário para gerar o PDF de teste."); return Redirect($"/fichas/{id}/editor"); }
        try
        {
            var gerada = await _fichas.GerarAsync(EmpresaId, funcId.Value, id, null, null, UserAtual.Id, BaseUrl, emitir: false, ct);
            await Audit.RegistrarAsync("GerarTeste", "ModeloFicha", id.ToString(), "PDF de teste gerado pelo editor.");
            return File(gerada.Pdf, "application/pdf");
        }
        catch (InvalidOperationException ex) { Erro(ex.Message); return Redirect($"/fichas/{id}/editor"); }
    }

    [HttpGet]
    public async Task<IActionResult> Emitir(CancellationToken ct)
    {
        if (!await PodeVer("modelos_ficha") && !await PodeVer("funcionarios")) return Negar();
        Pagina("Emitir Ficha", "Gere a ficha de controle de EPI em PDF para um funcionário", "fichas-emitir");
        // BUG-127: ficha é documento histórico — lista também inativos/desligados (com rótulo).
        var funcs = Db.Funcionarios.Where(f => f.EmpresaId == EmpresaId);
        if (Tenant.SetoresPermitidos is not null)
        {
            var ids = Tenant.SetoresPermitidos.ToList();
            funcs = funcs.Where(f => f.SetorId != null && ids.Contains(f.SetorId.Value));
        }
        ViewBag.Funcionarios = await funcs.OrderBy(f => f.Nome).ToListAsync(ct);
        ViewBag.Modelos = await Db.ModelosFicha.Where(m => m.EmpresaId == EmpresaId).OrderByDescending(m => m.Padrao).ThenBy(m => m.Nome).ToListAsync(ct);
        // BUG-134: a lista de últimas emitidas também respeita os setores permitidos do nível.
        var emitidasQ = Db.FichasEmitidas.IgnoreQueryFilters().AsNoTracking().Include(f => f.Funcionario).Where(f => f.EmpresaId == EmpresaId);
        if (Tenant.SetoresPermitidos is { } permitidosEm)
        {
            var idsEm = permitidosEm.ToList();
            emitidasQ = emitidasQ.Where(f => f.Funcionario != null && f.Funcionario.SetorId != null && idsEm.Contains(f.Funcionario.SetorId.Value));
        }
        ViewBag.Emitidas = await emitidasQ.OrderByDescending(f => f.EmitidoEmUtc).Take(10).ToListAsync(ct);
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Emitir(Guid funcionarioId, Guid? modeloId, DateOnly? inicio, DateOnly? fim, bool baixar = false, CancellationToken ct = default)
    {
        if (!await PodeEditar("modelos_ficha")) return Negar();
        var func = await Db.Funcionarios.FirstOrDefaultAsync(f => f.Id == funcionarioId && f.EmpresaId == EmpresaId, ct);
        if (func == null) { Erro("Funcionário não encontrado."); return Redirect("/fichas/emitir"); }
        if (!SetorPermitido(func.SetorId)) return Negar();
        try
        {
            var gerada = await _fichas.GerarAsync(EmpresaId, funcionarioId, modeloId, inicio, fim, UserAtual.Id, BaseUrl, emitir: true, ct);
            await Audit.RegistrarAsync("EmitirFicha", "FichaEmitida", gerada.Id.ToString(), $"Ficha emitida (código {gerada.CodigoVerificacao}).");
            try
            {
                await _webhooks.EnviarAsync(EmpresaId, "ficha.emitida", new { fichaId = gerada.Id, codigo = gerada.CodigoVerificacao, funcionarioId, matricula = func.Matricula }, ct);
            }
            catch { }
            if (baixar) return File(gerada.Pdf, "application/pdf", gerada.NomeArquivo);
            return File(gerada.Pdf, "application/pdf");
        }
        catch (InvalidOperationException ex)
        {
            Erro(ex.Message);
            return Redirect("/fichas/emitir");
        }
    }

    [HttpGet]
    public async Task<IActionResult> Lote(CancellationToken ct)
    {
        if (!await PodeVer("modelos_ficha") && !await PodeVer("funcionarios")) return Negar();
        Pagina("Fichas em Lote", "Gere fichas em PDF para vários funcionários em um arquivo ZIP", "fichas-lote");
        // BUG-127: inclui inativos/desligados na seleção (o lote com filtro de setor respeita "incluirInativos").
        var funcs = Db.Funcionarios.Where(f => f.EmpresaId == EmpresaId);
        if (Tenant.SetoresPermitidos is not null) { var ids = Tenant.SetoresPermitidos.ToList(); funcs = funcs.Where(f => f.SetorId != null && ids.Contains(f.SetorId.Value)); }
        ViewBag.Funcionarios = await funcs.OrderBy(f => f.Nome).ToListAsync(ct);
        var setoresQ = Db.Setores.Where(s => s.EmpresaId == EmpresaId);
        if (Tenant.SetoresPermitidos is not null)
        {
            var ids = Tenant.SetoresPermitidos.ToList();
            setoresQ = setoresQ.Where(s => ids.Contains(s.Id));
        }
        ViewBag.Setores = await setoresQ.OrderBy(s => s.Nome).ToListAsync(ct);
        ViewBag.Modelos = await Db.ModelosFicha.Where(m => m.EmpresaId == EmpresaId).OrderByDescending(m => m.Padrao).ThenBy(m => m.Nome).ToListAsync(ct);
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Lote(Guid? modeloId, Guid? setorId, DateOnly? inicio, DateOnly? fim, bool incluirInativos, bool gerarSemMovimentacoes, Guid[]? funcionarioIds, CancellationToken ct = default)
    {
        if (!await PodeEditar("modelos_ficha")) return Negar();
        if (setorId.HasValue && Tenant.SetoresPermitidos is not null && !Tenant.SetoresPermitidos.Contains(setorId.Value)) { Erro("Setor não permitido para o seu nível de acesso."); return Redirect("/fichas/lote"); }
        var f = new RelatorioFiltro
        {
            ModeloId = modeloId, SetorId = setorId, Inicio = inicio, Fim = fim, IncluirInativos = incluirInativos, GerarSemMovimentacoes = gerarSemMovimentacoes,
            FuncionarioIds = funcionarioIds is { Length: > 0 } ? funcionarioIds.ToList() : null,
            SetoresPermitidos = Tenant.SetoresPermitidos?.ToList()
        };
        var exp = new Exportacao
        {
            EmpresaId = EmpresaId, Tipo = "fichas_zip", ParametrosJson = JsonSerializer.Serialize(f), Status = StatusExportacao.Pendente,
            UsuarioId = UserAtual.Id, CriadoEmUtc = Dt.UtcNow
        };
        Db.Exportacoes.Add(exp);
        await Db.SaveChangesAsync(ct);
        _jobs.AgendarLoteFichas(exp.Id);
        await Audit.RegistrarAsync("AgendarLoteFichas", "Exportacao", exp.Id.ToString(), "Lote de fichas agendado.");
        Ok("Lote de fichas agendado. O ZIP com os PDFs e o relatório de motivos ficará disponível em Exportações.");
        return Redirect("/exportacoes");
    }

    [HttpGet]
    public async Task<IActionResult> Emitidas(Guid? funcionarioId, Guid? modeloId, DateOnly? inicio, DateOnly? fim, int pagina = 1, CancellationToken ct = default)
    {
        if (!await PodeVer("modelos_ficha") && !await PodeVer("funcionarios")) return Negar();
        Pagina("Fichas Emitidas", "Histórico de fichas geradas com código de verificação e hash", "fichas-emitidas");
        var q = Db.FichasEmitidas.IgnoreQueryFilters().AsNoTracking().Include(f => f.Funcionario).Where(f => f.EmpresaId == EmpresaId);
        if (Tenant.SetoresPermitidos is not null)
        {
            var permitidos = Tenant.SetoresPermitidos.ToList();
            q = q.Where(f => f.Funcionario != null && f.Funcionario.SetorId != null && permitidos.Contains(f.Funcionario.SetorId.Value));
        }
        if (funcionarioId.HasValue) q = q.Where(f => f.FuncionarioId == funcionarioId.Value);
        if (modeloId.HasValue) q = q.Where(f => f.ModeloId == modeloId.Value);
        if (inicio.HasValue) { var i = InicioDiaUtc(inicio.Value); q = q.Where(f => f.EmitidoEmUtc >= i); }
        if (fim.HasValue) { var fi = InicioDiaUtc(fim.Value.AddDays(1)); q = q.Where(f => f.EmitidoEmUtc < fi); }
        var total = await q.CountAsync(ct);
        var tp = Math.Max(1, (int)Math.Ceiling(total / 20.0));
        pagina = Math.Clamp(pagina, 1, tp);
        var vm = new FichasEmitidasVm
        {
            Itens = await q.OrderByDescending(f => f.EmitidoEmUtc).Skip((pagina - 1) * 20).Take(20).ToListAsync(ct),
            Pagina = pagina, TotalPaginas = tp, Total = total,
            Modelos = await Db.ModelosFicha.IgnoreQueryFilters().Where(m => m.EmpresaId == EmpresaId).ToDictionaryAsync(m => m.Id, m => m.Nome, ct)
        };
        var funcsEmitidas = Db.Funcionarios.IgnoreQueryFilters().AsNoTracking().Where(f => f.EmpresaId == EmpresaId);
        if (Tenant.SetoresPermitidos is not null)
        {
            var ids = Tenant.SetoresPermitidos.ToList();
            funcsEmitidas = funcsEmitidas.Where(f => f.SetorId != null && ids.Contains(f.SetorId.Value));
        }
        ViewBag.Funcionarios = await funcsEmitidas.OrderBy(f => f.Nome).ToListAsync(ct);
        ViewBag.Filtro = new { funcionarioId, modeloId, inicio, fim };
        return View(vm);
    }

    [HttpGet("/fichas/download/{id:guid}")]
    public async Task<IActionResult> Download(Guid id, CancellationToken ct)
    {
        if (!await PodeVer("modelos_ficha") && !await PodeVer("funcionarios") && !await PodeVer("relatorios")) return Negar();
        var ficha = await Db.FichasEmitidas.AsNoTracking().FirstOrDefaultAsync(f => f.Id == id && f.EmpresaId == EmpresaId, ct);
        if (ficha == null || string.IsNullOrWhiteSpace(ficha.StorageKey) || !await _storage.ExisteAsync(ficha.StorageKey, ct)) return NotFound();
        var funcionario = await Db.Funcionarios.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(f => f.Id == ficha.FuncionarioId && f.EmpresaId == EmpresaId, ct);
        if (!SetorPermitido(funcionario?.SetorId)) return Negar();
        var bytes = await _storage.LerAsync(ficha.StorageKey, ct);
        return File(bytes, "application/pdf", $"ficha-{ficha.CodigoVerificacao}.pdf");
    }
}

[AllowAnonymous]
public class FichasPublicController : Controller
{
    private readonly AppDbContext _db;
    private readonly ITenantContext _tenant;
    public FichasPublicController(AppDbContext db, ITenantContext tenant) { _db = db; _tenant = tenant; }

    [HttpGet("/fichas/verificar/{codigo}")]
    [EnableRateLimiting("publica")]
    public async Task<IActionResult> Verificar(string codigo, CancellationToken ct)
    {
        ViewBag.Empresa = _tenant.NomeEmpresa;
        ViewBag.Logo = _tenant.LogoStorageKey;
        ViewBag.Codigo = codigo;
        if (_tenant.EmpresaId == null) return View(viewName: "Verificar", model: null);
        var c = (codigo ?? "").Trim().ToUpperInvariant();
        var ficha = await _db.FichasEmitidas.IgnoreQueryFilters().AsNoTracking().Include(f => f.Funcionario)
            .FirstOrDefaultAsync(f => f.EmpresaId == _tenant.EmpresaId && f.CodigoVerificacao == c, ct);
        return View("Verificar", ficha);
    }
}

public class ExportacoesController : BaseController
{
    private readonly IFileStorageService _storage;
    public ExportacoesController(AppDbContext db, ITenantContext tenant, ICurrentUser user, IDateTimeProvider dt, IAuditService audit,
        PermissionService perm, IConfiguration cfg, IFileStorageService storage) : base(db, tenant, user, dt, audit, perm, cfg)
    { _storage = storage; }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        Pagina("Exportações", "Arquivos gerados em segundo plano (relatórios e fichas em lote)", "exportacoes");
        var itens = await Db.Exportacoes.AsNoTracking().Where(e => e.EmpresaId == EmpresaId && e.UsuarioId == UserAtual.Id)
            .OrderByDescending(e => e.CriadoEmUtc).Take(50).ToListAsync(ct);
        var vm = new ExportacoesVm
        {
            Itens = itens,
            TemAtivos = itens.Any(e => e.Status is StatusExportacao.Pendente or StatusExportacao.Processando),
            Modelos = await Db.ModelosFicha.Where(m => m.EmpresaId == EmpresaId).OrderByDescending(m => m.Padrao).ToListAsync(ct)
        };
        return View(vm);
    }

    [HttpGet]
    public async Task<IActionResult> Status(Guid? id, CancellationToken ct)
    {
        static string Rotulo(StatusExportacao s) => s switch { StatusExportacao.Pendente => "Na fila", StatusExportacao.Processando => "Processando", StatusExportacao.Concluida => "Concluída", _ => "Falha" };
        if (id.HasValue)
        {
            var e = await Db.Exportacoes.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id.Value && x.EmpresaId == EmpresaId && x.UsuarioId == UserAtual.Id, ct);
            if (e == null) return NotFound(new { error = "Exportação não encontrada." });
            return Json(new
            {
                id = e.Id, status = Rotulo(e.Status), statusLabel = Rotulo(e.Status), progresso = e.Progresso, total = e.Total,
                nomeArquivo = e.NomeArquivo, mensagemErro = e.MensagemErro,
                baixarUrl = e.Status == StatusExportacao.Concluida ? $"/exportacoes/download/{e.Id}" : null
            });
        }
        var itens = await Db.Exportacoes.AsNoTracking()
            .Where(x => x.EmpresaId == EmpresaId && x.UsuarioId == UserAtual.Id)
            .OrderByDescending(x => x.CriadoEmUtc).Take(50).ToListAsync(ct);
        return Json(new
        {
            ativos = itens.Count(x => x.Status is StatusExportacao.Pendente or StatusExportacao.Processando),
            itens = itens.Select(e => new
            {
                id = e.Id, status = Rotulo(e.Status), statusLabel = Rotulo(e.Status), progresso = e.Progresso, total = e.Total,
                nomeArquivo = e.NomeArquivo, mensagemErro = e.MensagemErro,
                baixarUrl = e.Status == StatusExportacao.Concluida ? $"/exportacoes/download/{e.Id}" : null
            })
        });
    }

    [HttpGet]
    public async Task<IActionResult> Download(Guid id, CancellationToken ct)
    {
        var e = await Db.Exportacoes.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.EmpresaId == EmpresaId && x.UsuarioId == UserAtual.Id, ct);
        if (e == null) return NotFound();
        if (e.Status != StatusExportacao.Concluida || string.IsNullOrWhiteSpace(e.StorageKey) || !await _storage.ExisteAsync(e.StorageKey, ct)) { Erro("Arquivo indisponível."); return Redirect("/exportacoes"); }
        var bytes = await _storage.LerAsync(e.StorageKey, ct);
        var ext = Path.GetExtension(e.NomeArquivo ?? e.StorageKey).ToLowerInvariant();
        var contentType = ext switch { ".zip" => "application/zip", ".pdf" => "application/pdf", ".csv" => "text/csv", _ => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet" };
        await Audit.RegistrarAsync("Download", "Exportacao", e.Id.ToString(), $"Download da exportação {e.NomeArquivo}.");
        return File(bytes, contentType, e.NomeArquivo ?? $"exportacao{ext}");
    }
}
