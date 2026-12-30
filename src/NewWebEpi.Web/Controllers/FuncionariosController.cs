using System.Globalization;
using System.Security.Cryptography;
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

public class FuncionariosController : BaseController
{
    private readonly IImportService _import;
    private readonly ExportacaoDadosService _exportDados;

    public FuncionariosController(AppDbContext db, ITenantContext tenant, ICurrentUser user, IDateTimeProvider dt, IAuditService audit,
        PermissionService perm, IConfiguration cfg, IImportService import, ExportacaoDadosService exportDados)
        : base(db, tenant, user, dt, audit, perm, cfg)
    { _import = import; _exportDados = exportDados; }

    private IQueryable<Funcionario> BaseQuery()
    {
        var q = Db.Funcionarios.Include(f => f.Setor).Include(f => f.Funcao).Include(f => f.CentroCusto).Include(f => f.Grupo)
            .Where(f => f.EmpresaId == EmpresaId);
        if (Tenant.SetoresPermitidos is not null)
        {
            var ids = Tenant.SetoresPermitidos.ToList();
            q = q.Where(f => f.SetorId != null && ids.Contains(f.SetorId.Value));
        }
        return q;
    }

    public async Task<IActionResult> Index(string? busca, SituacaoFuncionario? situacao, Guid? setorId, Guid? funcaoId, Guid? centroCustoId, Guid? grupoId, int pagina = 1, CancellationToken ct = default)
    {
        if (!await PodeVer("funcionarios")) return Negar();
        Pagina("Funcionários", "Cadastro, regras de EPI, tamanhos e acesso", "funcionarios");
        var q = BaseQuery();
        if (!string.IsNullOrWhiteSpace(busca))
        {
            var t = busca.Trim();
            q = q.Where(f => f.Nome.Contains(t) || f.Matricula.Contains(t) || (f.Email != null && f.Email.Contains(t)));
        }
        if (situacao.HasValue) q = q.Where(f => f.Situacao == situacao.Value);
        if (setorId.HasValue) q = q.Where(f => f.SetorId == setorId.Value);
        if (funcaoId.HasValue) q = q.Where(f => f.FuncaoId == funcaoId.Value);
        if (centroCustoId.HasValue) q = q.Where(f => f.CentroCustoId == centroCustoId.Value || f.CentroCusto2Id == centroCustoId.Value);
        if (grupoId.HasValue) q = q.Where(f => f.GrupoId == grupoId.Value);

        var total = await q.CountAsync(ct);
        var tp = Math.Max(1, (int)Math.Ceiling(total / 20.0));
        pagina = Math.Clamp(pagina, 1, tp);
        var itens = await q.OrderBy(f => f.Nome).Skip((pagina - 1) * 20).Take(20).ToListAsync(ct);

        var setores = Db.Setores.AsNoTracking().Where(s => s.EmpresaId == EmpresaId);
        if (Tenant.SetoresPermitidos is not null) { var ids = Tenant.SetoresPermitidos.ToList(); setores = setores.Where(s => ids.Contains(s.Id)); }
        var vm = new FuncionarioListaVm
        {
            Itens = itens, Pagina = pagina, TotalPaginas = tp, Total = total,
            Busca = busca, Situacao = situacao, SetorId = setorId, FuncaoId = funcaoId, CentroCustoId = centroCustoId, GrupoId = grupoId,
            Setores = await setores.OrderBy(s => s.Nome).ToListAsync(ct),
            Funcoes = await Db.Funcoes.AsNoTracking().Where(x => x.EmpresaId == EmpresaId).OrderBy(x => x.Nome).ToListAsync(ct),
            CentrosCusto = await Db.CentrosCusto.AsNoTracking().Where(x => x.EmpresaId == EmpresaId).OrderBy(x => x.Nome).ToListAsync(ct),
            Grupos = await Db.Grupos.AsNoTracking().Where(x => x.EmpresaId == EmpresaId).OrderBy(x => x.Nome).ToListAsync(ct),
            PodeEditar = await PodeEditar("funcionarios")
        };
        vm.FilterCount = new object?[] { busca, situacao, setorId, funcaoId, centroCustoId, grupoId }.Count(v => v != null && !(v is string s && string.IsNullOrWhiteSpace(s)));
        return View(vm);
    }

