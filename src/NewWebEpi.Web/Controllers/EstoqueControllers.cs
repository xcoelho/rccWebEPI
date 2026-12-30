using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NewWebEpi.Application;
using NewWebEpi.Domain;
using NewWebEpi.Infrastructure.Persistence;
using NewWebEpi.Infrastructure.Services;
using NewWebEpi.Web.Models;
using NewWebEpi.Web.Services;

namespace NewWebEpi.Web.Controllers;

public class ProdutosController : BaseController
{
    private readonly IFileStorageService _storage;
    private readonly IImportService _import;
    private readonly ExportacaoDadosService _exportDados;

    public ProdutosController(AppDbContext db, ITenantContext tenant, ICurrentUser user, IDateTimeProvider dt, IAuditService audit,
        PermissionService perm, IConfiguration cfg, IFileStorageService storage, IImportService import, ExportacaoDadosService exportDados)
        : base(db, tenant, user, dt, audit, perm, cfg)
    { _storage = storage; _import = import; _exportDados = exportDados; }

    public async Task<IActionResult> Index(string? busca, int pagina = 1, CancellationToken ct = default)
    {
        if (!await PodeVer("produtos")) return Negar();
        Pagina("Produtos", "Catálogo de EPIs, tamanhos e certificados", "produtos");
        var q = Db.Produtos.Include(p => p.Tamanhos).Include(p => p.Certificados).Where(p => p.EmpresaId == EmpresaId);
        if (!string.IsNullOrWhiteSpace(busca)) q = q.Where(p => p.Nome.Contains(busca.Trim()));
        var total = await q.CountAsync(ct);
        var totalPaginas = Math.Max(1, (int)Math.Ceiling(total / 20.0));
        pagina = Math.Clamp(pagina, 1, totalPaginas);
        var itens = await q.OrderBy(p => p.Nome).Skip((pagina - 1) * 20).Take(20).ToListAsync(ct);
        ViewBag.Pagina = pagina; ViewBag.TotalPaginas = totalPaginas; ViewBag.Total = total; ViewBag.Busca = busca;
        ViewBag.PodeEditar = await PodeEditar("produtos");
        return View(itens);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Criar(string nome, int tempoMaximoUsoDias, int retiradaObrigatoria, decimal? unidadesPorEmbalagem, string? unidadeMedida, bool permiteDevolucao, CancellationToken ct)
    {
        if (!await PodeEditar("produtos")) return Negar();
        var produto = new Produto
        {
            EmpresaId = EmpresaId, Nome = (nome ?? "").Trim(), TempoMaximoUsoDias = tempoMaximoUsoDias <= 0 ? 30 : tempoMaximoUsoDias,
            RetiradaObrigatoria = retiradaObrigatoria, UnidadesPorEmbalagem = unidadesPorEmbalagem, UnidadeMedida = string.IsNullOrWhiteSpace(unidadeMedida) ? "UN" : unidadeMedida.Trim(),
            PermiteDevolucao = permiteDevolucao, Ativo = true
        };
        var val = new ProdutoValidator().Validate(produto);
        if (!val.IsValid) { Erro(string.Join(" ", val.Errors.Select(e => e.ErrorMessage))); return Redirect("/produtos"); }
        if (await Db.Produtos.AnyAsync(p => p.EmpresaId == EmpresaId && p.Nome.ToLower() == produto.Nome.ToLower(), ct))
        { Erro("Já existe um produto com este nome."); return Redirect("/produtos"); }
        Db.Produtos.Add(produto);
        await Db.SaveChangesAsync(ct);
        await Audit.RegistrarAsync("Criar", "Produto", produto.Id.ToString(), $"Produto {produto.Nome} criado.");
        Ok("Produto criado. Adicione tamanhos e certificados nas abas abaixo.");
        return Redirect($"/produtos/detalhe/{produto.Id}?tab=tamanhos");
    }

    public async Task<IActionResult> Detalhe(Guid id, string tab = "basico", CancellationToken ct = default)
    {
        if (!await PodeVer("produtos")) return Negar();
        var produto = await Db.Produtos.Include(p => p.Tamanhos).Include(p => p.Certificados)
            .FirstOrDefaultAsync(p => p.Id == id && p.EmpresaId == EmpresaId, ct);
        if (produto == null) return NotFound();
        Pagina(produto.Nome, "Detalhes do produto, tamanhos e certificados", "produtos");
        ViewBag.Tab = tab;
        ViewBag.PodeEditar = await PodeEditar("produtos");
        ViewBag.TemHistorico = await Db.MovimentacoesEstoque.AnyAsync(m => m.ProdutoId == id, ct) || await Db.RetiradaItens.AnyAsync(i => i.ProdutoId == id, ct);
        ViewBag.SaldoTotal = await Db.SaldosEstoque.Where(s => s.ProdutoId == id).SumAsync(s => (decimal?)s.Quantidade, ct) ?? 0;
        return View(produto);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(6 * 1024 * 1024)]
    public async Task<IActionResult> SalvarBasico(Guid id, string nome, int tempoMaximoUsoDias, int retiradaObrigatoria, decimal? unidadesPorEmbalagem,
        string? unidadeMedida, bool permiteDevolucao, decimal? estoqueMinimo, bool ativo, IFormFile? imagem, CancellationToken ct)
    {
        if (!await PodeEditar("produtos")) return Negar();
        var produto = await Db.Produtos.FirstOrDefaultAsync(p => p.Id == id && p.EmpresaId == EmpresaId, ct);
        if (produto == null) return NotFound();
        produto.Nome = (nome ?? "").Trim();
        produto.TempoMaximoUsoDias = tempoMaximoUsoDias;
        produto.RetiradaObrigatoria = retiradaObrigatoria;
        produto.UnidadesPorEmbalagem = unidadesPorEmbalagem;
        produto.UnidadeMedida = string.IsNullOrWhiteSpace(unidadeMedida) ? "UN" : unidadeMedida.Trim();
        produto.PermiteDevolucao = permiteDevolucao;
        produto.EstoqueMinimo = estoqueMinimo;
        produto.Ativo = ativo;
        produto.AtualizadoEmUtc = Dt.UtcNow;
        var val = new ProdutoValidator().Validate(produto);
        if (!val.IsValid) { Erro(string.Join(" ", val.Errors.Select(e => e.ErrorMessage))); return Redirect($"/produtos/detalhe/{id}?tab=basico"); }
        if (await Db.Produtos.AnyAsync(p => p.EmpresaId == EmpresaId && p.Id != id && p.Nome.ToLower() == produto.Nome.ToLower(), ct))
        { Erro("Já existe um produto com este nome."); return Redirect($"/produtos/detalhe/{id}?tab=basico"); }
        if (imagem != null && imagem.Length > 0)
        {
            var erroImg = ArquivoValidacao.ValidarImagem(imagem);
            if (erroImg != null) { Erro(erroImg); return Redirect($"/produtos/detalhe/{id}?tab=basico"); }
            await using var ms = new MemoryStream();
            await imagem.CopyToAsync(ms, ct);
            var bytes = ms.ToArray();
            await using var stream = new MemoryStream(bytes);
            var key = await _storage.SalvarAsync(EmpresaId, "produtos", stream, Path.GetExtension(imagem.FileName), ct);
            if (!string.IsNullOrWhiteSpace(produto.ImagemStorageKey)) { try { await _storage.ExcluirAsync(produto.ImagemStorageKey, ct); } catch { } }
            produto.ImagemStorageKey = key;
            produto.ImagemSha256 = HashUtil.Sha256Hex(bytes);
            produto.ImagemContentType = ArquivoValidacao.DetectarContentType(imagem.FileName, bytes);
        }
        await Db.SaveChangesAsync(ct);
        Ok("Produto atualizado com sucesso.");
        return Redirect($"/produtos/detalhe/{id}?tab=basico");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RemoverImagem(Guid id, CancellationToken ct)
    {
        if (!await PodeEditar("produtos")) return Negar();
        var produto = await Db.Produtos.FirstOrDefaultAsync(p => p.Id == id && p.EmpresaId == EmpresaId, ct);
        if (produto == null) return NotFound();
        if (!string.IsNullOrWhiteSpace(produto.ImagemStorageKey)) { try { await _storage.ExcluirAsync(produto.ImagemStorageKey, ct); } catch { } }
        produto.ImagemStorageKey = null; produto.ImagemSha256 = null; produto.ImagemContentType = null;
        await Db.SaveChangesAsync(ct);
        Ok("Imagem removida.");
        return Redirect($"/produtos/detalhe/{id}?tab=basico");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Excluir(Guid id, CancellationToken ct)
    {
        if (!await PodeEditar("produtos")) return Negar();
        var produto = await Db.Produtos.Include(p => p.Tamanhos).Include(p => p.Certificados).FirstOrDefaultAsync(p => p.Id == id && p.EmpresaId == EmpresaId, ct);
        if (produto == null) return NotFound();
        var temEstoque = await Db.SaldosEstoque.AnyAsync(s => s.ProdutoId == id && s.Quantidade > 0, ct);
        var temHistorico = await Db.MovimentacoesEstoque.AnyAsync(m => m.ProdutoId == id, ct) || await Db.RetiradaItens.AnyAsync(i => i.ProdutoId == id, ct)
            || await Db.GrupoProdutos.AnyAsync(g => g.ProdutoId == id, ct) || await Db.MaquinaCanais.AnyAsync(c => c.ProdutoId == id, ct);
        if (temEstoque || temHistorico)
        {
            Erro("Produto com estoque ou histórico não pode ser excluído. Marque-o como inativo (desmarcar \"Ativo\") para preservar o histórico (R16).");
            return Redirect("/produtos");
        }
        foreach (var t in produto.Tamanhos) Db.ProdutoTamanhos.Remove(t);
        foreach (var c in produto.Certificados) Db.ProdutoCertificados.Remove(c);
        Db.Produtos.Remove(produto);
        await Db.SaveChangesAsync(ct);
        Ok("Produto excluído.");
        return Redirect("/produtos");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AdicionarTamanho(Guid id, string nome, string codigo, CancellationToken ct)
    {
        if (!await PodeEditar("produtos")) return Negar();
        var produto = await Db.Produtos.FirstOrDefaultAsync(p => p.Id == id && p.EmpresaId == EmpresaId, ct);
        if (produto == null) return NotFound();
        nome = (nome ?? "").Trim(); codigo = (codigo ?? "").Trim();
        if (nome.Length == 0 || codigo.Length == 0) { Erro("Informe nome e código do tamanho."); return Redirect($"/produtos/detalhe/{id}?tab=tamanhos"); }
        if (nome.Length > 40 || codigo.Length > 40) { Erro("Nome e código devem ter no máximo 40 caracteres."); return Redirect($"/produtos/detalhe/{id}?tab=tamanhos"); }
        if (await Db.ProdutoTamanhos.AnyAsync(t => t.ProdutoId == id && t.Nome.ToLower() == nome.ToLower(), ct)) { Erro("Já existe um tamanho com este nome."); return Redirect($"/produtos/detalhe/{id}?tab=tamanhos"); }
        if (await Db.ProdutoTamanhos.AnyAsync(t => t.ProdutoId == id && t.Codigo.ToLower() == codigo.ToLower(), ct)) { Erro("Já existe um tamanho com este código."); return Redirect($"/produtos/detalhe/{id}?tab=tamanhos"); }
        Db.ProdutoTamanhos.Add(new ProdutoTamanho { EmpresaId = EmpresaId, ProdutoId = id, Nome = nome, Codigo = codigo });
        await Db.SaveChangesAsync(ct);
        Ok("Tamanho adicionado.");
        return Redirect($"/produtos/detalhe/{id}?tab=tamanhos");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ExcluirTamanho(Guid id, Guid tamanhoId, CancellationToken ct)
    {
        if (!await PodeEditar("produtos")) return Negar();
        var tam = await Db.ProdutoTamanhos.FirstOrDefaultAsync(t => t.Id == tamanhoId && t.ProdutoId == id && t.EmpresaId == EmpresaId, ct);
        if (tam == null) return NotFound();
        // BUG-146: checa todos os vínculos (histórico de devolução/troca, canais de máquina e tamanhos fixados).
        var temUso = await Db.SaldosEstoque.AnyAsync(s => s.TamanhoId == tamanhoId && s.Quantidade > 0, ct)
            || await Db.RetiradaItens.AnyAsync(i => i.TamanhoId == tamanhoId, ct)
            || await Db.MovimentacoesEstoque.AnyAsync(m => m.TamanhoId == tamanhoId, ct)
            || await Db.DevolucaoItens.AnyAsync(i => i.TamanhoId == tamanhoId, ct)
            || await Db.TrocaItens.AnyAsync(i => i.TamanhoNovoId == tamanhoId || i.TamanhoDevolvidoId == tamanhoId, ct)
            || await Db.MaquinaCanais.AnyAsync(c => c.TamanhoId == tamanhoId, ct)
            || await Db.FuncionarioTamanhosFixados.AnyAsync(f => f.TamanhoId == tamanhoId || f.TamanhoSugeridoId == tamanhoId, ct);
        if (temUso) { Erro("Tamanho com estoque ou histórico não pode ser excluído."); return Redirect($"/produtos/detalhe/{id}?tab=tamanhos"); }
        Db.ProdutoTamanhos.Remove(tam);
        await Db.SaveChangesAsync(ct);
        Ok("Tamanho excluído.");
        return Redirect($"/produtos/detalhe/{id}?tab=tamanhos");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AdicionarCertificado(Guid id, string nome, string numero, string? dataValidade, CancellationToken ct)
    {
        if (!await PodeEditar("produtos")) return Negar();
        var produto = await Db.Produtos.FirstOrDefaultAsync(p => p.Id == id && p.EmpresaId == EmpresaId, ct);
        if (produto == null) return NotFound();
        nome = (nome ?? "").Trim(); numero = (numero ?? "").Trim();
        if (nome.Length == 0 || numero.Length == 0) { Erro("Informe nome e número do certificado."); return Redirect($"/produtos/detalhe/{id}?tab=certificados"); }
        // Validade: aceita ISO (yyyy-MM-dd, do input date) e pt-BR (dd/MM/yyyy);
        // formato inválido é erro visível, nunca descarte silencioso.
        DateOnly? validade = null;
        if (!string.IsNullOrWhiteSpace(dataValidade))
        {
            if (!DateOnly.TryParseExact(dataValidade.Trim(), new[] { "yyyy-MM-dd", "dd/MM/yyyy", "dd/MM/yy" }, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var dv))
            { Erro("Validade inválida. Use dd/MM/aaaa."); return Redirect($"/produtos/detalhe/{id}?tab=certificados"); }
            validade = dv;
        }
        if (await Db.ProdutoCertificados.AnyAsync(c => c.ProdutoId == id && c.Numero.ToLower() == numero.ToLower(), ct)) { Erro("Já existe um certificado com este número."); return Redirect($"/produtos/detalhe/{id}?tab=certificados"); }
        Db.ProdutoCertificados.Add(new ProdutoCertificado { EmpresaId = EmpresaId, ProdutoId = id, Nome = nome, Numero = numero, DataValidade = validade });
        await Db.SaveChangesAsync(ct);
        Ok("Certificado adicionado.");
        return Redirect($"/produtos/detalhe/{id}?tab=certificados");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ExcluirCertificado(Guid id, Guid certificadoId, CancellationToken ct)
    {
        if (!await PodeEditar("produtos")) return Negar();
        var cert = await Db.ProdutoCertificados.FirstOrDefaultAsync(c => c.Id == certificadoId && c.ProdutoId == id && c.EmpresaId == EmpresaId, ct);
        if (cert == null) return NotFound();
        // BUG-146: checa também movimentações, devoluções, trocas e canais de máquina.
        var temUso = await Db.SaldosEstoque.AnyAsync(s => s.CertificadoId == certificadoId && s.Quantidade > 0, ct)
            || await Db.RetiradaItens.AnyAsync(i => i.CertificadoId == certificadoId, ct)
            || await Db.MovimentacoesEstoque.AnyAsync(m => m.CertificadoId == certificadoId, ct)
            || await Db.DevolucaoItens.AnyAsync(i => i.CertificadoId == certificadoId, ct)
            || await Db.TrocaItens.AnyAsync(i => i.CertificadoNovoId == certificadoId || i.CertificadoDevolvidoId == certificadoId, ct)
            || await Db.MaquinaCanais.AnyAsync(c => c.CertificadoId == certificadoId, ct);
        if (temUso) { Erro("Certificado com estoque ou histórico não pode ser excluído."); return Redirect($"/produtos/detalhe/{id}?tab=certificados"); }
        Db.ProdutoCertificados.Remove(cert);
        await Db.SaveChangesAsync(ct);
        Ok("Certificado excluído.");
        return Redirect($"/produtos/detalhe/{id}?tab=certificados");
    }

    [HttpGet]
    public async Task<IActionResult> Imagem(Guid id, CancellationToken ct)
    {
        if (!await PodeVer("produtos")) return Forbid();
        var produto = await Db.Produtos.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id && p.EmpresaId == EmpresaId, ct);
        if (produto == null || string.IsNullOrWhiteSpace(produto.ImagemStorageKey)) return NotFound();
        if (!await _storage.ExisteAsync(produto.ImagemStorageKey, ct)) return NotFound();
        var bytes = await _storage.LerAsync(produto.ImagemStorageKey, ct);
        return File(bytes, produto.ImagemContentType ?? "image/png");
    }

    [HttpGet]
    public async Task<IActionResult> Exportar(int formato = 1, string? busca = null, CancellationToken ct = default)
    {
        if (!await PodeVer("produtos")) return Negar();
        var arquivo = await _exportDados.ExportarAsync(EmpresaId, "produtos", new RelatorioFiltro { Texto = busca, Formato = formato }, ct);
        await Audit.RegistrarAsync("Exportar", "Produtos", null, $"Exportação de produtos ({arquivo.NomeArquivo}).");
        return File(arquivo.Bytes, arquivo.ContentType, arquivo.NomeArquivo);
    }

    [HttpGet]
    public async Task<IActionResult> Importar()
    {
        if (!await PodeEditar("produtos")) return Negar();
        Pagina("Importar Produtos", "Importe produtos via CSV ou XLSX", "produtos");
        return View("~/Views/Shared/Importar.cshtml", NovoVm());
    }

    private static ImportarVm NovoVm() => new()
    {
        Titulo = "Importar Produtos", VoltarUrl = "/produtos", AcaoUrl = "/produtos/Importar", ModeloUrl = "/produtos/Modelo"
    };

    [HttpGet]
    public IActionResult Modelo()
    {
        var headers = new[] { "Nome", "TempoMaximoUsoDias", "RetiradaObrigatoria", "UnidadesPorEmbalagem", "UnidadeMedida", "PermiteDevolucao", "EstoqueMinimo" };
        var exemplo = new[] { "Luva de Vaqueta", "90", "Herdar", "1", "PAR", "Sim", "10" };
        return File(_import.GerarModelo(headers, exemplo), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "modelo-produtos.xlsx");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(12 * 1024 * 1024)]
    public async Task<IActionResult> Importar(IFormFile? arquivo, string modo = "criar", bool simular = false, CancellationToken ct = default)
    {
        if (!await PodeEditar("produtos")) return Negar();
        Pagina("Importar Produtos", "Importe produtos via CSV ou XLSX", "produtos");
        var vm = NovoVm(); vm.Modo = modo; vm.NomeArquivo = arquivo?.FileName;
        if (arquivo == null || arquivo.Length == 0) { vm.Erro = "Selecione um arquivo CSV ou XLSX."; return View("~/Views/Shared/Importar.cshtml", vm); }
        if (arquivo.Length > 10 * 1024 * 1024) { vm.Erro = "O arquivo excede o limite de 10 MB."; return View("~/Views/Shared/Importar.cshtml", vm); }
        var ext = Path.GetExtension(arquivo.FileName).ToLowerInvariant();
        if (ext is not (".csv" or ".xlsx")) { vm.Erro = "Extensão não permitida. Envie um arquivo .csv ou .xlsx."; return View("~/Views/Shared/Importar.cshtml", vm); }
        List<Dictionary<string, string>> linhas;
        try { await using var s = arquivo.OpenReadStream(); linhas = await _import.LerAsync(s, arquivo.FileName, ct); }
        catch (Exception ex) { vm.Erro = $"Não foi possível ler o arquivo: {ex.Message}"; return View("~/Views/Shared/Importar.cshtml", vm); }
        var resultado = new ImportResultado { Simulado = simular };
        await using var tx = await Db.Database.BeginTransactionAsync(ct);
        var num = 1;
        foreach (var linha in linhas)
        {
            num++; resultado.TotalLinhas++;
            string Val(string k) => linha.TryGetValue(k, out var v) ? (v ?? "").Trim() : "";
            // BUG-146: no modo atualizar só altera as colunas presentes no arquivo (mesma regra do BUG-121).
            bool TemColuna(string k) => linha.ContainsKey(k);
            var nome = Val("Nome");
            if (nome.Length == 0) { resultado.Erros.Add(new ImportErro(num, "Nome é obrigatório.")); continue; }
            var existente = await Db.Produtos.FirstOrDefaultAsync(p => p.EmpresaId == EmpresaId && p.Nome.ToLower() == nome.ToLower(), ct);
            int? tempo = null;
            if (TemColuna("TempoMaximoUsoDias"))
            {
                if (!int.TryParse(Val("TempoMaximoUsoDias"), out var t) || t <= 0) { resultado.Erros.Add(new ImportErro(num, "TempoMaximoUsoDias inválido.")); continue; }
                tempo = t;
            }
            else if (existente == null) { resultado.Erros.Add(new ImportErro(num, "TempoMaximoUsoDias é obrigatório.")); continue; }
            int? ret = null;
            if (TemColuna("RetiradaObrigatoria"))
                ret = Val("RetiradaObrigatoria").ToLowerInvariant() switch { "1" or "habilitada" or "sim" => 1, "2" or "desabilitada" or "não" or "nao" => 2, _ => 0 };
            decimal? embalagem = null; var temEmbalagem = TemColuna("UnidadesPorEmbalagem");
            if (temEmbalagem)
            {
                var emb = Val("UnidadesPorEmbalagem");
                if (emb.Length > 0) { if (!decimal.TryParse(emb.Replace(',', '.'), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var e) || e <= 0) { resultado.Erros.Add(new ImportErro(num, "UnidadesPorEmbalagem inválida.")); continue; } embalagem = e; }
            }
            bool? permite = null;
            if (TemColuna("PermiteDevolucao"))
            {
                var pv = Val("PermiteDevolucao").ToLowerInvariant();
                if (pv.Length > 0 && pv is not ("sim" or "1" or "true" or "s" or "nao" or "não" or "0" or "false" or "n"))
                { resultado.Erros.Add(new ImportErro(num, "PermiteDevolucao inválido (use Sim/Não).")); continue; }
                permite = pv is "" or "sim" or "1" or "true" or "s";
            }
            decimal? minimo = null; var temMinimo = TemColuna("EstoqueMinimo");
            if (temMinimo)
            {
                var min = Val("EstoqueMinimo");
                if (min.Length > 0) { if (!decimal.TryParse(min.Replace(',', '.'), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var m) || m < 0) { resultado.Erros.Add(new ImportErro(num, "EstoqueMinimo inválido.")); continue; } minimo = m; }
            }
            string? unidade = null;
            if (TemColuna("UnidadeMedida")) { var un = Val("UnidadeMedida"); unidade = un.Length == 0 ? "UN" : un; }
            if (existente != null)
            {
                if (modo == "criar") { resultado.Erros.Add(new ImportErro(num, "Produto já existe.")); continue; }
                if (tempo.HasValue) existente.TempoMaximoUsoDias = tempo.Value;
                if (ret.HasValue) existente.RetiradaObrigatoria = ret.Value;
                if (temEmbalagem) existente.UnidadesPorEmbalagem = embalagem;
                if (unidade != null) existente.UnidadeMedida = unidade;
                if (permite.HasValue) existente.PermiteDevolucao = permite.Value;
                if (temMinimo) existente.EstoqueMinimo = minimo;
                existente.AtualizadoEmUtc = Dt.UtcNow;
                var valExistente = new ProdutoValidator().Validate(existente);
                if (!valExistente.IsValid) { resultado.Erros.Add(new ImportErro(num, string.Join(" ", valExistente.Errors.Select(x => x.ErrorMessage)))); continue; }
                resultado.Atualizados++;
            }
            else
            {
                if (modo == "atualizar") { resultado.Erros.Add(new ImportErro(num, "Produto não encontrado para atualizar.")); continue; }
                var novo = new Produto
                {
                    EmpresaId = EmpresaId, Nome = nome, TempoMaximoUsoDias = tempo ?? 30, RetiradaObrigatoria = ret ?? 0,
                    UnidadesPorEmbalagem = embalagem, UnidadeMedida = unidade ?? "UN", PermiteDevolucao = permite ?? true, EstoqueMinimo = minimo
                };
                var valNovo = new ProdutoValidator().Validate(novo);
                if (!valNovo.IsValid) { resultado.Erros.Add(new ImportErro(num, string.Join(" ", valNovo.Errors.Select(x => x.ErrorMessage)))); continue; }
                Db.Produtos.Add(novo);
                resultado.Criados++;
            }
            await Db.SaveChangesAsync(ct);
        }
        if (resultado.Erros.Count > 0 || simular)
        {
            await tx.RollbackAsync(ct); Db.ChangeTracker.Clear(); vm.Resultado = resultado;
            return View("~/Views/Shared/Importar.cshtml", vm);
        }
        await tx.CommitAsync(ct);
        // BUG-146: importação agora entra na trilha de auditoria (como a de funcionários).
        await Audit.RegistrarAsync("Importar", "Produtos", null, $"Importação: {resultado.Criados} criado(s), {resultado.Atualizados} atualizado(s).");
        Ok($"Importação concluída: {resultado.Criados} criado(s), {resultado.Atualizados} atualizado(s).");
        return Redirect("/produtos");
    }
}

public class ArmazensController : BaseController
{
    private readonly ExportacaoDadosService _exportDados;
    public ArmazensController(AppDbContext db, ITenantContext tenant, ICurrentUser user, IDateTimeProvider dt, IAuditService audit,
        PermissionService perm, IConfiguration cfg, ExportacaoDadosService exportDados) : base(db, tenant, user, dt, audit, perm, cfg)
    { _exportDados = exportDados; }

    public async Task<IActionResult> Index(string? busca, int pagina = 1, CancellationToken ct = default)
    {
        if (!await PodeVer("armazens")) return Negar();
        Pagina("Armazéns", "Pontos de entrega e estoques", "armazens");
        var q = Db.Armazens.Where(a => a.EmpresaId == EmpresaId);
        if (!string.IsNullOrWhiteSpace(busca)) q = q.Where(a => a.Nome.Contains(busca.Trim()));
        var total = await q.CountAsync(ct);
        var totalPaginas = Math.Max(1, (int)Math.Ceiling(total / 20.0));
        pagina = Math.Clamp(pagina, 1, totalPaginas);
        var itens = await q.OrderBy(a => a.Nome).Skip((pagina - 1) * 20).Take(20).ToListAsync(ct);
        ViewBag.Pagina = pagina; ViewBag.TotalPaginas = totalPaginas; ViewBag.Total = total; ViewBag.Busca = busca;
        ViewBag.PodeEditar = await PodeEditar("armazens");
        return View(itens);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Criar(string nome, TipoArmazem tipo, CancellationToken ct)
    {
        if (!await PodeEditar("armazens")) return Negar();
        nome = (nome ?? "").Trim();
        if (nome.Length == 0 || nome.Length > 120) { Erro("Informe um nome de 1 a 120 caracteres."); return Redirect("/armazens"); }
        if (await Db.Armazens.AnyAsync(a => a.EmpresaId == EmpresaId && a.Nome.ToLower() == nome.ToLower(), ct)) { Erro("Já existe um armazém com este nome."); return Redirect("/armazens"); }
        var armazem = new Armazem { EmpresaId = EmpresaId, Nome = nome, Tipo = tipo, Ativo = true };
        Db.Armazens.Add(armazem);
        await Db.SaveChangesAsync(ct);
        Ok("Armazém criado com sucesso.");
        return Redirect($"/armazens/detalhe/{armazem.Id}");
    }

    public async Task<IActionResult> Detalhe(Guid id, string? busca, int pagina = 1, CancellationToken ct = default)
    {
        if (!await PodeVer("armazens")) return Negar();
        var armazem = await Db.Armazens.FirstOrDefaultAsync(a => a.Id == id && a.EmpresaId == EmpresaId, ct);
        if (armazem == null) return NotFound();
        Pagina(armazem.Nome, $"Armazém · {(armazem.Tipo == TipoArmazem.PontoEntrega ? "Ponto de Entrega" : "Estoque")}", "armazens");
        var regras = (await ObterGuiaAsync()).Regras;
        var q = Db.SaldosEstoque.Include(s => s.Produto).Include(s => s.Tamanho).Include(s => s.Certificado)
            .Where(s => s.EmpresaId == EmpresaId && s.ArmazemId == id);
        if (!string.IsNullOrWhiteSpace(busca)) q = q.Where(s => s.Produto!.Nome.Contains(busca.Trim()));
        var total = await q.CountAsync(ct);
        var totalPaginas = Math.Max(1, (int)Math.Ceiling(total / 20.0));
        pagina = Math.Clamp(pagina, 1, totalPaginas);
        var saldos = await q.OrderBy(s => s.Produto!.Nome).ThenBy(s => s.Tamanho!.Nome).Skip((pagina - 1) * 20).Take(20).ToListAsync(ct);
        var vm = new ArmazemDetalheVm
        {
            Armazem = armazem, Busca = busca, Pagina = pagina, TotalPaginas = totalPaginas, Total = total, PodeEditar = await PodeEditar("armazens"),
            Saldos = saldos.Select(s =>
            {
                var minimo = s.EstoqueMinimo ?? s.Produto?.EstoqueMinimo ?? regras.EstoqueBaixoPadrao;
                var situacao = s.Quantidade <= 0 ? "Sem estoque" : s.Quantidade <= minimo ? "Estoque baixo" : "Normal";
                return new SaldoVm { Saldo = s, Minimo = minimo, Situacao = situacao };
            }).ToList()
        };
        return View(vm);
    }

    // BUG-063: Ativo funcional — alterna ativo/inativo (inativo some dos preparos e é rejeitado no servidor).
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AlternarAtivo(Guid id, CancellationToken ct)
    {
        if (!await PodeEditar("armazens")) return Negar();
        var armazem = await Db.Armazens.FirstOrDefaultAsync(a => a.Id == id && a.EmpresaId == EmpresaId, ct);
        if (armazem == null) return NotFound();
        armazem.Ativo = !armazem.Ativo;
        armazem.AtualizadoEmUtc = Dt.UtcNow;
        await Db.SaveChangesAsync(ct);
        await Audit.RegistrarAsync(armazem.Ativo ? "Ativar" : "Desativar", "Armazem", id.ToString(), $"Armazém {armazem.Nome} {(armazem.Ativo ? "ativado" : "desativado")}.");
        Ok(armazem.Ativo ? "Armazém ativado." : "Armazém desativado (não aparece nos preparos).");
        return Redirect("/armazens");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Excluir(Guid id, CancellationToken ct)
    {
        if (!await PodeEditar("armazens")) return Negar();
        var armazem = await Db.Armazens.FirstOrDefaultAsync(a => a.Id == id && a.EmpresaId == EmpresaId, ct);
        if (armazem == null) return NotFound();
        // BUG-146: inclui pontos de entrega e sessões de entrega (pendentes/confirmadas) vinculados ao armazém.
        var temVinculos = await Db.SaldosEstoque.AnyAsync(s => s.ArmazemId == id, ct) || await Db.MovimentacoesEstoque.AnyAsync(m => m.ArmazemId == id, ct)
            || await Db.Retiradas.AnyAsync(r => r.ArmazemId == id, ct) || await Db.Devolucoes.AnyAsync(d => d.ArmazemId == id, ct) || await Db.Trocas.AnyAsync(t => t.ArmazemId == id, ct)
            || await Db.PontosEntrega.AnyAsync(p => p.ArmazemId == id, ct) || await Db.EntregasPendentes.AnyAsync(e => e.ArmazemId == id, ct);
        if (temVinculos) { Erro("Armazém com saldos, movimentações ou pontos de entrega não pode ser excluído."); return Redirect("/armazens"); }
        Db.Armazens.Remove(armazem);
        await Db.SaveChangesAsync(ct);
        Ok("Armazém excluído.");
        return Redirect("/armazens");
    }

    [HttpGet]
    public async Task<IActionResult> ExportarEstoque(Guid id, int formato = 1, string? busca = null, CancellationToken ct = default)
    {
        if (!await PodeVer("armazens")) return Negar();
        var arquivo = await _exportDados.ExportarAsync(EmpresaId, "estoque", new RelatorioFiltro { ArmazemId = id, Texto = busca, Formato = formato }, ct);
        await Audit.RegistrarAsync("Exportar", "Estoque", id.ToString(), $"Relatório de estoque exportado ({arquivo.NomeArquivo}).");
        return File(arquivo.Bytes, arquivo.ContentType, arquivo.NomeArquivo);
    }

    [HttpGet]
    public async Task<IActionResult> ExportarMovimentacao(Guid id, int formato = 1, DateOnly? inicio = null, DateOnly? fim = null, CancellationToken ct = default)
    {
        if (!await PodeVer("armazens")) return Negar();
        var arquivo = await _exportDados.ExportarAsync(EmpresaId, "movimentacoes", new RelatorioFiltro { ArmazemId = id, Inicio = inicio, Fim = fim, Formato = formato }, ct);
        await Audit.RegistrarAsync("Exportar", "Movimentacoes", id.ToString(), $"Relatório de movimentação exportado ({arquivo.NomeArquivo}).");
        return File(arquivo.Bytes, arquivo.ContentType, arquivo.NomeArquivo);
    }
}

public class MovimentacoesController : BaseController
{
    private readonly IEstoqueService _estoque;
    private readonly ExportacaoDadosService _exportDados;
    public MovimentacoesController(AppDbContext db, ITenantContext tenant, ICurrentUser user, IDateTimeProvider dt, IAuditService audit,
        PermissionService perm, IConfiguration cfg, IEstoqueService estoque, ExportacaoDadosService exportDados) : base(db, tenant, user, dt, audit, perm, cfg)
    { _estoque = estoque; _exportDados = exportDados; }

    public async Task<IActionResult> Index(Guid? armazemId, Guid? produtoId, DateOnly? inicio, DateOnly? fim, int pagina = 1, CancellationToken ct = default)
    {
        if (!await PodeVer("movimentacoes") && !await PodeVer("estoque")) return Negar();
        Pagina("Movimentações", "Histórico imutável de entradas, ajustes, transferências e transações", "movimentacoes");
        var q = Db.MovimentacoesEstoque.Where(m => m.EmpresaId == EmpresaId);
        if (armazemId.HasValue) q = q.Where(m => m.ArmazemId == armazemId.Value);
        if (produtoId.HasValue) q = q.Where(m => m.ProdutoId == produtoId.Value);
        if (inicio.HasValue) { var i = InicioDiaUtc(inicio.Value); q = q.Where(m => m.CriadoEmUtc >= i); }
        if (fim.HasValue) { var f = InicioDiaUtc(fim.Value.AddDays(1)); q = q.Where(m => m.CriadoEmUtc < f); }
        var total = await q.CountAsync(ct);
        var totalPaginas = Math.Max(1, (int)Math.Ceiling(total / 20.0));
        pagina = Math.Clamp(pagina, 1, totalPaginas);
        var itens = await q.OrderByDescending(m => m.CriadoEmUtc).Skip((pagina - 1) * 20).Take(20).ToListAsync(ct);
        var vm = new MovimentacoesVm
        {
            Itens = itens, Pagina = pagina, TotalPaginas = totalPaginas, Total = total,
            ArmazemId = armazemId, ProdutoId = produtoId, Inicio = inicio, Fim = fim,
            OpcoesArmazens = await Db.Armazens.IgnoreQueryFilters().Where(a => a.EmpresaId == EmpresaId).OrderBy(a => a.Nome).ToListAsync(ct),
            OpcoesProdutos = await Db.Produtos.IgnoreQueryFilters().Where(p => p.EmpresaId == EmpresaId).OrderBy(p => p.Nome).ToListAsync(ct),
            PodeEditar = await PodeEditar("estoque") || await PodeEditar("movimentacoes"),
            Armazens = await Db.Armazens.IgnoreQueryFilters().Where(a => a.EmpresaId == EmpresaId).ToDictionaryAsync(a => a.Id, a => a.Nome, ct),
            Produtos = await Db.Produtos.IgnoreQueryFilters().Where(p => p.EmpresaId == EmpresaId).ToDictionaryAsync(p => p.Id, p => p.Nome, ct),
            Tamanhos = await Db.ProdutoTamanhos.IgnoreQueryFilters().Where(t => t.EmpresaId == EmpresaId).ToDictionaryAsync(t => t.Id, t => t.Nome, ct)
        };
        return View(vm);
    }

    [HttpGet]
    public async Task<IActionResult> Nova(CancellationToken ct)
    {
        if (!await PodeEditar("estoque") && !await PodeEditar("movimentacoes")) return Negar();
        Pagina("Nova movimentação", "Entrada, ajuste ou transferência entre armazéns", "movimentacoes");
        await CarregarOpcoesAsync(ct);
        return View();
    }

    private async Task CarregarOpcoesAsync(CancellationToken ct)
    {
        ViewBag.Armazens = await Db.Armazens.OrderBy(a => a.Nome).ToListAsync(ct);
        var produtos = await Db.Produtos.Include(p => p.Tamanhos).Include(p => p.Certificados).Where(p => p.Ativo).OrderBy(p => p.Nome).ToListAsync(ct);
        ViewBag.Produtos = produtos;
        ViewBag.ProdutosJson = System.Text.Json.JsonSerializer.Serialize(produtos.Select(p => new
        {
            id = p.Id, nome = p.Nome,
            tamanhos = p.Tamanhos.Select(t => new { id = t.Id, nome = t.Nome, codigo = t.Codigo }),
            certificados = p.Certificados.Select(c => new { id = c.Id, numero = c.Numero })
        }));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Executar(string tipo, Guid armazemId, Guid? armazemDestinoId, Guid produtoId, Guid tamanhoId, Guid? certificadoId,
        decimal quantidade = 0, decimal? novaQuantidade = null, string? motivo = null, CancellationToken ct = default)
    {
        if (!await PodeEditar("estoque") && !await PodeEditar("movimentacoes")) return Negar();
        OperacaoResultado resultado;
        switch ((tipo ?? "").ToLowerInvariant())
        {
            case "entrada":
                resultado = await _estoque.RegistrarEntradaAsync(armazemId, produtoId, tamanhoId, certificadoId, quantidade, motivo, UserAtual.Id, ct: ct);
                break;
            case "ajuste":
                resultado = await _estoque.AjustarAsync(armazemId, produtoId, tamanhoId, certificadoId, novaQuantidade ?? -1, motivo ?? "", UserAtual.Id, ct);
                break;
            case "transferencia":
                if (!armazemDestinoId.HasValue) { Erro("Informe o armazém de destino."); return Redirect("/movimentacoes/nova"); }
                resultado = await _estoque.TransferirAsync(armazemId, armazemDestinoId.Value, produtoId, tamanhoId, certificadoId, quantidade, motivo, UserAtual.Id, ct);
                break;
            default:
                Erro("Tipo de movimentação inválido.");
                return Redirect("/movimentacoes/nova");
        }
        if (resultado.Ok)
        {
            await Audit.RegistrarAsync("Movimentacao", "Estoque", resultado.Id?.ToString(), $"Movimentação ({tipo}) registrada. {resultado.Mensagem}");
            Ok(resultado.Mensagem ?? "Movimentação registrada.");
            return Redirect("/movimentacoes");
        }
        Erro(resultado.Mensagem ?? "Não foi possível registrar a movimentação.");
        return Redirect("/movimentacoes/nova");
    }

    [HttpGet]
    public async Task<IActionResult> Exportar(int formato = 1, Guid? armazemId = null, Guid? produtoId = null, DateOnly? inicio = null, DateOnly? fim = null, CancellationToken ct = default)
    {
        if (!await PodeVer("movimentacoes") && !await PodeVer("estoque")) return Negar();
        var arquivo = await _exportDados.ExportarAsync(EmpresaId, "movimentacoes", new RelatorioFiltro { ArmazemId = armazemId, ProdutoId = produtoId, Inicio = inicio, Fim = fim, Formato = formato }, ct);
        await Audit.RegistrarAsync("Exportar", "Movimentacoes", null, $"Exportação de movimentações ({arquivo.NomeArquivo}).");
        return File(arquivo.Bytes, arquivo.ContentType, arquivo.NomeArquivo);
    }
}

public static class ArquivoValidacao
{
    public static string? ValidarImagem(IFormFile arquivo)
    {
        if (arquivo.Length > 2 * 1024 * 1024) return "A imagem deve ter no máximo 2 MB.";
        var ext = Path.GetExtension(arquivo.FileName).ToLowerInvariant();
        if (ext is not (".png" or ".jpg" or ".jpeg")) return "Formato inválido. Envie uma imagem PNG ou JPG.";
        using var s = arquivo.OpenReadStream();
        var header = new byte[8];
        var lidos = s.Read(header, 0, 8);
        var png = lidos >= 8 && header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47;
        var jpg = lidos >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF;
        return png || jpg ? null : "O conteúdo do arquivo não é uma imagem PNG ou JPG válida.";
    }

    public static string? ValidarPdf(IFormFile arquivo)
    {
        if (arquivo.Length > 20 * 1024 * 1024) return "O PDF deve ter no máximo 20 MB.";
        var ext = Path.GetExtension(arquivo.FileName).ToLowerInvariant();
        if (ext != ".pdf") return "Formato inválido. Envie um arquivo PDF.";
        using var s = arquivo.OpenReadStream();
        var header = new byte[5];
        var lidos = s.Read(header, 0, 5);
        var ok = lidos == 5 && header[0] == 0x25 && header[1] == 0x50 && header[2] == 0x44 && header[3] == 0x46 && header[4] == 0x2D;
        return ok ? null : "O conteúdo do arquivo não é um PDF válido.";
    }

    public static string? ValidarVideo(IFormFile arquivo)
    {
        if (arquivo.Length > 100 * 1024 * 1024) return "O vídeo deve ter no máximo 100 MB.";
        var ext = Path.GetExtension(arquivo.FileName).ToLowerInvariant();
        if (ext is not (".mp4" or ".webm")) return "Formato inválido. Envie um vídeo MP4 ou WebM.";
        using var s = arquivo.OpenReadStream();
        var header = new byte[12];
        var lidos = s.Read(header, 0, 12);
        var mp4 = lidos >= 8 && header[4] == 0x66 && header[5] == 0x74 && header[6] == 0x79 && header[7] == 0x70;
        var webm = lidos >= 4 && header[0] == 0x1A && header[1] == 0x45 && header[2] == 0xDF && header[3] == 0xA3;
        return mp4 || webm ? null : "O conteúdo do arquivo não é um vídeo MP4 ou WebM válido.";
    }

    public static string DetectarContentType(string nome, byte[] bytes)
    {
        if (bytes.Length >= 4 && bytes[0] == 0x89 && bytes[1] == 0x50) return "image/png";
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xD8) return "image/jpeg";
        var ext = Path.GetExtension(nome).ToLowerInvariant();
        return ext switch { ".webm" => "video/webm", ".mp4" => "video/mp4", ".pdf" => "application/pdf", ".png" => "image/png", ".jpg" or ".jpeg" => "image/jpeg", _ => "application/octet-stream" };
    }
}
