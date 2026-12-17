using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NewWebEpi.Application;
using NewWebEpi.Domain;
using NewWebEpi.Infrastructure.Persistence;
using NewWebEpi.Infrastructure.Services;
using NewWebEpi.Web.Models;
using NewWebEpi.Web.Services;

namespace NewWebEpi.Web.Controllers;

public enum ModoImportacao { Criar, Atualizar, CriarAtualizar }

public record ImportLinhaResultado(bool Ok, string? Erro, bool Criado = false);

public abstract class CatalogoBaseController : BaseController
{
    protected readonly IImportService ImportService;
    protected readonly ExportacaoDadosService ExportacaoDados;

    protected CatalogoBaseController(AppDbContext db, ITenantContext tenant, ICurrentUser user, IDateTimeProvider dt, IAuditService audit,
        PermissionService perm, IConfiguration cfg, IImportService importService, ExportacaoDadosService exportacaoDados)
        : base(db, tenant, user, dt, audit, perm, cfg)
    { ImportService = importService; ExportacaoDados = exportacaoDados; }

    protected abstract string EntidadeKey { get; }
    protected abstract string Titulo { get; }
    protected abstract string Rota { get; }
    protected abstract string Singular { get; }
    protected virtual bool TemCodigo => false;
    protected abstract string[] ImportHeaders { get; }
    protected abstract string[] ImportExemplo { get; }
    protected abstract Task<List<CatalogoItemVm>> ListarAsync(string? busca, CancellationToken ct);
    protected abstract Task<(bool Ok, string? Erro)> SalvarAsync(Guid? id, string nome, string? codigo, CancellationToken ct);
    protected abstract Task<(bool Ok, string? Erro)> ExcluirAsync(Guid id, CancellationToken ct);
    protected abstract Task<ImportLinhaResultado> ImportarLinhaAsync(Dictionary<string, string> linha, ModoImportacao modo, CancellationToken ct);