    // Datas de formulário: aceita ISO (yyyy-MM-dd) e pt-BR (dd/MM/yyyy). O binding
    // automático de DateOnly descarta pt-BR em silêncio — parse explícito com erro visível.
    private static bool TentarData(string? texto, out DateOnly? data)
    {
        data = null;
        if (string.IsNullOrWhiteSpace(texto)) return true;
        if (!DateOnly.TryParseExact(texto.Trim(), new[] { "yyyy-MM-dd", "dd/MM/yyyy", "dd/MM/yy" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) return false;
        data = d; return true;
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Criar(string nome, string matricula, string? email, string? dataAdmissao, Guid? setorId, Guid? funcaoId,
        Guid? centroCustoId, Guid? centroCusto2Id, Guid? grupoId, TipoAcessoFuncionario tipoAcesso = TipoAcessoFuncionario.Funcionario, CancellationToken ct = default)
    {
        if (!await PodeEditar("funcionarios")) return Negar();
        if (!TentarData(dataAdmissao, out var admissaoData)) { Erro("Data de admissão inválida. Use dd/MM/aaaa."); return Redirect("/funcionarios"); }
        var func = new Funcionario
        {
            EmpresaId = EmpresaId, Nome = (nome ?? "").Trim(), Matricula = (matricula ?? "").Trim(),
            Email = string.IsNullOrWhiteSpace(email) ? null : email.Trim(), DataAdmissao = admissaoData,
            SetorId = setorId, FuncaoId = funcaoId, CentroCustoId = centroCustoId, CentroCusto2Id = centroCusto2Id, GrupoId = grupoId,
            TipoAcesso = tipoAcesso, Situacao = SituacaoFuncionario.Ativo
        };
        var val = new FuncionarioValidator().Validate(func);
        if (!val.IsValid) { Erro(string.Join(" ", val.Errors.Select(e => e.ErrorMessage))); return Redirect("/funcionarios"); }
        if (await Db.Funcionarios.AnyAsync(f => f.EmpresaId == EmpresaId && f.Matricula.ToLower() == func.Matricula.ToLower(), ct))
        { Erro("Já existe um funcionário com esta matrícula."); return Redirect("/funcionarios"); }
        var erroRef = await ValidarReferenciasAsync(func, ct);
        if (erroRef != null) { Erro(erroRef); return Redirect("/funcionarios"); }
        if (!SetorPermitido(func.SetorId)) { Erro("Setor inválido para o seu nível de acesso."); return Redirect("/funcionarios"); }
        Db.Funcionarios.Add(func);
        await Db.SaveChangesAsync(ct);
        await Audit.RegistrarAsync("Criar", "Funcionario", func.Id.ToString(), $"Funcionário {func.Nome} ({func.Matricula}) criado.");
        Ok("Funcionário cadastrado. Complete as regras de EPI e tamanhos.");
        return Redirect($"/funcionarios/editar/{func.Id}");
    }

    private async Task<string?> ValidarReferenciasAsync(Funcionario f, CancellationToken ct)
    {
        if (f.SetorId.HasValue && !await Db.Setores.AnyAsync(s => s.Id == f.SetorId && s.EmpresaId == EmpresaId, ct)) return "Setor inválido.";
        if (f.FuncaoId.HasValue && !await Db.Funcoes.AnyAsync(s => s.Id == f.FuncaoId && s.EmpresaId == EmpresaId, ct)) return "Função inválida.";
        if (f.CentroCustoId.HasValue && !await Db.CentrosCusto.AnyAsync(s => s.Id == f.CentroCustoId && s.EmpresaId == EmpresaId, ct)) return "Centro de custo inválido.";
        if (f.CentroCusto2Id.HasValue && !await Db.CentrosCusto.AnyAsync(s => s.Id == f.CentroCusto2Id && s.EmpresaId == EmpresaId, ct)) return "Segundo centro de custo inválido.";
        if (f.GrupoId.HasValue && !await Db.Grupos.AnyAsync(s => s.Id == f.GrupoId && s.EmpresaId == EmpresaId, ct)) return "Grupo inválido.";
        return null;
    }

    [HttpGet]
    public async Task<IActionResult> Detalhes(Guid id, CancellationToken ct)
    {
        if (!await PodeVer("funcionarios")) return Forbid();
        var func = await Db.Funcionarios.Include(f => f.Setor).Include(f => f.Funcao).Include(f => f.CentroCusto).Include(f => f.CentroCusto2)
            .Include(f => f.Grupo).Include(f => f.TamanhosFixados).Include(f => f.ProdutosBloqueados)
            .FirstOrDefaultAsync(f => f.Id == id && f.EmpresaId == EmpresaId, ct);
        if (func == null) return NotFound();
        if (!SetorPermitido(func.SetorId)) return Negar();
        ViewBag.Retiradas = await Db.Retiradas.AsNoTracking().Include(r => r.Armazem).Include(r => r.Itens).ThenInclude(i => i.Produto)
            .Where(r => r.FuncionarioId == id).OrderByDescending(r => r.DataEntrega).Take(5).ToListAsync(ct);
        ViewBag.FichaEmitida = await Db.FichasEmitidas.AnyAsync(f => f.FuncionarioId == id, ct);
        ViewBag.PodeEditar = await PodeEditar("funcionarios");
        return PartialView("_Detalhes", func);
    }

    [HttpGet]
    public async Task<IActionResult> Editar(Guid id, string tab = "geral", CancellationToken ct = default)
    {
        if (!await PodeVer("funcionarios")) return Negar();
        var func = await Db.Funcionarios.Include(f => f.Setor).Include(f => f.Funcao).Include(f => f.CentroCusto).Include(f => f.CentroCusto2)
            .Include(f => f.Grupo).Include(f => f.TamanhosFixados).Include(f => f.ProdutosBloqueados)
            .FirstOrDefaultAsync(f => f.Id == id && f.EmpresaId == EmpresaId, ct);
        if (func == null) return NotFound();
        if (!SetorPermitido(func.SetorId)) return Negar();
        Pagina(func.Nome, $"Funcionário · matrícula {func.Matricula}", "funcionarios");
        var produtos = await Db.Produtos.Include(p => p.Tamanhos).Include(p => p.Certificados).Where(p => p.EmpresaId == EmpresaId).OrderBy(p => p.Nome).ToListAsync(ct);
        HashSet<Guid> produtosDoGrupo = new();
        if (func.GrupoId.HasValue)
            produtosDoGrupo = (await Db.GrupoProdutos.Where(g => g.GrupoId == func.GrupoId && g.EmpresaId == EmpresaId).Select(g => g.ProdutoId).ToListAsync(ct)).ToHashSet();
        var niveis = await Db.NiveisAcesso.Include(n => n.Permissoes).Where(n => n.EmpresaId == EmpresaId).ToListAsync(ct);
        var vm = new FuncionarioEditarVm
        {
            Funcionario = func,
            Setores = await Db.Setores.Where(s => s.EmpresaId == EmpresaId).OrderBy(s => s.Nome).ToListAsync(ct),
            Funcoes = await Db.Funcoes.Where(s => s.EmpresaId == EmpresaId).OrderBy(s => s.Nome).ToListAsync(ct),
            CentrosCusto = await Db.CentrosCusto.Where(s => s.EmpresaId == EmpresaId).OrderBy(s => s.Nome).ToListAsync(ct),
            Grupos = await Db.Grupos.Where(s => s.EmpresaId == EmpresaId).OrderBy(s => s.Nome).ToListAsync(ct),
            Niveis = niveis,
            Produtos = produtos,
            ProdutosDoGrupo = produtosDoGrupo,
            TodosTamanhos = produtos.SelectMany(p => p.Tamanhos).ToList(),
            Usuario = await Db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.EmpresaId == EmpresaId && u.FuncionarioId == id && u.TipoEscopo == TipoEscopoUsuario.Empresa, ct),
            NiveisNomes = niveis.ToDictionary(n => n.Id, n => n.Nome)
        };
        ViewBag.Tab = tab;
        ViewBag.PodeEditar = await PodeEditar("funcionarios");
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SalvarBasico(Guid id, string nome, string matricula, string? email, string? dataAdmissao,
        SituacaoFuncionario situacao, Guid? setorId, Guid? funcaoId, Guid? centroCustoId, Guid? centroCusto2Id, Guid? grupoId,
        TipoAcessoFuncionario tipoAcesso, CancellationToken ct)
    {
        if (!await PodeEditar("funcionarios")) return Negar();
        if (!TentarData(dataAdmissao, out var admissaoData)) { Erro("Data de admissão inválida. Use dd/MM/aaaa."); return Redirect($"/funcionarios/editar/{id}?tab=geral"); }
        var func = await Db.Funcionarios.FirstOrDefaultAsync(f => f.Id == id && f.EmpresaId == EmpresaId, ct);
        if (func == null) return NotFound();
        if (!SetorPermitido(func.SetorId) || !SetorPermitido(setorId))
        { Erro("Setor inválido para o seu nível de acesso."); return Redirect($"/funcionarios/editar/{id}?tab=geral"); }
        func.Nome = (nome ?? "").Trim(); func.Matricula = (matricula ?? "").Trim();
        func.Email = string.IsNullOrWhiteSpace(email) ? null : email.Trim(); func.DataAdmissao = admissaoData;
        func.Situacao = situacao; func.SetorId = setorId; func.FuncaoId = funcaoId; func.CentroCustoId = centroCustoId;
        func.CentroCusto2Id = centroCusto2Id; func.GrupoId = grupoId; func.TipoAcesso = tipoAcesso; func.AtualizadoEmUtc = Dt.UtcNow;
        var val = new FuncionarioValidator().Validate(func);
        if (!val.IsValid) { Erro(string.Join(" ", val.Errors.Select(e => e.ErrorMessage))); return Redirect($"/funcionarios/editar/{id}?tab=geral"); }
        if (await Db.Funcionarios.AnyAsync(f => f.EmpresaId == EmpresaId && f.Id != id && f.Matricula.ToLower() == func.Matricula.ToLower(), ct))
        { Erro("Já existe um funcionário com esta matrícula."); return Redirect($"/funcionarios/editar/{id}?tab=geral"); }
        var erroRef = await ValidarReferenciasAsync(func, ct);
        if (erroRef != null) { Erro(erroRef); return Redirect($"/funcionarios/editar/{id}?tab=geral"); }
        // BUG-122: desligar corta o acesso (usuário web inativo, biometria revogada, senha removida).
        var desligouAcesso = func.Situacao == SituacaoFuncionario.Desligado && await AplicarDesligamentoAsync(func, ct);
        await Db.SaveChangesAsync(ct);
        if (desligouAcesso)
            await Audit.RegistrarAsync("DesligarAcesso", "Funcionario", id.ToString(),
                "Funcionário desligado: acesso web desativado, biometria revogada e senha do dispositivo removida.");
        Ok("Dados do funcionário atualizados.");
        return Redirect($"/funcionarios/editar/{id}?tab=geral");
    }

    // BUG-122: ao marcar Desligado, desativa o usuário web vinculado (renovando o security stamp),
    // revoga a biometria ativa (apagando o template) e remove a senha do dispositivo.
    private async Task<bool> AplicarDesligamentoAsync(Funcionario func, CancellationToken ct)
    {
        var alterou = false;
        var usuario = await Db.Users.FirstOrDefaultAsync(u => u.EmpresaId == EmpresaId && u.FuncionarioId == func.Id, ct);
        if (usuario != null && usuario.Ativo)
        {
            usuario.Ativo = false;
            usuario.SecurityStamp = Guid.NewGuid().ToString();
            alterou = true;
        }
        var agora = Dt.UtcNow;
        var biometrias = await Db.FuncionarioBiometrias
            .Where(b => b.EmpresaId == EmpresaId && b.FuncionarioId == func.Id && b.Status == StatusBiometria.Ativa).ToListAsync(ct);
        foreach (var b in biometrias)
        {
            b.Status = StatusBiometria.Revogada;
            b.TemplateProtegido = "";
            b.RevogadoEmUtc = agora;
            b.RevogadoPorUsuarioId = UserAtual.Id;
            b.RevogadoMotivo = "Desligamento do funcionário";
            alterou = true;
        }
        if (func.SenhaDispositivoHash != null)
        {
            func.SenhaDispositivoHash = null;
            alterou = true;
        }
        // BUG-140: o indicador "Acesso web" do cadastro também reflete o desligamento.
        if (func.AcessoWeb)
        {
            func.AcessoWeb = false;
            alterou = true;
        }
        return alterou;
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SalvarDispositivo(Guid id, string? senhaDispositivo, CancellationToken ct)
    {
        if (!await PodeEditar("funcionarios")) return Negar();
        var func = await Db.Funcionarios.FirstOrDefaultAsync(f => f.Id == id && f.EmpresaId == EmpresaId, ct);
        if (func == null) return NotFound();
        if (!SetorPermitido(func.SetorId)) return Negar();
        var erro = Regras.ValidarSenhaDispositivo(senhaDispositivo);
        if (erro != null) { Erro(erro); return Redirect($"/funcionarios/editar/{id}?tab=acesso"); }
        func.SenhaDispositivoHash = HashSenhaDispositivo(senhaDispositivo!);
        func.AtualizadoEmUtc = Dt.UtcNow;
        await Db.SaveChangesAsync(ct);
        await Audit.RegistrarAsync("AlterarSenhaDispositivo", "Funcionario", id.ToString(), "Senha do dispositivo atualizada (R18).");
        Ok("Senha do dispositivo definida.");
        return Redirect($"/funcionarios/editar/{id}?tab=acesso");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RemoverSenhaDispositivo(Guid id, CancellationToken ct)
    {
        if (!await PodeEditar("funcionarios")) return Negar();
        var func = await Db.Funcionarios.FirstOrDefaultAsync(f => f.Id == id && f.EmpresaId == EmpresaId, ct);
        if (func == null) return NotFound();
        if (!SetorPermitido(func.SetorId)) return Negar();
        func.SenhaDispositivoHash = null; func.AtualizadoEmUtc = Dt.UtcNow;
        await Db.SaveChangesAsync(ct);
        Ok("Senha do dispositivo removida.");
        return Redirect($"/funcionarios/editar/{id}?tab=acesso");
    }

    private static string HashSenhaDispositivo(string senha)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(senha, salt, 100_000, HashAlgorithmName.SHA256, 32);
        return $"pbkdf2$100000${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SalvarTamanhos(Guid id, IFormCollection form, CancellationToken ct)
    {
        if (!await PodeEditar("funcionarios")) return Negar();
        var func = await Db.Funcionarios.Include(f => f.TamanhosFixados).FirstOrDefaultAsync(f => f.Id == id && f.EmpresaId == EmpresaId, ct);
        if (func == null) return NotFound();
        if (!SetorPermitido(func.SetorId)) return Negar();
        var produtos = await Db.Produtos.Include(p => p.Tamanhos).Where(p => p.EmpresaId == EmpresaId).ToListAsync(ct);
        foreach (var kv in form.Where(x => x.Key.StartsWith("tamanho_", StringComparison.Ordinal)))
        {
            if (!Guid.TryParse(kv.Key["tamanho_".Length..], out var produtoId)) continue;
            var produto = produtos.FirstOrDefault(p => p.Id == produtoId);
            if (produto == null) continue;
            Guid? tamanhoId = Guid.TryParse(kv.Value.ToString(), out var tid) && tid != Guid.Empty ? tid : null;
            int regra = 0;
            if (int.TryParse(form[$"regra_{produtoId}"], out var r) && r is 0 or 1 or 2) regra = r;
            if (tamanhoId.HasValue && produto.Tamanhos.All(t => t.Id != tamanhoId.Value)) { Erro($"Tamanho inválido para \"{produto.Nome}\"."); return Redirect($"/funcionarios/editar/{id}?tab=tamanhos"); }
            var fix = func.TamanhosFixados.FirstOrDefault(x => x.ProdutoId == produtoId);
            if (fix == null)
            {
                if (!tamanhoId.HasValue && regra == 0) continue;
                fix = new FuncionarioTamanhoFixado { EmpresaId = EmpresaId, FuncionarioId = id, ProdutoId = produtoId };
                Db.FuncionarioTamanhosFixados.Add(fix);
            }
            fix.TamanhoId = tamanhoId;
            fix.RegraBloqueio = regra;
            fix.TamanhoSugeridoId = fix.TamanhoSugeridoId ?? tamanhoId;
            fix.AtualizadoEmUtc = Dt.UtcNow;
        }
        await Db.SaveChangesAsync(ct);
        await Audit.RegistrarAsync("Atualizar", "FuncionarioTamanhos", id.ToString(), "Tamanhos e regras de bloqueio atualizados.");
        Ok("Tamanhos e regras de bloqueio atualizados.");
        return Redirect($"/funcionarios/editar/{id}?tab=tamanhos");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SalvarBloqueios(Guid id, Guid[]? bloqueados, CancellationToken ct)
    {
        if (!await PodeEditar("funcionarios")) return Negar();
        var func = await Db.Funcionarios.Include(f => f.ProdutosBloqueados).FirstOrDefaultAsync(f => f.Id == id && f.EmpresaId == EmpresaId, ct);
        if (func == null) return NotFound();
        if (!SetorPermitido(func.SetorId)) return Negar();
        var ids = (bloqueados ?? Array.Empty<Guid>()).ToHashSet();
        var validos = await Db.Produtos.Where(p => p.EmpresaId == EmpresaId && ids.Contains(p.Id)).Select(p => p.Id).ToListAsync(ct);
        if (validos.Count > 10) { Erro("Cada funcionário pode ter no máximo 10 produtos bloqueados (R05)."); return Redirect($"/funcionarios/editar/{id}?tab=bloqueios"); }
        foreach (var b in func.ProdutosBloqueados) b.Bloqueado = validos.Contains(b.ProdutoId);
        foreach (var pid in validos)
            if (func.ProdutosBloqueados.All(b => b.ProdutoId != pid))
                Db.FuncionarioProdutosBloqueados.Add(new FuncionarioProdutoBloqueado { EmpresaId = EmpresaId, FuncionarioId = id, ProdutoId = pid, Bloqueado = true });
        await Db.SaveChangesAsync(ct);
        await Audit.RegistrarAsync("Atualizar", "FuncionarioBloqueios", id.ToString(), "Produtos bloqueados atualizados (R05).");
        Ok("Bloqueios de produtos atualizados.");
        return Redirect($"/funcionarios/editar/{id}?tab=bloqueios");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Excluir(Guid id, CancellationToken ct)
    {
        if (!await PodeEditar("funcionarios")) return Negar();
        var func = await Db.Funcionarios.FirstOrDefaultAsync(f => f.Id == id && f.EmpresaId == EmpresaId, ct);
        if (func == null) return NotFound();
        if (!SetorPermitido(func.SetorId)) return Negar();
        var temHistorico = await Db.Retiradas.AnyAsync(r => r.FuncionarioId == id, ct) || await Db.Devolucoes.AnyAsync(r => r.FuncionarioId == id, ct)
            || await Db.Trocas.AnyAsync(r => r.FuncionarioId == id, ct) || await Db.TreinamentoRegistros.AnyAsync(r => r.FuncionarioId == id, ct)
            || await Db.FichasEmitidas.AnyAsync(f => f.FuncionarioId == id, ct) || await Db.TempoUsoEpiSnapshots.AnyAsync(s => s.FuncionarioId == id, ct);
        if (temHistorico) { Erro("Funcionário com histórico de transações, treinamentos ou fichas emitidas não pode ser excluído. Altere a situação para Inativo ou Desligado."); return Redirect($"/funcionarios/editar/{id}"); }
        var usuario = await Db.Users.FirstOrDefaultAsync(u => u.EmpresaId == EmpresaId && u.FuncionarioId == id, ct);
        if (usuario != null) { usuario.Ativo = false; usuario.FuncionarioId = null; }
        func.AcessoWeb = false;
        Db.Funcionarios.Remove(func);
        await Db.SaveChangesAsync(ct);
        Ok("Funcionário excluído.");
        return Redirect("/funcionarios");
    }

    [HttpGet]
    public async Task<IActionResult> Exportar(int formato = 1, string? busca = null, SituacaoFuncionario? situacao = null, Guid? setorId = null, Guid? funcaoId = null, Guid? centroCustoId = null, Guid? grupoId = null, CancellationToken ct = default)
    {
        if (!await PodeVer("funcionarios")) return Negar();
        var filtro = new RelatorioFiltro
        {
            Texto = busca, Status = (int?)situacao, SetorId = setorId, FuncaoId = funcaoId, GrupoId = grupoId, CentroCustoId = centroCustoId, Formato = formato,
            SetoresPermitidos = Tenant.SetoresPermitidos?.ToList()
        };
        var arquivo = await _exportDados.ExportarAsync(EmpresaId, "funcionarios", filtro, ct);
        await Audit.RegistrarAsync("Exportar", "Funcionarios", null, $"Exportação de funcionários ({arquivo.NomeArquivo}).");
        return File(arquivo.Bytes, arquivo.ContentType, arquivo.NomeArquivo);
    }

    private static ImportarVm NovoVm() => new() { Titulo = "Importar Funcionários", VoltarUrl = "/funcionarios", AcaoUrl = "/funcionarios/Importar", ModeloUrl = "/funcionarios/Modelo" };

    [HttpGet]
    public async Task<IActionResult> Importar()
    {
        if (!await PodeEditar("funcionarios")) return Negar();
        Pagina("Importar Funcionários", "Importe funcionários via CSV ou XLSX", "funcionarios");
        return View("~/Views/Shared/Importar.cshtml", NovoVm());
    }

    [HttpGet]
    public IActionResult Modelo()
    {
        var headers = new[] { "Nome", "Matricula", "Email", "DataAdmissao", "Situacao", "Setor", "Funcao", "CentroCusto", "CentroCusto2", "Grupo" };
        var exemplo = new[] { "Maria da Silva", "MAT-0001", "maria@empresa.com.br", "01/02/2024", "Ativo", "Produção", "Operador de Máquina", "Produção", "", "Operacional" };
        return File(_import.GerarModelo(headers, exemplo), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "modelo-funcionarios.xlsx");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(12 * 1024 * 1024)]
    public async Task<IActionResult> Importar(IFormFile? arquivo, string modo = "criar", bool simular = false, CancellationToken ct = default)
    {
        if (!await PodeEditar("funcionarios")) return Negar();
        Pagina("Importar Funcionários", "Importe funcionários via CSV ou XLSX", "funcionarios");
        var vm = NovoVm(); vm.Modo = modo; vm.NomeArquivo = arquivo?.FileName;
        if (arquivo == null || arquivo.Length == 0) { vm.Erro = "Selecione um arquivo CSV ou XLSX."; return View("~/Views/Shared/Importar.cshtml", vm); }
        if (arquivo.Length > 10 * 1024 * 1024) { vm.Erro = "O arquivo excede o limite de 10 MB."; return View("~/Views/Shared/Importar.cshtml", vm); }
        var ext = Path.GetExtension(arquivo.FileName).ToLowerInvariant();
        if (ext is not (".csv" or ".xlsx")) { vm.Erro = "Extensão não permitida. Envie um arquivo .csv ou .xlsx."; return View("~/Views/Shared/Importar.cshtml", vm); }
        List<Dictionary<string, string>> linhas;
        try { await using var s = arquivo.OpenReadStream(); linhas = await _import.LerAsync(s, arquivo.FileName, ct); }
        catch (Exception ex) { vm.Erro = $"Não foi possível ler o arquivo: {ex.Message}"; return View("~/Views/Shared/Importar.cshtml", vm); }

        var setores = await Db.Setores.Where(x => x.EmpresaId == EmpresaId).ToListAsync(ct);
        var funcoes = await Db.Funcoes.Where(x => x.EmpresaId == EmpresaId).ToListAsync(ct);
        var centros = await Db.CentrosCusto.Where(x => x.EmpresaId == EmpresaId).ToListAsync(ct);
        var grupos = await Db.Grupos.Where(x => x.EmpresaId == EmpresaId).ToListAsync(ct);
        var resultado = new ImportResultado { Simulado = simular };
        await using var tx = await Db.Database.BeginTransactionAsync(ct);
        var num = 1;
        foreach (var linha in linhas)
        {
            num++; resultado.TotalLinhas++;
            // Aceita os cabeçalhos do modelo (sem acento) e os da exportação CSV
            // (com acento/espaço), para um CSV exportado ser reimportável sem atrito.
            string Val(params string[] chaves)
            {
                foreach (var k in chaves) if (linha.TryGetValue(k, out var v)) return (v ?? "").Trim();
                return "";
            }
            // BUG-121: no modo atualizar, só altera os campos cujas colunas existem no arquivo.
            bool TemColuna(params string[] chaves)
            {
                foreach (var k in chaves) if (linha.ContainsKey(k)) return true;
                return false;
            }
            var nome = Val("Nome"); var matricula = Val("Matricula", "Matrícula");
            if (nome.Length == 0 || matricula.Length == 0) { resultado.Erros.Add(new ImportErro(num, "Nome e Matrícula são obrigatórios.")); continue; }
            var email = Val("Email", "E-mail"); if (email.Length > 0 && !email.Contains('@')) { resultado.Erros.Add(new ImportErro(num, "E-mail inválido.")); continue; }
            DateOnly? admissao = null;
            var dataTxt = Val("DataAdmissao", "Admissão");
            if (dataTxt.Length > 0)
            {
                if (!DateOnly.TryParseExact(dataTxt, new[] { "dd/MM/yyyy", "yyyy-MM-dd", "dd/MM/yy" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                { resultado.Erros.Add(new ImportErro(num, "DataAdmissao inválida (use dd/MM/yyyy).")); continue; }
                admissao = d;
            }
            // BUG-121: situação vazia/ausente mantém a atual no modo atualizar (não reativa desligados);
            // na criação o padrão continua Ativo.
            var sitTexto = Val("Situacao", "Situação").ToLowerInvariant();
            SituacaoFuncionario? sit = sitTexto switch { "ativo" or "1" => SituacaoFuncionario.Ativo, "inativo" or "2" => SituacaoFuncionario.Inativo, "desligado" or "3" => SituacaoFuncionario.Desligado, _ => null };
            if (sitTexto.Length > 0 && sit == null) { resultado.Erros.Add(new ImportErro(num, "Situacao inválida (Ativo, Inativo ou Desligado).")); continue; }
            var existente = await Db.Funcionarios.FirstOrDefaultAsync(f => f.EmpresaId == EmpresaId && f.Matricula.ToLower() == matricula.ToLower(), ct);
            Setor? setor = null; var setorNome = Val("Setor");
            if (setorNome.Length > 0) { setor = setores.FirstOrDefault(x => x.Nome.Equals(setorNome, StringComparison.OrdinalIgnoreCase)); if (setor == null) { resultado.Erros.Add(new ImportErro(num, $"Setor \"{setorNome}\" não encontrado.")); continue; } }
            // BUG-121: sem a coluna Setor num update, o setor atual é preservado (validado no bloco do existente).
            if (RestricaoSetoresAtiva && (existente == null || TemColuna("Setor")) && (setor == null || !SetorPermitido(setor.Id))) { resultado.Erros.Add(new ImportErro(num, "Setor não permitido para o seu nível de acesso.")); continue; }
            Funcao? funcao = null; var funcaoNome = Val("Funcao", "Função");
            if (funcaoNome.Length > 0) { funcao = funcoes.FirstOrDefault(x => x.Nome.Equals(funcaoNome, StringComparison.OrdinalIgnoreCase)); if (funcao == null) { resultado.Erros.Add(new ImportErro(num, $"Função \"{funcaoNome}\" não encontrada.")); continue; } }
            CentroCusto? cc = null; var ccNome = Val("CentroCusto");
            if (ccNome.Length > 0) { cc = centros.FirstOrDefault(x => x.Nome.Equals(ccNome, StringComparison.OrdinalIgnoreCase) || (x.Codigo != null && x.Codigo.Equals(ccNome, StringComparison.OrdinalIgnoreCase))); if (cc == null) { resultado.Erros.Add(new ImportErro(num, $"Centro de custo \"{ccNome}\" não encontrado.")); continue; } }
            CentroCusto? cc2 = null; var cc2Nome = Val("CentroCusto2");
            if (cc2Nome.Length > 0) { cc2 = centros.FirstOrDefault(x => x.Nome.Equals(cc2Nome, StringComparison.OrdinalIgnoreCase) || (x.Codigo != null && x.Codigo.Equals(cc2Nome, StringComparison.OrdinalIgnoreCase))); if (cc2 == null) { resultado.Erros.Add(new ImportErro(num, $"Centro de custo 2 \"{cc2Nome}\" não encontrado.")); continue; } }
            Grupo? grupo = null; var grupoNome = Val("Grupo");
            if (grupoNome.Length > 0) { grupo = grupos.FirstOrDefault(x => x.Nome.Equals(grupoNome, StringComparison.OrdinalIgnoreCase)); if (grupo == null) { resultado.Erros.Add(new ImportErro(num, $"Grupo \"{grupoNome}\" não encontrado.")); continue; } }

            if (existente != null)
            {
                if (!SetorPermitido(existente.SetorId)) { resultado.Erros.Add(new ImportErro(num, "Funcionário fora dos setores permitidos para o seu nível de acesso.")); continue; }
                if (modo == "criar") { resultado.Erros.Add(new ImportErro(num, "Já existe funcionário com esta matrícula.")); continue; }
                // BUG-121: altera somente os campos cujas colunas existem no arquivo.
                existente.Nome = nome;
                if (TemColuna("Email", "E-mail")) existente.Email = email.Length == 0 ? null : email;
                if (TemColuna("DataAdmissao", "Admissão")) existente.DataAdmissao = admissao;
                if (sit.HasValue) existente.Situacao = sit.Value;
                if (TemColuna("Setor")) existente.SetorId = setor?.Id;
                if (TemColuna("Funcao", "Função")) existente.FuncaoId = funcao?.Id;
                if (TemColuna("CentroCusto")) existente.CentroCustoId = cc?.Id;
                if (TemColuna("CentroCusto2")) existente.CentroCusto2Id = cc2?.Id;
                if (TemColuna("Grupo")) existente.GrupoId = grupo?.Id;
                existente.AtualizadoEmUtc = Dt.UtcNow;
                // BUG-122: desligado perde acesso web, biometria e senha do dispositivo.
                if (existente.Situacao == SituacaoFuncionario.Desligado) await AplicarDesligamentoAsync(existente, ct);
                resultado.Atualizados++;
            }
            else
            {
                if (modo == "atualizar") { resultado.Erros.Add(new ImportErro(num, "Funcionário não encontrado para atualizar.")); continue; }
                Db.Funcionarios.Add(new Funcionario
                {
                    EmpresaId = EmpresaId, Nome = nome, Matricula = matricula, Email = email.Length == 0 ? null : email, DataAdmissao = admissao,
                    Situacao = sit ?? SituacaoFuncionario.Ativo, SetorId = setor?.Id, FuncaoId = funcao?.Id, CentroCustoId = cc?.Id, CentroCusto2Id = cc2?.Id, GrupoId = grupo?.Id
                });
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
        await Audit.RegistrarAsync("Importar", "Funcionarios", null, $"Importação: {resultado.Criados} criado(s), {resultado.Atualizados} atualizado(s).");
        Ok($"Importação concluída: {resultado.Criados} criado(s), {resultado.Atualizados} atualizado(s).");
        return Redirect("/funcionarios");
    }
}
