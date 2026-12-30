using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NewWebEpi.Application;
using NewWebEpi.Domain;
using NewWebEpi.Infrastructure.Persistence;
using NewWebEpi.Infrastructure.Services;
using NewWebEpi.Web.Models;
using NewWebEpi.Web.Services;

namespace NewWebEpi.Web.Controllers;

public class GruposController : BaseController
{
    private readonly ExportacaoDadosService _exportDados;
    public GruposController(AppDbContext db, ITenantContext tenant, ICurrentUser user, IDateTimeProvider dt, IAuditService audit,
        PermissionService perm, IConfiguration cfg, ExportacaoDadosService exportDados) : base(db, tenant, user, dt, audit, perm, cfg)
    { _exportDados = exportDados; }

    public async Task<IActionResult> Index(string? busca, int pagina = 1, CancellationToken ct = default)
    {
        if (!await PodeVer("grupos")) return Negar();
        Pagina("Grupos de EPI", "Conjuntos de EPIs e treinamentos exigidos por função", "grupos");
        var q = Db.Grupos.Include(g => g.Produtos).Include(g => g.Treinamentos).Where(g => g.EmpresaId == EmpresaId);
        if (!string.IsNullOrWhiteSpace(busca)) q = q.Where(g => g.Nome.Contains(busca.Trim()));
        var total = await q.CountAsync(ct);
        var tp = Math.Max(1, (int)Math.Ceiling(total / 20.0));
        pagina = Math.Clamp(pagina, 1, tp);
        var itens = await q.OrderBy(g => g.Nome).Skip((pagina - 1) * 20).Take(20).ToListAsync(ct);
        ViewBag.FuncionariosPorGrupo = await Db.Funcionarios.Where(f => f.EmpresaId == EmpresaId && f.GrupoId != null)
            .GroupBy(f => f.GrupoId!.Value).Select(g => new { g.Key, Total = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Total, ct);
        ViewBag.Pagina = pagina; ViewBag.TotalPaginas = tp; ViewBag.Total = total; ViewBag.Busca = busca;
        ViewBag.PodeEditar = await PodeEditar("grupos");
        return View(itens);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Criar(string nome, CancellationToken ct)
    {
        if (!await PodeEditar("grupos")) return Negar();
        nome = (nome ?? "").Trim();
        if (nome.Length == 0 || nome.Length > 100) { Erro("Informe um nome de 1 a 100 caracteres."); return Redirect("/grupos"); }
        if (await Db.Grupos.AnyAsync(g => g.EmpresaId == EmpresaId && g.Nome.ToLower() == nome.ToLower(), ct))
        { Erro("Já existe um grupo com este nome."); return Redirect("/grupos"); }
        var grupo = new Grupo { EmpresaId = EmpresaId, Nome = nome };
        Db.Grupos.Add(grupo);
        await Db.SaveChangesAsync(ct);
        await Audit.RegistrarAsync("Criar", "Grupo", grupo.Id.ToString(), $"Grupo {nome} criado.");
        Ok("Grupo criado. Adicione produtos e treinamentos nas abas.");
        return Redirect($"/grupos/detalhe/{grupo.Id}");
    }

    public async Task<IActionResult> Detalhe(Guid id, string tab = "geral", CancellationToken ct = default)
    {
        if (!await PodeVer("grupos")) return Negar();
        var grupo = await Db.Grupos.Include(g => g.Produtos).ThenInclude(p => p.Produto).Include(g => g.Treinamentos).ThenInclude(t => t.Treinamento)
            .FirstOrDefaultAsync(g => g.Id == id && g.EmpresaId == EmpresaId, ct);
        if (grupo == null) return NotFound();
        Pagina(grupo.Nome, "Grupo de EPI · produtos, quantidades e treinamentos", "grupos");
        ViewBag.Tab = tab;
        ViewBag.PodeEditar = await PodeEditar("grupos");
        ViewBag.ProdutosDisponiveis = await Db.Produtos.Where(p => p.EmpresaId == EmpresaId).OrderBy(p => p.Nome).ToListAsync(ct);
        ViewBag.TreinamentosDisponiveis = await Db.Treinamentos.Where(t => t.EmpresaId == EmpresaId).OrderBy(t => t.Nome).ToListAsync(ct);
        // BUG-110: usuário restrito a setores só vê funcionários dos seus setores.
        var qFuncGrupo = Db.Funcionarios.AsNoTracking().Where(f => f.EmpresaId == EmpresaId && f.GrupoId == id);
        if (RestricaoSetoresAtiva) { var permitidos = Tenant.SetoresPermitidos!; qFuncGrupo = qFuncGrupo.Where(f => f.SetorId != null && permitidos.Contains(f.SetorId.Value)); }
        ViewBag.Funcionarios = await qFuncGrupo.OrderBy(f => f.Nome).ToListAsync(ct);
        return View(grupo);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Salvar(Guid id, string nome, CancellationToken ct)
    {
        if (!await PodeEditar("grupos")) return Negar();
        var grupo = await Db.Grupos.FirstOrDefaultAsync(g => g.Id == id && g.EmpresaId == EmpresaId, ct);
        if (grupo == null) return NotFound();
        nome = (nome ?? "").Trim();
        if (nome.Length == 0 || nome.Length > 100) { Erro("Informe um nome de 1 a 100 caracteres."); return Redirect($"/grupos/detalhe/{id}"); }
        if (await Db.Grupos.AnyAsync(g => g.EmpresaId == EmpresaId && g.Id != id && g.Nome.ToLower() == nome.ToLower(), ct))
        { Erro("Já existe um grupo com este nome."); return Redirect($"/grupos/detalhe/{id}"); }
        grupo.Nome = nome; grupo.AtualizadoEmUtc = Dt.UtcNow;
        await Db.SaveChangesAsync(ct);
        Ok("Grupo atualizado.");
        return Redirect($"/grupos/detalhe/{id}");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Excluir(Guid id, CancellationToken ct)
    {
        if (!await PodeEditar("grupos")) return Negar();
        var grupo = await Db.Grupos.Include(g => g.Produtos).Include(g => g.Treinamentos).FirstOrDefaultAsync(g => g.Id == id && g.EmpresaId == EmpresaId, ct);
        if (grupo == null) return NotFound();
        if (await Db.Funcionarios.AnyAsync(f => f.GrupoId == id, ct))
        { Erro("Não é possível excluir o grupo: existem funcionários vinculados. Altere o grupo dos funcionários antes de excluir."); return Redirect($"/grupos/detalhe/{id}"); }
        Db.GrupoProdutos.RemoveRange(grupo.Produtos);
        Db.GrupoTreinamentos.RemoveRange(grupo.Treinamentos);
        Db.Grupos.Remove(grupo);
        await Db.SaveChangesAsync(ct);
        Ok("Grupo excluído.");
        return Redirect("/grupos");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AdicionarProduto(Guid id, Guid produtoId, decimal quantidade, int periodoDias, CancellationToken ct)
    {
        if (!await PodeEditar("grupos")) return Negar();
        if (grupoIdInvalido(id) || !await Db.Grupos.AnyAsync(g => g.Id == id && g.EmpresaId == EmpresaId, ct)) return NotFound();
        if (!await Db.Produtos.AnyAsync(p => p.Id == produtoId && p.EmpresaId == EmpresaId, ct)) { Erro("Produto não encontrado."); return Redirect($"/grupos/detalhe/{id}?tab=produtos"); }
        if (quantidade < 1) { Erro("A quantidade deve ser no mínimo 1."); return Redirect($"/grupos/detalhe/{id}?tab=produtos"); }
        if (periodoDias < 1 || periodoDias > 3650) { Erro("O período deve estar entre 1 e 3650 dias."); return Redirect($"/grupos/detalhe/{id}?tab=produtos"); }
        if (await Db.GrupoProdutos.AnyAsync(g => g.GrupoId == id && g.ProdutoId == produtoId, ct)) { Erro("Este produto já está no grupo."); return Redirect($"/grupos/detalhe/{id}?tab=produtos"); }
        Db.GrupoProdutos.Add(new GrupoProduto { EmpresaId = EmpresaId, GrupoId = id, ProdutoId = produtoId, Quantidade = quantidade, PeriodoDias = periodoDias });
        await Db.SaveChangesAsync(ct);
        Ok("Produto adicionado ao grupo.");
        return Redirect($"/grupos/detalhe/{id}?tab=produtos");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AtualizarProduto(Guid id, Guid produtoId, decimal quantidade, int periodoDias, CancellationToken ct)
    {
        if (!await PodeEditar("grupos")) return Negar();
        var gp = await Db.GrupoProdutos.FirstOrDefaultAsync(g => g.GrupoId == id && g.ProdutoId == produtoId && g.EmpresaId == EmpresaId, ct);
        if (gp == null) return NotFound();
        if (quantidade < 1) { Erro("A quantidade deve ser no mínimo 1."); return Redirect($"/grupos/detalhe/{id}?tab=produtos"); }
        if (periodoDias < 1 || periodoDias > 3650) { Erro("O período deve estar entre 1 e 3650 dias."); return Redirect($"/grupos/detalhe/{id}?tab=produtos"); }
        gp.Quantidade = quantidade; gp.PeriodoDias = periodoDias;
        await Db.SaveChangesAsync(ct);
        Ok("Produto do grupo atualizado.");
        return Redirect($"/grupos/detalhe/{id}?tab=produtos");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RemoverProduto(Guid id, Guid produtoId, CancellationToken ct)
    {
        if (!await PodeEditar("grupos")) return Negar();
        var gp = await Db.GrupoProdutos.FirstOrDefaultAsync(g => g.GrupoId == id && g.ProdutoId == produtoId && g.EmpresaId == EmpresaId, ct);
        if (gp == null) return NotFound();
        Db.GrupoProdutos.Remove(gp);
        await Db.SaveChangesAsync(ct);
        Ok("Produto removido do grupo.");
        return Redirect($"/grupos/detalhe/{id}?tab=produtos");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AdicionarTreinamento(Guid id, Guid treinamentoId, bool obrigatorio, int? validadeDias, CancellationToken ct)
    {
        if (!await PodeEditar("grupos")) return Negar();
        if (!await Db.Grupos.AnyAsync(g => g.Id == id && g.EmpresaId == EmpresaId, ct)) return NotFound();
        if (!await Db.Treinamentos.AnyAsync(t => t.Id == treinamentoId && t.EmpresaId == EmpresaId, ct)) { Erro("Treinamento não encontrado."); return Redirect($"/grupos/detalhe/{id}?tab=treinamentos"); }
        if (validadeDias.HasValue && (validadeDias < 1 || validadeDias > 3650)) { Erro("Validade deve estar entre 1 e 3650 dias."); return Redirect($"/grupos/detalhe/{id}?tab=treinamentos"); }
        if (await Db.GrupoTreinamentos.AnyAsync(g => g.GrupoId == id && g.TreinamentoId == treinamentoId, ct)) { Erro("Este treinamento já está vinculado ao grupo."); return Redirect($"/grupos/detalhe/{id}?tab=treinamentos"); }
        Db.GrupoTreinamentos.Add(new GrupoTreinamento { EmpresaId = EmpresaId, GrupoId = id, TreinamentoId = treinamentoId, Obrigatorio = obrigatorio, ValidadeDias = validadeDias });
        await Db.SaveChangesAsync(ct);
        Ok("Treinamento vinculado ao grupo.");
        return Redirect($"/grupos/detalhe/{id}?tab=treinamentos");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RemoverTreinamento(Guid id, Guid treinamentoId, CancellationToken ct)
    {
        if (!await PodeEditar("grupos")) return Negar();
        var gt = await Db.GrupoTreinamentos.FirstOrDefaultAsync(g => g.GrupoId == id && g.TreinamentoId == treinamentoId && g.EmpresaId == EmpresaId, ct);
        if (gt == null) return NotFound();
        Db.GrupoTreinamentos.Remove(gt);
        await Db.SaveChangesAsync(ct);
        Ok("Treinamento removido do grupo.");
        return Redirect($"/grupos/detalhe/{id}?tab=treinamentos");
    }

    [HttpGet]
    public async Task<IActionResult> Exportar(int formato = 1, CancellationToken ct = default)
    {
        if (!await PodeVer("grupos")) return Negar();
        var arquivo = await _exportDados.ExportarAsync(EmpresaId, "grupos", new RelatorioFiltro { Formato = formato }, ct);
        await Audit.RegistrarAsync("Exportar", "Grupos", null, $"Exportação de grupos ({arquivo.NomeArquivo}).");
        return File(arquivo.Bytes, arquivo.ContentType, arquivo.NomeArquivo);
    }

    private static bool grupoIdInvalido(Guid id) => id == Guid.Empty;
}

public class TreinamentosController : BaseController
{
    private readonly IFileStorageService _storage;
    public TreinamentosController(AppDbContext db, ITenantContext tenant, ICurrentUser user, IDateTimeProvider dt, IAuditService audit,
        PermissionService perm, IConfiguration cfg, IFileStorageService storage) : base(db, tenant, user, dt, audit, perm, cfg)
    { _storage = storage; }

    public async Task<IActionResult> Index(string? busca, int pagina = 1, CancellationToken ct = default)
    {
        if (!await PodeVer("treinamentos")) return Negar();
        Pagina("Treinamentos", "Materiais de treinamento (PDF e vídeo) e registros", "treinamentos");
        var q = Db.Treinamentos.Include(t => t.Arquivos).Include(t => t.Videos).Where(t => t.EmpresaId == EmpresaId);
        if (!string.IsNullOrWhiteSpace(busca)) q = q.Where(t => t.Nome.Contains(busca.Trim()));
        var total = await q.CountAsync(ct);
        var tp = Math.Max(1, (int)Math.Ceiling(total / 20.0));
        pagina = Math.Clamp(pagina, 1, tp);
        var itens = await q.OrderBy(t => t.Nome).Skip((pagina - 1) * 20).Take(20).ToListAsync(ct);
        ViewBag.Pagina = pagina; ViewBag.TotalPaginas = tp; ViewBag.Total = total; ViewBag.Busca = busca;
        ViewBag.PodeEditar = await PodeEditar("treinamentos");
        ViewBag.RegistrosPorTreinamento = await Db.TreinamentoRegistros.Where(r => r.EmpresaId == EmpresaId)
            .GroupBy(r => r.TreinamentoId).Select(g => new { g.Key, Total = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Total, ct);
        return View(itens);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Criar(string nome, string? descricao, CancellationToken ct)
    {
        if (!await PodeEditar("treinamentos")) return Negar();
        nome = (nome ?? "").Trim();
        if (nome.Length == 0 || nome.Length > 150) { Erro("Informe um nome de 1 a 150 caracteres."); return Redirect("/treinamentos"); }
        descricao = string.IsNullOrWhiteSpace(descricao) ? null : descricao.Trim();
        if (descricao != null && descricao.Length > 1000) { Erro("A descrição deve ter no máximo 1000 caracteres."); return Redirect("/treinamentos"); }
        if (await Db.Treinamentos.AnyAsync(t => t.EmpresaId == EmpresaId && t.Nome.ToLower() == nome.ToLower(), ct)) { Erro("Já existe um treinamento com este nome."); return Redirect("/treinamentos"); }
        var t = new Treinamento { EmpresaId = EmpresaId, Nome = nome, Descricao = descricao };
        Db.Treinamentos.Add(t);
        await Db.SaveChangesAsync(ct);
        await Audit.RegistrarAsync("Criar", "Treinamento", t.Id.ToString(), $"Treinamento {nome} criado.");
        Ok("Treinamento criado. Envie os arquivos PDF e vídeos nas abas.");
        return Redirect($"/treinamentos/detalhe/{t.Id}");
    }

    public async Task<IActionResult> Detalhe(Guid id, string tab = "geral", CancellationToken ct = default)
    {
        if (!await PodeVer("treinamentos")) return Negar();
        var t = await Db.Treinamentos.Include(x => x.Arquivos).Include(x => x.Videos).FirstOrDefaultAsync(x => x.Id == id && x.EmpresaId == EmpresaId, ct);
        if (t == null) return NotFound();
        Pagina(t.Nome, "Detalhes do treinamento, materiais e registros", "treinamentos");
        ViewBag.Tab = tab;
        ViewBag.PodeEditar = await PodeEditar("treinamentos");
        ViewBag.Grupos = await Db.GrupoTreinamentos.AsNoTracking().Where(g => g.TreinamentoId == id)
            .Join(Db.Grupos, g => g.GrupoId, gr => gr.Id, (g, gr) => new { gr.Nome, g.Obrigatorio, g.ValidadeDias }).ToListAsync(ct);
        // BUG-134: registros de treinamento também respeitam os setores permitidos do nível.
        var registrosQ = Db.TreinamentoRegistros.AsNoTracking().Include(r => r.Funcionario).Where(r => r.TreinamentoId == id);
        if (RestricaoSetoresAtiva)
        {
            var permitidosReg = Tenant.SetoresPermitidos!.ToList();
            registrosQ = registrosQ.Where(r => r.Funcionario != null && r.Funcionario.SetorId != null && permitidosReg.Contains(r.Funcionario.SetorId.Value));
        }
        ViewBag.Registros = await registrosQ.OrderByDescending(r => r.DataHora).Take(20).ToListAsync(ct);
        // BUG-110: idem — só funcionários dos setores permitidos (quando há restrição ativa).
        var qFuncTrein = Db.Funcionarios.AsNoTracking().Where(f => f.EmpresaId == EmpresaId && f.Situacao == SituacaoFuncionario.Ativo);
        if (RestricaoSetoresAtiva) { var permitidos = Tenant.SetoresPermitidos!; qFuncTrein = qFuncTrein.Where(f => f.SetorId != null && permitidos.Contains(f.SetorId.Value)); }
        ViewBag.Funcionarios = await qFuncTrein.OrderBy(f => f.Nome).ToListAsync(ct);
        return View(t);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Salvar(Guid id, string nome, string? descricao, CancellationToken ct)
    {
        if (!await PodeEditar("treinamentos")) return Negar();
        var t = await Db.Treinamentos.FirstOrDefaultAsync(x => x.Id == id && x.EmpresaId == EmpresaId, ct);
        if (t == null) return NotFound();
        nome = (nome ?? "").Trim();
        descricao = string.IsNullOrWhiteSpace(descricao) ? null : descricao.Trim();
        if (nome.Length == 0 || nome.Length > 150) { Erro("Informe um nome de 1 a 150 caracteres."); return Redirect($"/treinamentos/detalhe/{id}"); }
        if (descricao != null && descricao.Length > 1000) { Erro("A descrição deve ter no máximo 1000 caracteres."); return Redirect($"/treinamentos/detalhe/{id}"); }
        if (await Db.Treinamentos.AnyAsync(x => x.EmpresaId == EmpresaId && x.Id != id && x.Nome.ToLower() == nome.ToLower(), ct)) { Erro("Já existe um treinamento com este nome."); return Redirect($"/treinamentos/detalhe/{id}"); }
        t.Nome = nome; t.Descricao = descricao; t.AtualizadoEmUtc = Dt.UtcNow;
        await Db.SaveChangesAsync(ct);
        Ok("Treinamento atualizado.");
        return Redirect($"/treinamentos/detalhe/{id}");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Excluir(Guid id, CancellationToken ct)
    {
        if (!await PodeEditar("treinamentos")) return Negar();
        var t = await Db.Treinamentos.Include(x => x.Arquivos).Include(x => x.Videos).FirstOrDefaultAsync(x => x.Id == id && x.EmpresaId == EmpresaId, ct);
        if (t == null) return NotFound();
        if (await Db.GrupoTreinamentos.AnyAsync(g => g.TreinamentoId == id, ct) || await Db.TreinamentoRegistros.AnyAsync(r => r.TreinamentoId == id, ct))
        { Erro("Não é possível excluir o treinamento: existem grupos ou registros vinculados."); return Redirect($"/treinamentos/detalhe/{id}"); }
        foreach (var a in t.Arquivos) { Db.TreinamentoArquivos.Remove(a); try { await _storage.ExcluirAsync(a.StorageKey, ct); } catch { } }
        foreach (var v in t.Videos) { Db.TreinamentoVideos.Remove(v); try { await _storage.ExcluirAsync(v.StorageKey, ct); } catch { } }
        Db.Treinamentos.Remove(t);
        await Db.SaveChangesAsync(ct);
        Ok("Treinamento excluído.");
        return Redirect("/treinamentos");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(110 * 1024 * 1024)]
    public async Task<IActionResult> UploadArquivo(Guid id, IFormFile? arquivo, CancellationToken ct)
    {
        if (!await PodeEditar("treinamentos")) return Negar();
        if (!await Db.Treinamentos.AnyAsync(t => t.Id == id && t.EmpresaId == EmpresaId, ct)) return NotFound();
        if (arquivo == null || arquivo.Length == 0) { Erro("Selecione um arquivo PDF."); return Redirect($"/treinamentos/detalhe/{id}?tab=materiais"); }
        var erro = ArquivoValidacao.ValidarPdf(arquivo);
        if (erro != null) { Erro(erro); return Redirect($"/treinamentos/detalhe/{id}?tab=materiais"); }
        await using var stream = arquivo.OpenReadStream();
        var key = await _storage.SalvarAsync(EmpresaId, "treinamentos", stream, ".pdf", ct);
        Db.TreinamentoArquivos.Add(new TreinamentoArquivo
        {
            EmpresaId = EmpresaId, TreinamentoId = id, NomeOriginal = Path.GetFileName(arquivo.FileName)[..Math.Min(200, Path.GetFileName(arquivo.FileName).Length)],
            StorageKey = key, ContentType = "application/pdf", TamanhoBytes = arquivo.Length
        });
        await Db.SaveChangesAsync(ct);
        await Audit.RegistrarAsync("Upload", "TreinamentoArquivo", id.ToString(), $"PDF {arquivo.FileName} enviado.");
        Ok("Arquivo PDF enviado.");
        return Redirect($"/treinamentos/detalhe/{id}?tab=materiais");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(110 * 1024 * 1024)]
    public async Task<IActionResult> UploadVideo(Guid id, IFormFile? arquivo, CancellationToken ct)
    {
        if (!await PodeEditar("treinamentos")) return Negar();
        if (!await Db.Treinamentos.AnyAsync(t => t.Id == id && t.EmpresaId == EmpresaId, ct)) return NotFound();
        if (arquivo == null || arquivo.Length == 0) { Erro("Selecione um vídeo MP4 ou WebM."); return Redirect($"/treinamentos/detalhe/{id}?tab=materiais"); }
        var erro = ArquivoValidacao.ValidarVideo(arquivo);
        if (erro != null) { Erro(erro); return Redirect($"/treinamentos/detalhe/{id}?tab=materiais"); }
        var ext = Path.GetExtension(arquivo.FileName).ToLowerInvariant();
        await using var stream = arquivo.OpenReadStream();
        var key = await _storage.SalvarAsync(EmpresaId, "treinamentos", stream, ext, ct);
        Db.TreinamentoVideos.Add(new TreinamentoVideo
        {
            EmpresaId = EmpresaId, TreinamentoId = id, NomeOriginal = Path.GetFileName(arquivo.FileName)[..Math.Min(200, Path.GetFileName(arquivo.FileName).Length)],
            StorageKey = key, ContentType = ext == ".webm" ? "video/webm" : "video/mp4", TamanhoBytes = arquivo.Length
        });
        await Db.SaveChangesAsync(ct);
        await Audit.RegistrarAsync("Upload", "TreinamentoVideo", id.ToString(), $"Vídeo {arquivo.FileName} enviado.");
        Ok("Vídeo enviado.");
        return Redirect($"/treinamentos/detalhe/{id}?tab=materiais");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ExcluirArquivo(Guid id, Guid arquivoId, CancellationToken ct)
    {
        if (!await PodeEditar("treinamentos")) return Negar();
        var a = await Db.TreinamentoArquivos.FirstOrDefaultAsync(x => x.Id == arquivoId && x.TreinamentoId == id && x.EmpresaId == EmpresaId, ct);
        if (a == null) return NotFound();
        Db.TreinamentoArquivos.Remove(a);
        await Db.SaveChangesAsync(ct);
        try { await _storage.ExcluirAsync(a.StorageKey, ct); } catch { }
        Ok("Arquivo removido.");
        return Redirect($"/treinamentos/detalhe/{id}?tab=materiais");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ExcluirVideo(Guid id, Guid videoId, CancellationToken ct)
    {
        if (!await PodeEditar("treinamentos")) return Negar();
        var v = await Db.TreinamentoVideos.FirstOrDefaultAsync(x => x.Id == videoId && x.TreinamentoId == id && x.EmpresaId == EmpresaId, ct);
        if (v == null) return NotFound();
        Db.TreinamentoVideos.Remove(v);
        await Db.SaveChangesAsync(ct);
        try { await _storage.ExcluirAsync(v.StorageKey, ct); } catch { }
        Ok("Vídeo removido.");
        return Redirect($"/treinamentos/detalhe/{id}?tab=materiais");
    }

    [HttpGet]
    public async Task<IActionResult> Arquivo(Guid id, Guid arquivoId, CancellationToken ct)
    {
        if (!await PodeVer("treinamentos")) return Forbid();
        var a = await Db.TreinamentoArquivos.AsNoTracking().FirstOrDefaultAsync(x => x.Id == arquivoId && x.TreinamentoId == id && x.EmpresaId == EmpresaId, ct);
        if (a == null || !await _storage.ExisteAsync(a.StorageKey, ct)) return NotFound();
        return File(await _storage.LerAsync(a.StorageKey, ct), a.ContentType);
    }

    [HttpGet]
    public async Task<IActionResult> Video(Guid id, Guid videoId, CancellationToken ct)
    {
        if (!await PodeVer("treinamentos")) return Forbid();
        var v = await Db.TreinamentoVideos.AsNoTracking().FirstOrDefaultAsync(x => x.Id == videoId && x.TreinamentoId == id && x.EmpresaId == EmpresaId, ct);
        if (v == null || !await _storage.ExisteAsync(v.StorageKey, ct)) return NotFound();
        // BUG-089: stream (range) em vez do byte[] inteiro em memória.
        return File(await _storage.AbrirLeituraAsync(v.StorageKey, ct), v.ContentType, enableRangeProcessing: true);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Registrar(Guid id, Guid funcionarioId, StatusRegistroTreinamento status, int duracaoSegundos, CancellationToken ct)
    {
        if (!await PodeEditar("treinamentos")) return Negar();
        if (!await Db.Treinamentos.AnyAsync(t => t.Id == id && t.EmpresaId == EmpresaId, ct)) return NotFound();
        // BUG-110: gravação só para funcionário dentro dos setores permitidos do nível.
        if (!await FuncionarioNoEscopoAsync(funcionarioId, ct)) return Negar();
        if (!await Db.Funcionarios.AnyAsync(f => f.Id == funcionarioId && f.EmpresaId == EmpresaId, ct)) { Erro("Funcionário não encontrado."); return Redirect($"/treinamentos/detalhe/{id}?tab=registros"); }
        var reg = new TreinamentoRegistro
        {
            EmpresaId = EmpresaId, TreinamentoId = id, FuncionarioId = funcionarioId, Status = status, Origem = OrigemTreinamento.Web,
            DataHora = Dt.UtcNow, DuracaoSegundos = Math.Max(0, duracaoSegundos), CriadoPorUsuarioId = UserAtual.Id, CriadoEmUtc = Dt.UtcNow
        };
        Db.TreinamentoRegistros.Add(reg);
        await Db.SaveChangesAsync(ct);
        await Audit.RegistrarAsync("Registrar", "TreinamentoRegistro", reg.Id.ToString(), $"Registro de treinamento ({status}) criado.");
        Ok("Registro de treinamento adicionado.");
        return Redirect($"/treinamentos/detalhe/{id}?tab=registros");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ExcluirRegistro(Guid id, Guid registroId, CancellationToken ct)
    {
        if (!await PodeEditar("treinamentos")) return Negar();
        var r = await Db.TreinamentoRegistros.FirstOrDefaultAsync(x => x.Id == registroId && x.TreinamentoId == id && x.EmpresaId == EmpresaId, ct);
        if (r == null) return NotFound();
        // BUG-134: excluir registro de treinamento também respeita a restrição de setores.
        if (!await FuncionarioNoEscopoAsync(r.FuncionarioId, ct)) return Negar();
        Db.TreinamentoRegistros.Remove(r);
        await Db.SaveChangesAsync(ct);
        Ok("Registro removido.");
        return Redirect($"/treinamentos/detalhe/{id}?tab=registros");
    }
}

public class MaquinasController : BaseController
{
    private readonly ExportacaoDadosService _exportDados;
    public MaquinasController(AppDbContext db, ITenantContext tenant, ICurrentUser user, IDateTimeProvider dt, IAuditService audit,
        PermissionService perm, IConfiguration cfg, ExportacaoDadosService exportDados) : base(db, tenant, user, dt, audit, perm, cfg)
    { _exportDados = exportDados; }

    public async Task<IActionResult> Index(string? busca, int pagina = 1, CancellationToken ct = default)
    {
        if (!await PodeVer("maquinas")) return Negar();
        Pagina("Máquinas", "Dispositivos de entrega, status e canais configurados", "maquinas");
        var q = Db.Maquinas.Include(m => m.Canais).Where(m => m.EmpresaId == EmpresaId);
        if (!string.IsNullOrWhiteSpace(busca)) q = q.Where(m => m.Nome.Contains(busca.Trim()) || m.Codigo.Contains(busca.Trim()));
        var total = await q.CountAsync(ct);
        var tp = Math.Max(1, (int)Math.Ceiling(total / 20.0));
        pagina = Math.Clamp(pagina, 1, tp);
        var itens = await q.OrderBy(m => m.Nome).Skip((pagina - 1) * 20).Take(20).ToListAsync(ct);
        ViewBag.Pagina = pagina; ViewBag.TotalPaginas = tp; ViewBag.Total = total; ViewBag.Busca = busca;
        ViewBag.PodeEditar = await PodeEditar("maquinas");
        return View(itens);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Criar(string nome, string codigo, string? versaoApp, CancellationToken ct)
    {
        if (!await PodeEditar("maquinas")) return Negar();
        nome = (nome ?? "").Trim();
        codigo = (codigo ?? "").Trim().ToUpperInvariant();
        versaoApp = string.IsNullOrWhiteSpace(versaoApp) ? null : versaoApp.Trim();
        if (nome.Length == 0 || nome.Length > 120) { Erro("Informe um nome de 1 a 120 caracteres."); return Redirect("/maquinas"); }
        if (codigo.Length < 1 || codigo.Length > 4 || !codigo.All(c => char.IsLetterOrDigit(c))) { Erro("O código deve ter de 1 a 4 letras ou números."); return Redirect("/maquinas"); }
        if (versaoApp != null && versaoApp.Length > 30) { Erro("A versão deve ter no máximo 30 caracteres."); return Redirect("/maquinas"); }
        if (await Db.Maquinas.AnyAsync(m => m.EmpresaId == EmpresaId && m.Codigo == codigo, ct)) { Erro("Já existe uma máquina com este código."); return Redirect("/maquinas"); }
        var maq = new Maquina { EmpresaId = EmpresaId, Nome = nome, Codigo = codigo, VersaoApp = versaoApp, Status = StatusMaquina.Offline };
        Db.Maquinas.Add(maq);
        await Db.SaveChangesAsync(ct);
        await Audit.RegistrarAsync("Criar", "Maquina", maq.Id.ToString(), $"Máquina {maq.Nome} ({maq.Codigo}) criada.");
        Ok("Máquina cadastrada.");
        return Redirect($"/maquinas/detalhe/{maq.Id}");
    }

    public async Task<IActionResult> Detalhe(Guid id, string tab = "geral", CancellationToken ct = default)
    {
        if (!await PodeVer("maquinas")) return Negar();
        var maq = await Db.Maquinas.Include(m => m.Canais).ThenInclude(c => c.Produto).Include(m => m.Canais).ThenInclude(c => c.Tamanho)
            .FirstOrDefaultAsync(m => m.Id == id && m.EmpresaId == EmpresaId, ct);
        if (maq == null) return NotFound();
        Pagina(maq.Nome, $"Máquina · código {maq.Codigo}", "maquinas");
        ViewBag.Tab = tab;
        ViewBag.PodeEditar = await PodeEditar("maquinas");
        var produtos = await Db.Produtos.Include(p => p.Tamanhos).Include(p => p.Certificados).Where(p => p.EmpresaId == EmpresaId).OrderBy(p => p.Nome).ToListAsync(ct);
        ViewBag.ProdutosJson = System.Text.Json.JsonSerializer.Serialize(produtos.Select(p => new
        {
            id = p.Id, nome = p.Nome,
            tamanhos = p.Tamanhos.Select(t => new { id = t.Id, nome = t.Nome, codigo = t.Codigo }),
            certificados = p.Certificados.Select(c => new { id = c.Id, numero = c.Numero })
        }));
        ViewBag.Logs = await Db.LogsOperacionais.AsNoTracking().Where(l => l.MaquinaId == id).OrderByDescending(l => l.CriadoEmUtc).Take(30).ToListAsync(ct);
        return View(maq);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Salvar(Guid id, string nome, string codigo, string? versaoApp, StatusMaquina status, int saude, CancellationToken ct)
    {
        if (!await PodeEditar("maquinas")) return Negar();
        var maq = await Db.Maquinas.FirstOrDefaultAsync(m => m.Id == id && m.EmpresaId == EmpresaId, ct);
        if (maq == null) return NotFound();
        nome = (nome ?? "").Trim();
        codigo = (codigo ?? "").Trim().ToUpperInvariant();
        versaoApp = string.IsNullOrWhiteSpace(versaoApp) ? null : versaoApp.Trim();
        if (nome.Length == 0 || nome.Length > 120) { Erro("Informe um nome de 1 a 120 caracteres."); return Redirect($"/maquinas/detalhe/{id}"); }
        if (codigo.Length < 1 || codigo.Length > 4 || !codigo.All(c => char.IsLetterOrDigit(c))) { Erro("O código deve ter de 1 a 4 letras ou números."); return Redirect($"/maquinas/detalhe/{id}"); }
        if (versaoApp != null && versaoApp.Length > 30) { Erro("A versão deve ter no máximo 30 caracteres."); return Redirect($"/maquinas/detalhe/{id}"); }
        if (await Db.Maquinas.AnyAsync(m => m.EmpresaId == EmpresaId && m.Id != id && m.Codigo == codigo, ct)) { Erro("Já existe uma máquina com este código."); return Redirect($"/maquinas/detalhe/{id}"); }
        maq.Nome = nome; maq.Codigo = codigo; maq.VersaoApp = versaoApp; maq.Status = status; maq.Saude = Math.Clamp(saude, 0, 100);
        maq.AtualizadoEmUtc = Dt.UtcNow;
        await Db.SaveChangesAsync(ct);
        Ok("Máquina atualizada.");
        return Redirect($"/maquinas/detalhe/{id}");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Excluir(Guid id, CancellationToken ct)
    {
        if (!await PodeEditar("maquinas")) return Negar();
        var maq = await Db.Maquinas.Include(m => m.Canais).FirstOrDefaultAsync(m => m.Id == id && m.EmpresaId == EmpresaId, ct);
        if (maq == null) return NotFound();
        if (await Db.LogsOperacionais.AnyAsync(l => l.MaquinaId == id, ct) || await Db.Retiradas.AnyAsync(r => r.MaquinaId == id, ct))
        { Erro("Máquina com histórico de operações não pode ser excluída."); return Redirect($"/maquinas/detalhe/{id}"); }
        Db.MaquinaCanais.RemoveRange(maq.Canais);
        Db.Maquinas.Remove(maq);
        await Db.SaveChangesAsync(ct);
        Ok("Máquina excluída.");
        return Redirect("/maquinas");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AdicionarCanal(Guid id, int numeroCanal, Guid produtoId, Guid tamanhoId, Guid? certificadoId, decimal quantidade, CancellationToken ct)
    {
        if (!await PodeEditar("maquinas")) return Negar();
        if (!await Db.Maquinas.AnyAsync(m => m.Id == id && m.EmpresaId == EmpresaId, ct)) return NotFound();
        if (numeroCanal < 1 || numeroCanal > 64) { Erro("O número do canal deve estar entre 1 e 64."); return Redirect($"/maquinas/detalhe/{id}?tab=canais"); }
        if (quantidade <= 0) { Erro("A quantidade deve ser maior que zero."); return Redirect($"/maquinas/detalhe/{id}?tab=canais"); }
        if (await Db.MaquinaCanais.AnyAsync(c => c.MaquinaId == id && c.NumeroCanal == numeroCanal, ct)) { Erro("Já existe um canal com este número."); return Redirect($"/maquinas/detalhe/{id}?tab=canais"); }
        if (!await Db.ProdutoTamanhos.AnyAsync(t => t.Id == tamanhoId && t.ProdutoId == produtoId && t.EmpresaId == EmpresaId, ct)) { Erro("Tamanho inválido para o produto selecionado."); return Redirect($"/maquinas/detalhe/{id}?tab=canais"); }
        if (certificadoId.HasValue && !await Db.ProdutoCertificados.AnyAsync(c => c.Id == certificadoId && c.ProdutoId == produtoId && c.EmpresaId == EmpresaId, ct)) { Erro("Certificado inválido para o produto selecionado."); return Redirect($"/maquinas/detalhe/{id}?tab=canais"); }
        Db.MaquinaCanais.Add(new MaquinaCanal { EmpresaId = EmpresaId, MaquinaId = id, NumeroCanal = numeroCanal, ProdutoId = produtoId, TamanhoId = tamanhoId, CertificadoId = certificadoId, Quantidade = quantidade, Ativo = true });
        await Db.SaveChangesAsync(ct);
        Ok("Canal adicionado.");
        return Redirect($"/maquinas/detalhe/{id}?tab=canais");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ExcluirCanal(Guid id, Guid canalId, CancellationToken ct)
    {
        if (!await PodeEditar("maquinas")) return Negar();
        var canal = await Db.MaquinaCanais.FirstOrDefaultAsync(c => c.Id == canalId && c.MaquinaId == id && c.EmpresaId == EmpresaId, ct);
        if (canal == null) return NotFound();
        Db.MaquinaCanais.Remove(canal);
        await Db.SaveChangesAsync(ct);
        Ok("Canal removido.");
        return Redirect($"/maquinas/detalhe/{id}?tab=canais");
    }

    [HttpGet]
    public async Task<IActionResult> Exportar(int formato = 1, CancellationToken ct = default)
    {
        if (!await PodeVer("maquinas")) return Negar();
        var arquivo = await _exportDados.ExportarAsync(EmpresaId, "maquinas", new RelatorioFiltro { Formato = formato }, ct);
        await Audit.RegistrarAsync("Exportar", "Maquinas", null, $"Exportação de máquinas ({arquivo.NomeArquivo}).");
        return File(arquivo.Bytes, arquivo.ContentType, arquivo.NomeArquivo);
    }
}