    [HttpGet]
    public async Task<IActionResult> Index(string? busca, int pagina = 1, CancellationToken ct = default)
    {
        if (!await PodeVer(EntidadeKey)) return Negar();
        Pagina(Titulo, $"Cadastro de {Titulo.ToLowerInvariant()}", Rota.TrimStart('/'));
        var todos = await ListarAsync(busca, ct);
        var total = todos.Count;
        var totalPaginas = Math.Max(1, (int)Math.Ceiling(total / 20.0));
        pagina = Math.Clamp(pagina, 1, totalPaginas);
        var vm = new CatalogoVm
        {
            Titulo = Titulo, Rota = Rota, Entidade = EntidadeKey, Singular = Singular, TemCodigo = TemCodigo,
            PodeEditar = await PodeEditar(EntidadeKey), Itens = todos.Skip((pagina - 1) * 20).Take(20).ToList(),
            Pagina = pagina, TotalPaginas = totalPaginas, Total = total, Busca = busca
        };
        return View("~/Views/Shared/Catalogo/Index.cshtml", vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Salvar(Guid? id, string nome, string? codigo, CancellationToken ct = default)
    {
        if (!await PodeEditar(EntidadeKey)) return Negar();
        var (ok, erro) = await SalvarAsync(id, nome, codigo, ct);
        if (ok) Ok(id.HasValue ? $"{Singular} atualizado(a) com sucesso." : $"{Singular} adicionado(a) com sucesso.");
        else Erro(erro ?? "Não foi possível salvar.");
        return RedirectToAction("Index");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Excluir(Guid id, CancellationToken ct = default)
    {
        if (!await PodeEditar(EntidadeKey)) return Negar();
        var (ok, erro) = await ExcluirAsync(id, ct);
        if (ok) Ok($"{Singular} excluído(a) com sucesso.");
        else Erro(erro ?? "Não foi possível excluir.");
        return RedirectToAction("Index");
    }

    [HttpGet]
    public async Task<IActionResult> Exportar(int formato = 1, string? busca = null, CancellationToken ct = default)
    {
        if (!await PodeVer(EntidadeKey)) return Negar();
        var arquivo = await ExportacaoDados.ExportarAsync(EmpresaId, EntidadeKey, new RelatorioFiltro { Texto = busca, Formato = formato }, ct);
        await Audit.RegistrarAsync("Exportar", EntidadeKey, null, $"Exportação de {Titulo} ({arquivo.NomeArquivo}).");
        return File(arquivo.Bytes, arquivo.ContentType, arquivo.NomeArquivo);
    }

    [HttpGet]
    public async Task<IActionResult> Importar()
    {
        if (!await PodeEditar(EntidadeKey)) return Negar();
        Pagina($"Importar {Titulo}", "Importe registros via CSV ou XLSX com validação antes de gravar", Rota.TrimStart('/'));
        return View("~/Views/Shared/Importar.cshtml", NovoImportarVm());
    }

    [HttpGet]
    public async Task<IActionResult> Modelo()
    {
        if (!await PodeVer(EntidadeKey)) return Negar();
        return File(ImportService.GerarModelo(ImportHeaders, ImportExemplo), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"modelo-{EntidadeKey}.xlsx");
    }

    private ImportarVm NovoImportarVm() => new()
    {
        Titulo = $"Importar {Titulo}", VoltarUrl = Rota, AcaoUrl = $"{Rota}/ImportarArquivo", ModeloUrl = $"{Rota}/Modelo"
    };

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(12 * 1024 * 1024)]
    public async Task<IActionResult> ImportarArquivo(IFormFile? arquivo, string modo = "criar", bool simular = false, CancellationToken ct = default)
    {
        if (!await PodeEditar(EntidadeKey)) return Negar();
        Pagina($"Importar {Titulo}", "Importe registros via CSV ou XLSX com validação antes de gravar", Rota.TrimStart('/'));
        var vm = NovoImportarVm();
        vm.Modo = modo;
        var (erroArquivo, linhas) = await ValidarELerArquivoAsync(arquivo, ct);
        if (erroArquivo != null)
        {
            vm.Erro = erroArquivo; vm.NomeArquivo = arquivo?.FileName;
            return View("~/Views/Shared/Importar.cshtml", vm);
        }
        vm.NomeArquivo = arquivo!.FileName;
        var modoEnum = modo switch { "atualizar" => ModoImportacao.Atualizar, "criar_atualizar" => ModoImportacao.CriarAtualizar, _ => ModoImportacao.Criar };
        var resultado = new ImportResultado { Simulado = simular };
        await using var tx = await Db.Database.BeginTransactionAsync(ct);
        var linhaNum = 1;
        foreach (var linha in linhas)
        {
            linhaNum++;
            resultado.TotalLinhas++;
            try
            {
                var r = await ImportarLinhaAsync(linha, modoEnum, ct);
                if (!r.Ok) { resultado.Erros.Add(new ImportErro(linhaNum, r.Erro ?? "Linha inválida.")); continue; }
                if (r.Criado) resultado.Criados++; else resultado.Atualizados++;
            }
            catch (DbUpdateException)
            {
                resultado.Erros.Add(new ImportErro(linhaNum, "Registro duplicado ou inválido."));
            }
        }
        if (resultado.Erros.Count > 0 || simular)
        {
            await tx.RollbackAsync(ct);
            Db.ChangeTracker.Clear();
            vm.Resultado = resultado;
            return View("~/Views/Shared/Importar.cshtml", vm);
        }
        await tx.CommitAsync(ct);
        await Audit.RegistrarAsync("Importar", EntidadeKey, null, $"Importação: {resultado.Criados} criado(s), {resultado.Atualizados} atualizado(s).");
        Ok($"Importação concluída: {resultado.Criados} criado(s), {resultado.Atualizados} atualizado(s).");
        return Redirect(Rota);
    }

    protected async Task<(string? Erro, List<Dictionary<string, string>> Linhas)> ValidarELerArquivoAsync(IFormFile? arquivo, CancellationToken ct)
    {
        if (arquivo == null || arquivo.Length == 0) return ("Selecione um arquivo CSV ou XLSX.", new());
        if (arquivo.Length > 10 * 1024 * 1024) return ("O arquivo excede o limite de 10 MB.", new());
        var ext = Path.GetExtension(arquivo.FileName).ToLowerInvariant();
        if (ext is not (".csv" or ".xlsx")) return ("Extensão não permitida. Envie um arquivo .csv ou .xlsx.", new());
        try
        {
            await using var stream = arquivo.OpenReadStream();
            var linhas = await ImportService.LerAsync(stream, arquivo.FileName, ct);
            if (linhas.Count == 0) return ("O arquivo não contém linhas de dados.", new());
            return (null, linhas);
        }
        catch (Exception ex)
        {
            return ($"Não foi possível ler o arquivo: {ex.Message}", new());
        }
    }
}

public class SetoresController : CatalogoBaseController
{
    public SetoresController(AppDbContext db, ITenantContext tenant, ICurrentUser user, IDateTimeProvider dt, IAuditService audit,
        PermissionService perm, IConfiguration cfg, IImportService importService, ExportacaoDadosService exportacaoDados)
        : base(db, tenant, user, dt, audit, perm, cfg, importService, exportacaoDados) { }

    protected override string EntidadeKey => "setores";
    protected override string Titulo => "Setores";
    protected override string Rota => "/setores";
    protected override string Singular => "Setor";
    protected override string[] ImportHeaders => new[] { "Nome" };
    protected override string[] ImportExemplo => new[] { "Produção" };

    protected override async Task<List<CatalogoItemVm>> ListarAsync(string? busca, CancellationToken ct)
    {
        var q = Db.Setores.Where(s => s.EmpresaId == EmpresaId);
        if (!string.IsNullOrWhiteSpace(busca)) q = q.Where(s => s.Nome.Contains(busca.Trim()));
        return await q.OrderBy(s => s.Nome).Select(s => new CatalogoItemVm { Id = s.Id, Nome = s.Nome }).ToListAsync(ct);
    }

    protected override async Task<(bool Ok, string? Erro)> SalvarAsync(Guid? id, string nome, string? codigo, CancellationToken ct)
    {
        nome = (nome ?? "").Trim();
        if (nome.Length == 0) return (false, "Informe o nome do setor.");
        if (nome.Length > 100) return (false, "O nome do setor deve ter no máximo 100 caracteres.");
        var nomeNorm = nome.ToLowerInvariant();
        var existentes = await Db.Setores.Where(s => s.EmpresaId == EmpresaId && s.Nome.ToLower() == nomeNorm).ToListAsync(ct);
        if (existentes.Any(s => s.Id != id)) return (false, "Já existe um setor com este nome.");
        if (id.HasValue)
        {
            var s = existentes.FirstOrDefault(x => x.Id == id.Value);
            if (s == null) s = await Db.Setores.FirstOrDefaultAsync(x => x.Id == id.Value && x.EmpresaId == EmpresaId, ct);
            if (s == null) return (false, "Setor não encontrado.");
            s.Nome = nome; s.AtualizadoEmUtc = Dt.UtcNow;
        }
        else
        {
            Db.Setores.Add(new Setor { EmpresaId = EmpresaId, Nome = nome });
        }
        await Db.SaveChangesAsync(ct);
        return (true, null);
    }

    protected override async Task<(bool Ok, string? Erro)> ExcluirAsync(Guid id, CancellationToken ct)
    {
        var s = await Db.Setores.FirstOrDefaultAsync(x => x.Id == id && x.EmpresaId == EmpresaId, ct);
        if (s == null) return (false, "Setor não encontrado.");
        var temFunc = await Db.Funcionarios.AnyAsync(f => f.SetorId == id, ct);
        var temNivel = await Db.NiveisAcessoSetores.AnyAsync(n => n.SetorId == id, ct);
        if (temFunc || temNivel) return (false, "Não é possível excluir o setor: existem vínculos com funcionários ou níveis de acesso. Remova os vínculos antes de excluir.");
        Db.Setores.Remove(s);
        await Db.SaveChangesAsync(ct);
        return (true, null);
    }

    protected override async Task<ImportLinhaResultado> ImportarLinhaAsync(Dictionary<string, string> linha, ModoImportacao modo, CancellationToken ct)
    {
        linha.TryGetValue("Nome", out var nomeBruto);
        var nome = (nomeBruto ?? "").Trim();
        if (nome.Length == 0) return new(false, "Nome é obrigatório.");
        if (nome.Length > 100) return new(false, "Nome deve ter no máximo 100 caracteres.");
        var existente = await Db.Setores.FirstOrDefaultAsync(s => s.EmpresaId == EmpresaId && s.Nome.ToLower() == nome.ToLower(), ct);
        if (existente != null)
        {
            if (modo == ModoImportacao.Criar) return new(false, "Setor já existe.");
            return new(true, null, Criado: false);
        }
        if (modo == ModoImportacao.Atualizar) return new(false, "Setor não encontrado para atualizar.");
        Db.Setores.Add(new Setor { EmpresaId = EmpresaId, Nome = nome });
        await Db.SaveChangesAsync(ct);
        return new(true, null, Criado: true);
    }
}

public class FuncoesController : CatalogoBaseController
{
    public FuncoesController(AppDbContext db, ITenantContext tenant, ICurrentUser user, IDateTimeProvider dt, IAuditService audit,
        PermissionService perm, IConfiguration cfg, IImportService importService, ExportacaoDadosService exportacaoDados)
        : base(db, tenant, user, dt, audit, perm, cfg, importService, exportacaoDados) { }

    protected override string EntidadeKey => "funcoes";
    protected override string Titulo => "Funções";
    protected override string Rota => "/funcoes";
    protected override string Singular => "Função";
    protected override string[] ImportHeaders => new[] { "Nome" };
    protected override string[] ImportExemplo => new[] { "Operador de Máquina" };

    protected override async Task<List<CatalogoItemVm>> ListarAsync(string? busca, CancellationToken ct)
    {
        var q = Db.Funcoes.Where(s => s.EmpresaId == EmpresaId);
        if (!string.IsNullOrWhiteSpace(busca)) q = q.Where(s => s.Nome.Contains(busca.Trim()));
        return await q.OrderBy(s => s.Nome).Select(s => new CatalogoItemVm { Id = s.Id, Nome = s.Nome }).ToListAsync(ct);
    }

    protected override async Task<(bool Ok, string? Erro)> SalvarAsync(Guid? id, string nome, string? codigo, CancellationToken ct)
    {
        nome = (nome ?? "").Trim();
        if (nome.Length == 0) return (false, "Informe o nome da função.");
        if (nome.Length > 120) return (false, "O nome da função deve ter no máximo 120 caracteres.");
        var existentes = await Db.Funcoes.Where(s => s.EmpresaId == EmpresaId && s.Nome.ToLower() == nome.ToLower()).ToListAsync(ct);
        if (existentes.Any(s => s.Id != id)) return (false, "Já existe uma função com este nome.");
        if (id.HasValue)
        {
            var f = existentes.FirstOrDefault(x => x.Id == id.Value) ?? await Db.Funcoes.FirstOrDefaultAsync(x => x.Id == id.Value && x.EmpresaId == EmpresaId, ct);
            if (f == null) return (false, "Função não encontrada.");
            f.Nome = nome; f.AtualizadoEmUtc = Dt.UtcNow;
        }
        else Db.Funcoes.Add(new Funcao { EmpresaId = EmpresaId, Nome = nome });
        await Db.SaveChangesAsync(ct);
        return (true, null);
    }

    protected override async Task<(bool Ok, string? Erro)> ExcluirAsync(Guid id, CancellationToken ct)
    {
        var f = await Db.Funcoes.FirstOrDefaultAsync(x => x.Id == id && x.EmpresaId == EmpresaId, ct);
        if (f == null) return (false, "Função não encontrada.");
        if (await Db.Funcionarios.AnyAsync(x => x.FuncaoId == id, ct))
            return (false, "Não é possível excluir a função: existem funcionários vinculados. Altere os funcionários antes de excluir.");
        Db.Funcoes.Remove(f);
        await Db.SaveChangesAsync(ct);
        return (true, null);
    }

    protected override async Task<ImportLinhaResultado> ImportarLinhaAsync(Dictionary<string, string> linha, ModoImportacao modo, CancellationToken ct)
    {
        linha.TryGetValue("Nome", out var nomeBruto);
        var nome = (nomeBruto ?? "").Trim();
        if (nome.Length == 0) return new(false, "Nome é obrigatório.");
        if (nome.Length > 120) return new(false, "Nome deve ter no máximo 120 caracteres.");
        var existente = await Db.Funcoes.FirstOrDefaultAsync(s => s.EmpresaId == EmpresaId && s.Nome.ToLower() == nome.ToLower(), ct);
        if (existente != null)
        {
            if (modo == ModoImportacao.Criar) return new(false, "Função já existe.");
            return new(true, null, Criado: false);
        }
        if (modo == ModoImportacao.Atualizar) return new(false, "Função não encontrada para atualizar.");
        Db.Funcoes.Add(new Funcao { EmpresaId = EmpresaId, Nome = nome });
        await Db.SaveChangesAsync(ct);
        return new(true, null, Criado: true);
    }
}

public class CentrosCustoController : CatalogoBaseController
{
    public CentrosCustoController(AppDbContext db, ITenantContext tenant, ICurrentUser user, IDateTimeProvider dt, IAuditService audit,
        PermissionService perm, IConfiguration cfg, IImportService importService, ExportacaoDadosService exportacaoDados)
        : base(db, tenant, user, dt, audit, perm, cfg, importService, exportacaoDados) { }

    protected override string EntidadeKey => "centros_custo";
    protected override string Titulo => "Centros de Custo";
    protected override string Rota => "/centros-custo";
    protected override string Singular => "Centro de Custo";
    protected override bool TemCodigo => true;
    protected override string[] ImportHeaders => new[] { "Nome", "Codigo" };
    protected override string[] ImportExemplo => new[] { "Produção", "CC-100" };

    protected override async Task<List<CatalogoItemVm>> ListarAsync(string? busca, CancellationToken ct)
    {
        var q = Db.CentrosCusto.Where(s => s.EmpresaId == EmpresaId);
        if (!string.IsNullOrWhiteSpace(busca)) q = q.Where(s => s.Nome.Contains(busca.Trim()) || (s.Codigo != null && s.Codigo.Contains(busca.Trim())));
        return await q.OrderBy(s => s.Nome).Select(s => new CatalogoItemVm { Id = s.Id, Nome = s.Nome, Codigo = s.Codigo }).ToListAsync(ct);
    }

    protected override async Task<(bool Ok, string? Erro)> SalvarAsync(Guid? id, string nome, string? codigo, CancellationToken ct)
    {
        nome = (nome ?? "").Trim();
        codigo = string.IsNullOrWhiteSpace(codigo) ? null : codigo.Trim();
        if (nome.Length == 0) return (false, "Informe o nome do centro de custo.");
        if (nome.Length > 100) return (false, "O nome deve ter no máximo 100 caracteres.");
        if (codigo != null && codigo.Length > 50) return (false, "O código deve ter no máximo 50 caracteres.");
        var existentesNome = await Db.CentrosCusto.Where(s => s.EmpresaId == EmpresaId && s.Nome.ToLower() == nome.ToLower()).ToListAsync(ct);
        if (existentesNome.Any(s => s.Id != id)) return (false, "Já existe um centro de custo com este nome.");
        if (codigo != null)
        {
            var existentesCod = await Db.CentrosCusto.Where(s => s.EmpresaId == EmpresaId && s.Codigo != null && s.Codigo.ToLower() == codigo.ToLower()).ToListAsync(ct);
            if (existentesCod.Any(s => s.Id != id)) return (false, "Já existe um centro de custo com este código.");
        }
        if (id.HasValue)
        {
            var c = existentesNome.FirstOrDefault(x => x.Id == id.Value) ?? await Db.CentrosCusto.FirstOrDefaultAsync(x => x.Id == id.Value && x.EmpresaId == EmpresaId, ct);
            if (c == null) return (false, "Centro de custo não encontrado.");
            c.Nome = nome; c.Codigo = codigo; c.AtualizadoEmUtc = Dt.UtcNow;
        }
        else Db.CentrosCusto.Add(new CentroCusto { EmpresaId = EmpresaId, Nome = nome, Codigo = codigo });
        await Db.SaveChangesAsync(ct);
        return (true, null);
    }

    protected override async Task<(bool Ok, string? Erro)> ExcluirAsync(Guid id, CancellationToken ct)
    {
        var c = await Db.CentrosCusto.FirstOrDefaultAsync(x => x.Id == id && x.EmpresaId == EmpresaId, ct);
        if (c == null) return (false, "Centro de custo não encontrado.");
        if (await Db.Funcionarios.AnyAsync(f => f.CentroCustoId == id || f.CentroCusto2Id == id, ct))
            return (false, "Não é possível excluir o centro de custo: existem funcionários vinculados. Altere os funcionários antes de excluir.");
        Db.CentrosCusto.Remove(c);
        await Db.SaveChangesAsync(ct);
        return (true, null);
    }

    protected override async Task<ImportLinhaResultado> ImportarLinhaAsync(Dictionary<string, string> linha, ModoImportacao modo, CancellationToken ct)
    {
        linha.TryGetValue("Nome", out var nomeBruto);
        linha.TryGetValue("Codigo", out var codBruto);
        var nome = (nomeBruto ?? "").Trim();
        var codigo = string.IsNullOrWhiteSpace(codBruto) ? null : codBruto.Trim();
        if (nome.Length == 0) return new(false, "Nome é obrigatório.");
        if (nome.Length > 100) return new(false, "Nome deve ter no máximo 100 caracteres.");
        if (codigo != null && codigo.Length > 50) return new(false, "Código deve ter no máximo 50 caracteres.");
        var existente = await Db.CentrosCusto.FirstOrDefaultAsync(s => s.EmpresaId == EmpresaId && s.Nome.ToLower() == nome.ToLower(), ct);
        if (codigo != null)
        {
            var dupCod = await Db.CentrosCusto.FirstOrDefaultAsync(s => s.EmpresaId == EmpresaId && s.Codigo != null && s.Codigo.ToLower() == codigo.ToLower(), ct);
            if (dupCod != null && dupCod.Id != existente?.Id) return new(false, "Código já utilizado por outro centro de custo.");
        }
        if (existente != null)
        {
            if (modo == ModoImportacao.Criar) return new(false, "Centro de custo já existe.");
            existente.Codigo = codigo; existente.AtualizadoEmUtc = Dt.UtcNow;
            await Db.SaveChangesAsync(ct);
            return new(true, null, Criado: false);
        }
        if (modo == ModoImportacao.Atualizar) return new(false, "Centro de custo não encontrado para atualizar.");
        Db.CentrosCusto.Add(new CentroCusto { EmpresaId = EmpresaId, Nome = nome, Codigo = codigo });
        await Db.SaveChangesAsync(ct);
        return new(true, null, Criado: true);
    }
}
