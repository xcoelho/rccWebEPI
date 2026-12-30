using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NewWebEpi.Application;
using NewWebEpi.Domain;
using NewWebEpi.Infrastructure.Identity;
using NewWebEpi.Infrastructure.Persistence;
using NewWebEpi.Infrastructure.Services;
using NewWebEpi.Web.Models;
using NewWebEpi.Web.Services;

namespace NewWebEpi.Web.Controllers;

public class EmpresaController : BaseController
{
    private readonly IFileStorageService _storage;
    public EmpresaController(AppDbContext db, ITenantContext tenant, ICurrentUser user, IDateTimeProvider dt, IAuditService audit,
        PermissionService perm, IConfiguration cfg, IFileStorageService storage) : base(db, tenant, user, dt, audit, perm, cfg)
    { _storage = storage; }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        if (!await PodeVer("empresa")) return Negar();
        Pagina("Configuração da Empresa", "Dados cadastrais, endereço e logotipo", "empresa");
        var empresa = await Db.Empresas.FirstOrDefaultAsync(e => e.Id == EmpresaId, ct);
        if (empresa == null) return NotFound();
        ViewBag.PodeEditar = await PodeEditar("empresa");
        return View(empresa);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(6 * 1024 * 1024)]
    public async Task<IActionResult> Salvar(string nomeFantasia, string razaoSocial, string cnpj, string? cep, string? logradouro, string? numero,
        string? complemento, string? bairro, string? cidade, string? estado, IFormFile? logo, CancellationToken ct)
    {
        if (!await PodeEditar("empresa")) return Negar();
        var empresa = await Db.Empresas.FirstOrDefaultAsync(e => e.Id == EmpresaId, ct);
        if (empresa == null) return NotFound();
        var cnpjDigitos = Regras.SomenteAlfanumerico(cnpj);
        var cepDigitos = string.IsNullOrWhiteSpace(cep) ? null : Regras.SomenteDigitos(cep);
        var uf = string.IsNullOrWhiteSpace(estado) ? null : estado.Trim().ToUpperInvariant();
        var teste = new Empresa
        {
            Slug = empresa.Slug, NomeFantasia = (nomeFantasia ?? "").Trim(), RazaoSocial = (razaoSocial ?? "").Trim(), Cnpj = cnpjDigitos,
            Cep = cepDigitos, Estado = uf
        };
        var val = new EmpresaValidator().Validate(teste);
        if (!val.IsValid) { Erro(string.Join(" ", val.Errors.Select(e => e.ErrorMessage))); return Redirect("/empresa"); }
        if (await Db.Empresas.AnyAsync(e => e.Id != EmpresaId && e.Cnpj == cnpjDigitos, ct)) { Erro("Já existe outra empresa com este CNPJ."); return Redirect("/empresa"); }
        empresa.NomeFantasia = teste.NomeFantasia; empresa.RazaoSocial = teste.RazaoSocial; empresa.Cnpj = cnpjDigitos;
        empresa.Cep = cepDigitos; empresa.Logradouro = Limpar(logradouro); empresa.Numero = Limpar(numero); empresa.Complemento = Limpar(complemento);
        empresa.Bairro = Limpar(bairro); empresa.Cidade = Limpar(cidade); empresa.Estado = uf;
        empresa.AtualizadoEmUtc = Dt.UtcNow;
        if (logo != null && logo.Length > 0)
        {
            var erroImg = ArquivoValidacao.ValidarImagem(logo);
            if (erroImg != null) { Erro(erroImg); return Redirect("/empresa"); }
            await using var ms = new MemoryStream();
            await logo.CopyToAsync(ms, ct);
            ms.Position = 0;
            var ext = Path.GetExtension(logo.FileName).ToLowerInvariant() == ".png" ? ".png" : ".jpg";
            var key = await _storage.SalvarAsync(EmpresaId, "empresa", ms, ext, ct);
            if (!string.IsNullOrWhiteSpace(empresa.LogoStorageKey)) { try { await _storage.ExcluirAsync(empresa.LogoStorageKey, ct); } catch { } }
            empresa.LogoStorageKey = key;
        }
        await Db.SaveChangesAsync(ct);
        await Audit.RegistrarAsync("Atualizar", "Empresa", EmpresaId.ToString(), "Configurações da empresa atualizadas.");
        Ok("Configurações da empresa salvas.");
        return Redirect("/empresa");
    }

    private static string? Limpar(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RemoverLogo(CancellationToken ct)
    {
        if (!await PodeEditar("empresa")) return Negar();
        var empresa = await Db.Empresas.FirstOrDefaultAsync(e => e.Id == EmpresaId, ct);
        if (empresa == null) return NotFound();
        if (!string.IsNullOrWhiteSpace(empresa.LogoStorageKey)) { try { await _storage.ExcluirAsync(empresa.LogoStorageKey, ct); } catch { } }
        empresa.LogoStorageKey = null; empresa.AtualizadoEmUtc = Dt.UtcNow;
        await Db.SaveChangesAsync(ct);
        Ok("Logotipo removido.");
        return Redirect("/empresa");
    }
}

public class NiveisAcessoController : BaseController
{
    public NiveisAcessoController(AppDbContext db, ITenantContext tenant, ICurrentUser user, IDateTimeProvider dt, IAuditService audit,
        PermissionService perm, IConfiguration cfg) : base(db, tenant, user, dt, audit, perm, cfg) { }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        if (!await PodeVer("niveis_acesso")) return Negar();
        Pagina("Níveis de Acesso Web", "Perfis de permissão por entidade e restrição de setores", "niveis");
        var niveis = await Db.NiveisAcesso.Include(n => n.Setores).Include(n => n.Permissoes).Where(n => n.EmpresaId == EmpresaId).OrderBy(n => n.Nome).ToListAsync(ct);
        var membros = await Db.Users.Where(u => u.EmpresaId == EmpresaId && u.NivelAcessoId != null)
            .GroupBy(u => u.NivelAcessoId!.Value).Select(g => new { g.Key, Total = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Total, ct);
        var json = niveis.Select(n => new
        {
            id = n.Id.ToString(), nome = n.Nome, descricao = n.Descricao ?? "", todosSetores = n.TodosSetores,
            setores = n.Setores.Select(s => s.SetorId.ToString()).ToArray(),
            permissoes = n.Permissoes.ToDictionary(p => p.Entidade, p => new { ver = p.Visualizar, editar = p.Editar })
        });
        var vm = new NiveisVm
        {
            Niveis = niveis, Membros = membros, NiveisJson = JsonSerializer.Serialize(json),
            Setores = await Db.Setores.Where(s => s.EmpresaId == EmpresaId).OrderBy(s => s.Nome).ToListAsync(ct),
            PodeEditar = await PodeEditar("niveis_acesso")
        };
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Salvar(Guid? id, string nome, string? descricao, bool todosSetores, string? setoresJson, string? permissoesJson, CancellationToken ct)
    {
        if (!await PodeEditar("niveis_acesso")) return Negar();
        nome = (nome ?? "").Trim(); descricao = string.IsNullOrWhiteSpace(descricao) ? null : descricao.Trim();
        if (nome.Length == 0 || nome.Length > 100) { Erro("Informe um nome de 1 a 100 caracteres."); return Redirect("/niveis-acesso"); }
        if (descricao != null && descricao.Length > 300) { Erro("A descrição deve ter no máximo 300 caracteres."); return Redirect("/niveis-acesso"); }
        if (await Db.NiveisAcesso.AnyAsync(n => n.EmpresaId == EmpresaId && n.Id != id && n.Nome.ToLower() == nome.ToLower(), ct)) { Erro("Já existe um nível de acesso com este nome."); return Redirect("/niveis-acesso"); }

        var setoresIds = new HashSet<Guid>();
        if (!todosSetores && !string.IsNullOrWhiteSpace(setoresJson))
        {
            try
            {
                using var doc = JsonDocument.Parse(setoresJson);
                if (doc.RootElement.ValueKind == JsonValueKind.Array)
                    foreach (var el in doc.RootElement.EnumerateArray())
                        if (Guid.TryParse(el.GetString(), out var g)) setoresIds.Add(g);
            }
            catch (JsonException) { Erro("Lista de setores inválida."); return Redirect("/niveis-acesso"); }
        }
        var setoresValidos = await Db.Setores.Where(s => s.EmpresaId == EmpresaId && setoresIds.Contains(s.Id)).Select(s => s.Id).ToListAsync(ct);
        if (!todosSetores && setoresValidos.Count == 0) { Erro("Selecione ao menos um setor quando o acesso não for para todos os setores."); return Redirect("/niveis-acesso"); }

        var perms = new Dictionary<string, (bool Ver, bool Editar)>();
        if (!string.IsNullOrWhiteSpace(permissoesJson))
        {
            try
            {
                using var doc = JsonDocument.Parse(permissoesJson);
                if (doc.RootElement.ValueKind == JsonValueKind.Object)
                {
                    foreach (var prop in doc.RootElement.EnumerateObject())
                    {
                        if (!Permissoes.Existe(prop.Name) || prop.Value.ValueKind != JsonValueKind.Object) continue;
                        var ver = prop.Value.TryGetProperty("ver", out var v) && v.ValueKind == JsonValueKind.True;
                        var editar = prop.Value.TryGetProperty("editar", out var e) && e.ValueKind == JsonValueKind.True;
                        if (ver || editar) perms[prop.Name] = (ver, editar);
                    }
                }
                else if (doc.RootElement.ValueKind == JsonValueKind.Array)
                {
                    foreach (var el in doc.RootElement.EnumerateArray())
                    {
                        var ent = el.TryGetProperty("entidade", out var en) ? en.GetString() : null;
                        if (ent == null || !Permissoes.Existe(ent)) continue;
                        var ver = el.TryGetProperty("visualizar", out var v) && v.ValueKind == JsonValueKind.True;
                        var editar = el.TryGetProperty("editar", out var e) && e.ValueKind == JsonValueKind.True;
                        if (ver || editar) perms[ent] = (ver, editar);
                    }
                }
            }
            catch (JsonException) { Erro("Permissões inválidas."); return Redirect("/niveis-acesso"); }
        }

        await using var tx = await Db.Database.BeginTransactionAsync(ct);
        NivelAcesso nivel;
        if (id.HasValue)
        {
            var existente = await Db.NiveisAcesso.Include(n => n.Setores).Include(n => n.Permissoes).FirstOrDefaultAsync(n => n.Id == id.Value && n.EmpresaId == EmpresaId, ct);
            if (existente == null) return NotFound();
            nivel = existente;
            if (nivel.Setores.Count > 0) { Db.NiveisAcessoSetores.RemoveRange(nivel.Setores); }
            if (nivel.Permissoes.Count > 0) { Db.NiveisAcessoPermissoes.RemoveRange(nivel.Permissoes); }
            await Db.SaveChangesAsync(ct);
            nivel.Nome = nome; nivel.Descricao = descricao; nivel.TodosSetores = todosSetores; nivel.AtualizadoEmUtc = Dt.UtcNow;
        }
        else
        {
            nivel = new NivelAcesso { EmpresaId = EmpresaId, Nome = nome, Descricao = descricao, TodosSetores = todosSetores };
            Db.NiveisAcesso.Add(nivel);
        }
        if (!todosSetores)
            foreach (var sid in setoresValidos)
                Db.NiveisAcessoSetores.Add(new NivelAcessoSetor { EmpresaId = EmpresaId, NivelAcessoId = nivel.Id, SetorId = sid });
        foreach (var kv in perms)
            Db.NiveisAcessoPermissoes.Add(new NivelAcessoPermissao { EmpresaId = EmpresaId, NivelAcessoId = nivel.Id, Entidade = kv.Key, Visualizar = kv.Value.Ver, Editar = kv.Value.Editar });
        await Db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        await Audit.RegistrarAsync(id.HasValue ? "Atualizar" : "Criar", "NivelAcesso", nivel.Id.ToString(), $"Nível de acesso {nome} salvo ({perms.Count} permissões).");
        Ok("Nível de acesso salvo com sucesso.");
        return Redirect("/niveis-acesso");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Excluir(Guid id, CancellationToken ct)
    {
        if (!await PodeEditar("niveis_acesso")) return Negar();
        var nivel = await Db.NiveisAcesso.Include(n => n.Setores).Include(n => n.Permissoes).FirstOrDefaultAsync(n => n.Id == id && n.EmpresaId == EmpresaId, ct);
        if (nivel == null) return NotFound();
        if (await Db.Users.AnyAsync(u => u.EmpresaId == EmpresaId && u.NivelAcessoId == id, ct)) { Erro("Não é possível excluir o nível: existem usuários vinculados a ele."); return Redirect("/niveis-acesso"); }
        if (await Db.NiveisAcesso.CountAsync(n => n.EmpresaId == EmpresaId, ct) <= 1) { Erro("Não é possível excluir o único nível de acesso da empresa."); return Redirect("/niveis-acesso"); }
        if (nivel.Setores.Count > 0) Db.NiveisAcessoSetores.RemoveRange(nivel.Setores);
        if (nivel.Permissoes.Count > 0) Db.NiveisAcessoPermissoes.RemoveRange(nivel.Permissoes);
        await Db.SaveChangesAsync(ct);
        Db.NiveisAcesso.Remove(nivel);
        await Db.SaveChangesAsync(ct);
        await Audit.RegistrarAsync("Excluir", "NivelAcesso", id.ToString(), $"Nível de acesso {nivel.Nome} excluído.");
        Ok("Nível de acesso excluído.");
        return Redirect("/niveis-acesso");
    }
}

public class UsuariosController : BaseController
{
    private readonly UserManager<ApplicationUser> _users;
    private readonly SignInManager<ApplicationUser> _signIn;
    private readonly TokenService _tokens;
    private readonly IEmailSenderService _email;
    private readonly ILogger<UsuariosController> _log;
    public UsuariosController(AppDbContext db, ITenantContext tenant, ICurrentUser user, IDateTimeProvider dt, IAuditService audit,
        PermissionService perm, IConfiguration cfg, UserManager<ApplicationUser> users, SignInManager<ApplicationUser> signIn, TokenService tokens, IEmailSenderService email, ILogger<UsuariosController> log)
        : base(db, tenant, user, dt, audit, perm, cfg)
    { _users = users; _signIn = signIn; _tokens = tokens; _email = email; _log = log; }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        if (!await PodeVer("usuarios")) return Negar();
        Pagina("Usuários Web", "Contas de acesso ao sistema, convites e níveis de permissão", "usuarios");
        var usuarios = await Db.Users.AsNoTracking().Where(u => u.EmpresaId == EmpresaId && u.TipoEscopo == TipoEscopoUsuario.Empresa)
            .OrderBy(u => u.NomeExibicao).ToListAsync(ct);
        var niveis = await Db.NiveisAcesso.Where(n => n.EmpresaId == EmpresaId).OrderBy(n => n.Nome).ToListAsync(ct);
        var vm = new UsuariosVm
        {
            Usuarios = usuarios, NiveisLista = niveis, Niveis = niveis.ToDictionary(n => n.Id, n => n.Nome),
            Funcionarios = await Db.Funcionarios.AsNoTracking().Where(f => f.EmpresaId == EmpresaId).OrderBy(f => f.Nome).ToListAsync(ct),
            PodeEditar = await PodeEditar("usuarios"),
            LinkDev = TempData["LinkDev"] as string
        };
        return View(vm);
    }

    private static string? ValidarLogin(string? login)
    {
        login = (login ?? "").Trim();
        if (login.Length < 3 || login.Length > 30) return "O login deve ter de 3 a 30 caracteres.";
        if (!login.All(c => char.IsLetterOrDigit(c) || c is '.' or '_' or '-')) return "O login deve conter apenas letras, números, ponto, hífen ou sublinhado.";
        return null;
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Criar(string nome, string email, string login, Guid nivelId, Guid? funcionarioId, bool requer2fa = false, bool enviarConvite = false, CancellationToken ct = default)
    {
        if (!await PodeEditar("usuarios")) return Negar();
        nome = (nome ?? "").Trim(); email = (email ?? "").Trim(); login = (login ?? "").Trim().ToLowerInvariant();
        if (nome.Length == 0 || nome.Length > 150) { Erro("Informe o nome do usuário."); return Redirect("/usuarios"); }
        if (email.Length == 0 || !email.Contains('@') || email.Length > 150) { Erro("Informe um e-mail válido."); return Redirect("/usuarios"); }
        var erroLogin = ValidarLogin(login);
        if (erroLogin != null) { Erro(erroLogin); return Redirect("/usuarios"); }
        if (!await Db.NiveisAcesso.AnyAsync(n => n.Id == nivelId && n.EmpresaId == EmpresaId, ct)) { Erro("Nível de acesso inválido."); return Redirect("/usuarios"); }
        Funcionario? func = null;
        if (funcionarioId.HasValue)
        {
            func = await Db.Funcionarios.FirstOrDefaultAsync(f => f.Id == funcionarioId && f.EmpresaId == EmpresaId, ct);
            if (func == null) { Erro("Funcionário inválido."); return Redirect("/usuarios"); }
        }
        var emailUpper = email.ToUpperInvariant();
        var userName = $"{EmpresaId:N}:{login}";
        var userNameUpper = userName.ToUpperInvariant();
        if (await Db.Users.AnyAsync(u => u.EmpresaId == EmpresaId && (u.NormalizedEmail == emailUpper || u.NormalizedUserName == userNameUpper), ct))
        { Erro("Já existe um usuário com este e-mail ou login nesta empresa."); return Redirect("/usuarios"); }

        var user = new ApplicationUser
        {
            Id = Guid.CreateVersion7(), EmpresaId = EmpresaId, UserName = userName, Email = email, EmailConfirmed = true,
            NomeExibicao = nome, TipoEscopo = TipoEscopoUsuario.Empresa, NivelAcessoId = nivelId, FuncionarioId = funcionarioId,
            Requer2FA = requer2fa, Ativo = true, DeveTrocarSenha = true, CriadoEmUtc = Dt.UtcNow
        };
        var res = await _users.CreateAsync(user);
        if (!res.Succeeded) { Erro(string.Join(" ", res.Errors.Select(e => e.Description))); return Redirect("/usuarios"); }
        if (func != null) { func.AcessoWeb = true; await Db.SaveChangesAsync(ct); }
        await Audit.RegistrarAsync("Criar", "UsuarioWeb", user.Id.ToString(), $"Usuário web {nome} ({email}) criado.");
        if (enviarConvite)
        {
            var link = await GerarLinkAsync(user, TipoTokenUsuario.Convite, TimeSpan.FromHours(48), ct);
            var enviado = await EnviarEmailAsync(user, "Convite de acesso — Gestão de EPI",
                $"<p>Olá, {WebUtility.HtmlEncode(user.NomeExibicao)}.</p><p>Você foi convidado para acessar o sistema de Gestão de EPI. Defina sua senha pelo link abaixo (válido por 48 horas):</p><p><a href=\"{link}\">{link}</a></p>", ct);
            await Audit.RegistrarAsync("Convidar", "UsuarioWeb", user.Id.ToString(), enviado ? "Convite de acesso gerado e enviado." : "Convite gerado; envio de e-mail falhou (link válido).");
            if (ExporLinksDev) TempData["LinkDev"] = link;
            if (enviado) Ok("Usuário criado e convite enviado por e-mail.");
            else Erro("Usuário criado e convite gerado, mas o e-mail falhou. Use o link em Usuários para reenviar.");
        }
        else Ok("Usuário criado. Use \"Redefinir senha\" para gerar o link de primeiro acesso.");
        return Redirect("/usuarios");
    }

    private async Task<string> GerarLinkAsync(ApplicationUser user, TipoTokenUsuario tipo, TimeSpan validade, CancellationToken ct)
    {
        var token = await _tokens.CriarAsync(EmpresaId, user.Id, tipo, validade, ct);
        var rota = tipo == TipoTokenUsuario.Convite ? "convite" : "redefinir-senha";
        return $"{BaseUrl}/{rota}?token={Uri.EscapeDataString(token)}&email={Uri.EscapeDataString(user.Email ?? "")}";
    }

    // BUG-059: retorna sucesso real; chamador não anuncia envio sem confirmação.
    private async Task<bool> EnviarEmailAsync(ApplicationUser user, string assunto, string corpo, CancellationToken ct)
    {
        try
        {
            await _email.EnviarAsync(new EmailMessage(user.Email ?? "", assunto, corpo, user.NomeExibicao), ct);
            return true;
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Falha ao enviar e-mail para {Email} (assunto: {Assunto}).", user.Email, assunto);
            return false;
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Atualizar(Guid id, string nome, Guid nivelId, Guid? funcionarioId, bool requer2fa, CancellationToken ct)
    {
        if (!await PodeEditar("usuarios")) return Negar();
        var user = await Db.Users.FirstOrDefaultAsync(u => u.Id == id && u.EmpresaId == EmpresaId && u.TipoEscopo == TipoEscopoUsuario.Empresa, ct);
        if (user == null) return NotFound();
        nome = (nome ?? "").Trim();
        if (nome.Length == 0 || nome.Length > 150) { Erro("Informe o nome do usuário."); return Redirect("/usuarios"); }
        if (!await Db.NiveisAcesso.AnyAsync(n => n.Id == nivelId && n.EmpresaId == EmpresaId, ct)) { Erro("Nível de acesso inválido."); return Redirect("/usuarios"); }
        Funcionario? func = null;
        if (funcionarioId.HasValue)
        {
            func = await Db.Funcionarios.FirstOrDefaultAsync(f => f.Id == funcionarioId && f.EmpresaId == EmpresaId, ct);
            if (func == null) { Erro("Funcionário inválido."); return Redirect("/usuarios"); }
        }
        if (user.FuncionarioId != funcionarioId && user.FuncionarioId.HasValue)
        {
            var antigo = await Db.Funcionarios.FirstOrDefaultAsync(f => f.Id == user.FuncionarioId && f.EmpresaId == EmpresaId, ct);
            if (antigo != null) antigo.AcessoWeb = false;
        }
        var nivelMudou = user.NivelAcessoId != nivelId;
        var funcionarioMudou = user.FuncionarioId != funcionarioId;
        var requer2FaMudou = user.Requer2FA != requer2fa;
        user.NomeExibicao = nome; user.NivelAcessoId = nivelId; user.FuncionarioId = funcionarioId; user.Requer2FA = requer2fa;
        if (func != null) func.AcessoWeb = true;
        var res = await _users.UpdateAsync(user);
        if (!res.Succeeded) { Erro(string.Join(" ", res.Errors.Select(e => e.Description))); return Redirect("/usuarios"); }
        if (nivelMudou || funcionarioMudou || requer2FaMudou)
        {
            await _users.UpdateSecurityStampAsync(user);
            if (UserAtual.Id == user.Id) await _signIn.RefreshSignInAsync(user);
        }
        await Db.SaveChangesAsync(ct);
        await Audit.RegistrarAsync("Atualizar", "UsuarioWeb", user.Id.ToString(), $"Usuário web {nome} atualizado.");
        Ok("Usuário atualizado.");
        return Redirect("/usuarios");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AlternarAtivo(Guid id, CancellationToken ct)
    {
        if (!await PodeEditar("usuarios")) return Negar();
        var user = await Db.Users.FirstOrDefaultAsync(u => u.Id == id && u.EmpresaId == EmpresaId && u.TipoEscopo == TipoEscopoUsuario.Empresa, ct);
        if (user == null) return NotFound();
        if (user.Id == UserAtual.Id) { Erro("Você não pode desativar o seu próprio usuário."); return Redirect("/usuarios"); }
        user.Ativo = !user.Ativo;
        if (!user.Ativo && user.FuncionarioId.HasValue)
        {
            var func = await Db.Funcionarios.FirstOrDefaultAsync(f => f.Id == user.FuncionarioId && f.EmpresaId == EmpresaId, ct);
            if (func != null) func.AcessoWeb = false;
        }
        await _users.UpdateAsync(user);
        // BUG-140: desativar também invalida sessões/cookies existentes (gira o security stamp).
        if (!user.Ativo) await _users.UpdateSecurityStampAsync(user);
        await Audit.RegistrarAsync(user.Ativo ? "Ativar" : "Desativar", "UsuarioWeb", user.Id.ToString(), $"Usuário {user.NomeExibicao} {(user.Ativo ? "ativado" : "desativado")}.");
        Ok(user.Ativo ? "Usuário ativado." : "Usuário desativado.");
        return Redirect("/usuarios");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RedefinirSenha(Guid id, CancellationToken ct)
    {
        if (!await PodeEditar("usuarios")) return Negar();
        var user = await Db.Users.FirstOrDefaultAsync(u => u.Id == id && u.EmpresaId == EmpresaId && u.TipoEscopo == TipoEscopoUsuario.Empresa, ct);
        if (user == null) return NotFound();
        var link = await GerarLinkAsync(user, TipoTokenUsuario.Redefinicao, TimeSpan.FromHours(2), ct);
        var enviado = await EnviarEmailAsync(user, "Redefinição de senha — Gestão de EPI",
            $"<p>Olá, {WebUtility.HtmlEncode(user.NomeExibicao)}.</p><p>Use o link abaixo para redefinir sua senha (válido por 2 horas):</p><p><a href=\"{link}\">{link}</a></p>", ct);
        await Audit.RegistrarAsync("RedefinirSenha", "UsuarioWeb", user.Id.ToString(), enviado ? "Link de redefinição gerado e enviado." : "Link gerado; envio de e-mail falhou.");
        if (ExporLinksDev) TempData["LinkDev"] = link;
        if (enviado) Ok("Link de redefinição gerado e enviado por e-mail.");
        else Erro("Link gerado, mas o e-mail falhou. Verifique o SMTP e tente novamente.");
        return Redirect("/usuarios");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ReenviarConvite(Guid id, CancellationToken ct)
    {
        if (!await PodeEditar("usuarios")) return Negar();
        var user = await Db.Users.FirstOrDefaultAsync(u => u.Id == id && u.EmpresaId == EmpresaId && u.TipoEscopo == TipoEscopoUsuario.Empresa, ct);
        if (user == null) return NotFound();
        var link = await GerarLinkAsync(user, TipoTokenUsuario.Convite, TimeSpan.FromHours(48), ct);
        var enviado = await EnviarEmailAsync(user, "Convite de acesso — Gestão de EPI",
            $"<p>Olá, {WebUtility.HtmlEncode(user.NomeExibicao)}.</p><p>Defina sua senha pelo link abaixo (válido por 48 horas):</p><p><a href=\"{link}\">{link}</a></p>", ct);
        await Audit.RegistrarAsync("ReenviarConvite", "UsuarioWeb", user.Id.ToString(), enviado ? "Convite reenviado." : "Reenvio gerou link; e-mail falhou.");
        if (ExporLinksDev) TempData["LinkDev"] = link;
        if (enviado) Ok("Convite reenviado.");
        else Erro("Link gerado, mas o e-mail falhou. Verifique o SMTP e tente novamente.");
        return Redirect("/usuarios");
    }
}

public class RegrasNegocioController : BaseController
{
    public RegrasNegocioController(AppDbContext db, ITenantContext tenant, ICurrentUser user, IDateTimeProvider dt, IAuditService audit,
        PermissionService perm, IConfiguration cfg) : base(db, tenant, user, dt, audit, perm, cfg) { }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        if (!await PodeVer("regras_negocio")) return Negar();
        Pagina("Regras de Negócio", "Parâmetros que controlam retiradas, bloqueios, avisos e estoque", "regras");
        ViewBag.PodeEditar = await PodeEditar("regras_negocio");
        return View((await ObterGuiaAsync()).Regras);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Salvar(bool retiradaObrigatoria, bool bloqueioTamanhoPorFuncionario, bool capturaAutomaticaTamanhos, int janelaAvisoVencimentoDias, decimal estoqueBaixoPadrao, CancellationToken ct)
    {
        if (!await PodeEditar("regras_negocio")) return Negar();
        var regras = await Db.RegrasNegocio.FirstOrDefaultAsync(r => r.EmpresaId == EmpresaId, ct);
        if (regras == null) { regras = new RegraNegocio { EmpresaId = EmpresaId }; Db.RegrasNegocio.Add(regras); }
        regras.RetiradaObrigatoria = retiradaObrigatoria;
        regras.BloqueioTamanhoPorFuncionario = bloqueioTamanhoPorFuncionario;
        regras.CapturaAutomaticaTamanhos = capturaAutomaticaTamanhos;
        regras.JanelaAvisoVencimentoDias = janelaAvisoVencimentoDias;
        regras.EstoqueBaixoPadrao = estoqueBaixoPadrao;
        var val = new RegraNegocioValidator().Validate(regras);
        if (!val.IsValid) { Erro(string.Join(" ", val.Errors.Select(e => e.ErrorMessage))); return Redirect("/regras-negocio"); }
        regras.AtualizadoEmUtc = Dt.UtcNow; regras.AtualizadoPorUsuarioId = UserAtual.Id;
        await Db.SaveChangesAsync(ct);
        await Audit.RegistrarAsync("Atualizar", "RegraNegocio", regras.Id.ToString(), "Regras de negócio atualizadas.");
        Ok("Regras de negócio salvas.");
        return Redirect("/regras-negocio");
    }
}

public class NotificacoesController : BaseController
{
    private readonly INotificacaoService _notificacoes;
    public NotificacoesController(AppDbContext db, ITenantContext tenant, ICurrentUser user, IDateTimeProvider dt, IAuditService audit,
        PermissionService perm, IConfiguration cfg, INotificacaoService notificacoes) : base(db, tenant, user, dt, audit, perm, cfg)
    { _notificacoes = notificacoes; }

    [HttpGet]
    public async Task<IActionResult> Index(string? filtroNome, TipoAlerta? filtroTipo, bool? filtroAtivo, CancellationToken ct)
    {
        if (!await PodeVer("alertas_notificacao")) return Negar();
        Pagina("Notificações", "Alertas automáticos por e-mail e histórico de envios", "notificacoes");
        var q = Db.AlertasNotificacao.Include(a => a.Produtos).ThenInclude(p => p.Produto).Include(a => a.Destinatarios).Where(a => a.EmpresaId == EmpresaId);
        if (!string.IsNullOrWhiteSpace(filtroNome)) q = q.Where(a => a.Nome.Contains(filtroNome.Trim()));
        if (filtroTipo.HasValue) q = q.Where(a => a.Tipo == filtroTipo.Value);
        if (filtroAtivo.HasValue) q = q.Where(a => a.Ativo == filtroAtivo.Value);
        var vm = new NotificacoesVm
        {
            Alertas = await q.OrderBy(a => a.Nome).ToListAsync(ct),
            Produtos = await Db.Produtos.Where(p => p.EmpresaId == EmpresaId).OrderBy(p => p.Nome).ToListAsync(ct),
            Envios = await Db.NotificacaoEnvios.AsNoTracking().Where(e => e.EmpresaId == EmpresaId).OrderByDescending(e => e.CriadoEmUtc).Take(30).ToListAsync(ct),
            FiltroNome = filtroNome, FiltroTipo = filtroTipo, FiltroAtivo = filtroAtivo,
            PodeEditar = await PodeEditar("alertas_notificacao")
        };
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Salvar(Guid? id, string nome, TipoAlerta tipo, bool ativo, string? emails, Guid[]? produtos, CancellationToken ct)
    {
        if (!await PodeEditar("alertas_notificacao")) return Negar();
        nome = (nome ?? "").Trim();
        if (nome.Length == 0 || nome.Length > 120) { Erro("Informe um nome de 1 a 120 caracteres."); return Redirect("/notificacoes"); }
        if (await Db.AlertasNotificacao.AnyAsync(a => a.EmpresaId == EmpresaId && a.Id != id && a.Nome.ToLower() == nome.ToLower(), ct)) { Erro("Já existe um alerta com este nome."); return Redirect("/notificacoes"); }
        var listaEmails = (emails ?? "").Split(new[] { ';', ',', '\n', '\r', ' ' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(e => e.ToLowerInvariant()).Distinct().ToList();
        if (listaEmails.Count == 0) { Erro("Informe ao menos um e-mail destinatário."); return Redirect("/notificacoes"); }
        if (listaEmails.Count > 20) { Erro("Informe no máximo 20 destinatários."); return Redirect("/notificacoes"); }
        foreach (var e in listaEmails)
            if (e.Length > 150 || !System.Net.Mail.MailAddress.TryCreate(e, out _)) { Erro($"E-mail inválido: {e}"); return Redirect("/notificacoes"); }
        var prodIds = (produtos ?? Array.Empty<Guid>()).Distinct().ToList();
        var prodValidos = await Db.Produtos.Where(p => p.EmpresaId == EmpresaId && prodIds.Contains(p.Id)).Select(p => p.Id).ToListAsync(ct);

        await using var tx = await Db.Database.BeginTransactionAsync(ct);
        AlertaNotificacao alerta;
        if (id.HasValue)
        {
            var existente = await Db.AlertasNotificacao.Include(a => a.Produtos).Include(a => a.Destinatarios).FirstOrDefaultAsync(a => a.Id == id.Value && a.EmpresaId == EmpresaId, ct);
            if (existente == null) return NotFound();
            alerta = existente;
            if (alerta.Produtos.Count > 0) Db.AlertaNotificacaoProdutos.RemoveRange(alerta.Produtos);
            if (alerta.Destinatarios.Count > 0) Db.AlertaNotificacaoDestinatarios.RemoveRange(alerta.Destinatarios);
            await Db.SaveChangesAsync(ct);
            alerta.Nome = nome; alerta.Tipo = tipo; alerta.Ativo = ativo; alerta.AtualizadoEmUtc = Dt.UtcNow;
        }
        else
        {
            alerta = new AlertaNotificacao { EmpresaId = EmpresaId, Nome = nome, Tipo = tipo, Ativo = ativo };
            Db.AlertasNotificacao.Add(alerta);
        }
        foreach (var pid in prodValidos) Db.AlertaNotificacaoProdutos.Add(new AlertaNotificacaoProduto { EmpresaId = EmpresaId, AlertaId = alerta.Id, ProdutoId = pid });
        foreach (var e in listaEmails) Db.AlertaNotificacaoDestinatarios.Add(new AlertaNotificacaoDestinatario { EmpresaId = EmpresaId, AlertaId = alerta.Id, Email = e });
        await Db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        await Audit.RegistrarAsync(id.HasValue ? "Atualizar" : "Criar", "AlertaNotificacao", alerta.Id.ToString(), $"Alerta de notificação {nome} salvo.");
        Ok("Alerta salvo com sucesso.");
        return Redirect("/notificacoes");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Excluir(Guid id, CancellationToken ct)
    {
        if (!await PodeEditar("alertas_notificacao")) return Negar();
        var alerta = await Db.AlertasNotificacao.Include(a => a.Produtos).Include(a => a.Destinatarios).FirstOrDefaultAsync(a => a.Id == id && a.EmpresaId == EmpresaId, ct);
        if (alerta == null) return NotFound();
        if (alerta.Produtos.Count > 0) Db.AlertaNotificacaoProdutos.RemoveRange(alerta.Produtos);
        if (alerta.Destinatarios.Count > 0) Db.AlertaNotificacaoDestinatarios.RemoveRange(alerta.Destinatarios);
        await Db.SaveChangesAsync(ct);
        Db.AlertasNotificacao.Remove(alerta);
        await Db.SaveChangesAsync(ct);
        await Audit.RegistrarAsync("Excluir", "AlertaNotificacao", id.ToString(), $"Alerta {alerta.Nome} excluído.");
        Ok("Alerta excluído.");
        return Redirect("/notificacoes");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Disparar(Guid id, CancellationToken ct)
    {
        if (!await PodeEditar("alertas_notificacao")) return Negar();
        var alerta = await Db.AlertasNotificacao.FirstOrDefaultAsync(a => a.Id == id && a.EmpresaId == EmpresaId, ct);
        if (alerta == null) return NotFound();
        // BUG-147: disparo manual do alerta escolhido, sem cair no dedup de 6h e sem disparar outros alertas do mesmo tipo.
        var enviados = await _notificacoes.DispararAsync(EmpresaId, alerta.Tipo, $"Disparo manual por {UserAtual.Nome}", ct, alertaId: alerta.Id, ignorarDedup: true);
        await Audit.RegistrarAsync("Disparar", "AlertaNotificacao", id.ToString(), $"Disparo manual do alerta {alerta.Nome} ({enviados} envio(s)).");
        Ok(enviados > 0 ? $"{enviados} envio(s) realizado(s) para o alerta {alerta.Nome}." : $"Nenhuma ocorrência para notificar no alerta {alerta.Nome} (ou sem destinatários).");
        return Redirect("/notificacoes");
    }
}

public class LogsAuditoriaController : BaseController
{
    private readonly ExportacaoDadosService _exportDados;
    public LogsAuditoriaController(AppDbContext db, ITenantContext tenant, ICurrentUser user, IDateTimeProvider dt, IAuditService audit,
        PermissionService perm, IConfiguration cfg, ExportacaoDadosService exportDados) : base(db, tenant, user, dt, audit, perm, cfg)
    { _exportDados = exportDados; }

    [HttpGet]
    public async Task<IActionResult> Index(string? texto, string? acao, DateOnly? inicio, DateOnly? fim, int pagina = 1, CancellationToken ct = default)
    {
        if (!await PodeVer("logs_auditoria")) return Negar();
        Pagina("Logs de Auditoria", "Registro imutável de ações realizadas no sistema", "logs-auditoria");
        var q = Db.AuditLogs.AsNoTracking().Where(a => a.EmpresaId == EmpresaId);
        if (!string.IsNullOrWhiteSpace(acao)) q = q.Where(a => a.Acao == acao);
        if (!string.IsNullOrWhiteSpace(texto))
        {
            var t = texto.Trim();
            q = q.Where(a => a.Entidade.Contains(t) || (a.Descricao != null && a.Descricao.Contains(t)) || (a.UsuarioNome != null && a.UsuarioNome.Contains(t)) || (a.UsuarioEmail != null && a.UsuarioEmail.Contains(t)));
        }
        if (inicio.HasValue) { var i = InicioDiaUtc(inicio.Value); q = q.Where(a => a.CriadoEmUtc >= i); }
        if (fim.HasValue) { var fi = InicioDiaUtc(fim.Value.AddDays(1)); q = q.Where(a => a.CriadoEmUtc < fi); }
        var total = await q.CountAsync(ct);
        var tp = Math.Max(1, (int)Math.Ceiling(total / 20.0));
        pagina = Math.Clamp(pagina, 1, tp);
        var vm = new LogsAuditoriaVm
        {
            Itens = await q.OrderByDescending(a => a.CriadoEmUtc).Skip((pagina - 1) * 20).Take(20).ToListAsync(ct),
            Pagina = pagina, TotalPaginas = tp, Total = total, Texto = texto, Acao = acao, Inicio = inicio, Fim = fim
        };
        ViewBag.Acoes = await Db.AuditLogs.AsNoTracking().Where(a => a.EmpresaId == EmpresaId).Select(a => a.Acao).Distinct().OrderBy(a => a).ToListAsync(ct);
        return View(vm);
    }

    [HttpGet]
    public async Task<IActionResult> Exportar(int formato = 1, string? texto = null, string? acao = null, DateOnly? inicio = null, DateOnly? fim = null, CancellationToken ct = default)
    {
        if (!await PodeVer("logs_auditoria")) return Negar();
        var f = new RelatorioFiltro { Texto = texto, Acao = acao, Inicio = inicio, Fim = fim, Formato = formato };
        var arquivo = await _exportDados.ExportarAsync(EmpresaId, "logs_auditoria", f, ct);
        await Audit.RegistrarAsync("Exportar", "LogsAuditoria", null, $"Exportação de logs de auditoria ({arquivo.NomeArquivo}).");
        return File(arquivo.Bytes, arquivo.ContentType, arquivo.NomeArquivo);
    }
}

public class LogsOperacionaisController : BaseController
{
    private readonly ExportacaoDadosService _exportDados;
    public LogsOperacionaisController(AppDbContext db, ITenantContext tenant, ICurrentUser user, IDateTimeProvider dt, IAuditService audit,
        PermissionService perm, IConfiguration cfg, ExportacaoDadosService exportDados) : base(db, tenant, user, dt, audit, perm, cfg)
    { _exportDados = exportDados; }

    [HttpGet]
    public async Task<IActionResult> Index(DateOnly? inicio, DateOnly? fim, OrigemLog? origem, Guid? maquinaId, string? categoria, string? acao, int pagina = 1, CancellationToken ct = default)
    {
        if (!await PodeVer("logs_operacionais")) return Negar();
        Pagina("Logs Operacionais", "Eventos de sistema, usuários e máquinas", "logs-operacionais");
        var q = Db.LogsOperacionais.AsNoTracking().Where(l => l.EmpresaId == EmpresaId);
        if (inicio.HasValue) { var i = InicioDiaUtc(inicio.Value); q = q.Where(l => l.CriadoEmUtc >= i); }
        if (fim.HasValue) { var fi = InicioDiaUtc(fim.Value.AddDays(1)); q = q.Where(l => l.CriadoEmUtc < fi); }
        if (origem.HasValue) q = q.Where(l => l.Origem == origem.Value);
        if (maquinaId.HasValue) q = q.Where(l => l.MaquinaId == maquinaId.Value);
        if (!string.IsNullOrWhiteSpace(categoria)) q = q.Where(l => l.Categoria == categoria);
        if (!string.IsNullOrWhiteSpace(acao)) q = q.Where(l => l.Acao == acao);
        var total = await q.CountAsync(ct);
        var tp = Math.Max(1, (int)Math.Ceiling(total / 20.0));
        pagina = Math.Clamp(pagina, 1, tp);
        var vm = new LogsOperacionaisVm
        {
            Itens = await q.OrderByDescending(l => l.CriadoEmUtc).Skip((pagina - 1) * 20).Take(20).ToListAsync(ct),
            Pagina = pagina, TotalPaginas = tp, Total = total, Inicio = inicio, Fim = fim, Origem = origem, MaquinaId = maquinaId, Categoria = categoria, Acao = acao,
            Maquinas = await Db.Maquinas.IgnoreQueryFilters().Where(m => m.EmpresaId == EmpresaId).ToDictionaryAsync(m => m.Id, m => m.Nome, ct),
            MaquinasOpcoes = await Db.Maquinas.IgnoreQueryFilters().Where(m => m.EmpresaId == EmpresaId).OrderBy(m => m.Nome).ToListAsync(ct),
            Categorias = await Db.LogsOperacionais.AsNoTracking().Where(l => l.EmpresaId == EmpresaId).Select(l => l.Categoria).Distinct().OrderBy(x => x).ToListAsync(ct),
            Acoes = await Db.LogsOperacionais.AsNoTracking().Where(l => l.EmpresaId == EmpresaId).Select(l => l.Acao).Distinct().OrderBy(x => x).ToListAsync(ct)
        };
        return View(vm);
    }

    [HttpGet]
    public async Task<IActionResult> Exportar(int formato = 1, DateOnly? inicio = null, DateOnly? fim = null, OrigemLog? origem = null,
        Guid? maquinaId = null, string? categoria = null, string? acao = null, CancellationToken ct = default)
    {
        if (!await PodeVer("logs_operacionais")) return Negar();
        var f = new RelatorioFiltro { Inicio = inicio, Fim = fim, Origem = (int?)origem, MaquinaId = maquinaId, Categoria = categoria, Acao = acao, Formato = formato };
        var arquivo = await _exportDados.ExportarAsync(EmpresaId, "logs_operacionais", f, ct);
        await Audit.RegistrarAsync("Exportar", "LogsOperacionais", null, $"Exportação de logs operacionais ({arquivo.NomeArquivo}).");
        return File(arquivo.Bytes, arquivo.ContentType, arquivo.NomeArquivo);
    }
}

public class IntegracaoApiController : BaseController
{
    private readonly ISecretProtector _secretProtector;
    public IntegracaoApiController(AppDbContext db, ITenantContext tenant, ICurrentUser user, IDateTimeProvider dt, IAuditService audit,
        PermissionService perm, IConfiguration cfg, ISecretProtector secretProtector) : base(db, tenant, user, dt, audit, perm, cfg)
    { _secretProtector = secretProtector; }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        if (!await PodeVer("integracao_api")) return Negar();
        Pagina("Integração de API", "Chaves de API, webhooks e documentação dos endpoints", "integracao");
        var vm = new IntegracaoVm
        {
            Chaves = await Db.ApiChaves.AsNoTracking().Where(c => c.EmpresaId == EmpresaId).OrderByDescending(c => c.CriadoEmUtc).ToListAsync(ct),
            Webhooks = await Db.Webhooks.AsNoTracking().Where(w => w.EmpresaId == EmpresaId).OrderBy(w => w.Nome).ToListAsync(ct),
            UrlBase = BaseUrl,
            NovaChave = TempData["NovaChave"] as string,
            NovoWebhookSegredo = TempData["NovoSegredo"] as string,
            PodeEditar = await PodeEditar("integracao_api")
        };
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CriarChave(string nome, int? validadeDias, string? ipsPermitidos, CancellationToken ct)
    {
        if (!await PodeEditar("integracao_api")) return Negar();
        nome = (nome ?? "").Trim();
        if (nome.Length == 0 || nome.Length > 100) { Erro("Informe um nome de 1 a 100 caracteres para a chave."); return Redirect("/integracao-api"); }
        if (validadeDias.HasValue && (validadeDias < 1 || validadeDias > 3650)) { Erro("A validade deve estar entre 1 e 3650 dias."); return Redirect("/integracao-api"); }
        string? ips = string.IsNullOrWhiteSpace(ipsPermitidos) ? null : ipsPermitidos.Trim();
        if (ips != null)
        {
            foreach (var item in ips.Split(new[] { ',', ';', '\n', '\r', ' ' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var partes = item.Split('/');
                if (!IPAddress.TryParse(partes[0], out var ipFaixa))
                { Erro($"IP ou faixa CIDR inválida: {item}"); return Redirect("/integracao-api"); }
                // BUG-147: prefixo máximo depende da família (32 para IPv4, 128 para IPv6).
                var maxPrefixo = ipFaixa.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6 ? 128 : 32;
                if (partes.Length == 2 && (!int.TryParse(partes[1], out var pref) || pref < 0 || pref > maxPrefixo))
                { Erro($"IP ou faixa CIDR inválida: {item}"); return Redirect("/integracao-api"); }
                if (partes.Length > 2) { Erro($"IP ou faixa CIDR inválida: {item}"); return Redirect("/integracao-api"); }
            }
        }
        var sufixo = Convert.ToHexString(RandomNumberGenerator.GetBytes(4)).ToLowerInvariant();
        var segredo = HashUtil.Token(24);
        var chave = $"epi_{sufixo}_{segredo}";
        var registro = new ApiChave
        {
            EmpresaId = EmpresaId, Nome = nome, Prefixo = chave[..12], ChaveHash = HashUtil.Sha256Hex(chave),
            ExpiraEm = validadeDias.HasValue ? Dt.UtcNow.AddDays(validadeDias.Value) : null, IpsPermitidos = ips, Ativo = true,
            CriadoPorUsuarioId = UserAtual.Id, CriadoEmUtc = Dt.UtcNow
        };
        Db.ApiChaves.Add(registro);
        await Db.SaveChangesAsync(ct);
        await Audit.RegistrarAsync("Criar", "ApiChave", registro.Id.ToString(), $"Chave de API \"{nome}\" criada.");
        TempData["NovaChave"] = chave;
        Ok("Chave de API criada. Copie a chave agora: ela não será exibida novamente.");
        return Redirect("/integracao-api");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RevogarChave(Guid id, CancellationToken ct)
    {
        if (!await PodeEditar("integracao_api")) return Negar();
        var chave = await Db.ApiChaves.FirstOrDefaultAsync(c => c.Id == id && c.EmpresaId == EmpresaId, ct);
        if (chave == null) return NotFound();
        chave.Ativo = false; chave.RevogadaEmUtc = Dt.UtcNow;
        await Db.SaveChangesAsync(ct);
        await Audit.RegistrarAsync("Revogar", "ApiChave", id.ToString(), $"Chave de API \"{chave.Nome}\" revogada.");
        Ok("Chave revogada.");
        return Redirect("/integracao-api");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CriarWebhook(string nome, string url, string? eventos, string? segredo, CancellationToken ct)
    {
        if (!await PodeEditar("integracao_api")) return Negar();
        nome = (nome ?? "").Trim(); url = (url ?? "").Trim();
        if (nome.Length == 0 || nome.Length > 100) { Erro("Informe um nome de 1 a 100 caracteres para o webhook."); return Redirect("/integracao-api"); }
        if (url.Length > 500 || !Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != "http" && uri.Scheme != "https"))
        { Erro("Informe uma URL http(s) válida para o webhook."); return Redirect("/integracao-api"); }
        // BUG-058/BUG-133: anti-SSRF no cadastro (literal + DNS) — o comentário antigo prometia DNS,
        // mas só o literal era checado; agora resolve o host e rejeita nomes que apontem para IP proibido.
        if (!WebhookSeguranca.UrlPermitida(uri, out var motivoUrl)) { Erro($"URL não permitida: {motivoUrl}"); return Redirect("/integracao-api"); }
        var (okHostWh, motivoHostWh) = await WebhookSeguranca.HostPermitidoAsync(uri.Host, async h => await System.Net.Dns.GetHostAddressesAsync(h, ct));
        if (!okHostWh) { Erro($"URL não permitida: {motivoHostWh}"); return Redirect("/integracao-api"); }
        var permitidos = new[] { "*", "retirada.criada", "estoque.baixo", "ficha.emitida" };
        var listaEventos = (eventos ?? "").Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(e => e.ToLowerInvariant()).Distinct().ToList();
        if (listaEventos.Count == 0) listaEventos.Add("retirada.criada");
        if (listaEventos.Any(e => !permitidos.Contains(e))) { Erro("Eventos permitidos: retirada.criada, estoque.baixo, ficha.emitida ou *."); return Redirect("/integracao-api"); }
        var seg = string.IsNullOrWhiteSpace(segredo) ? HashUtil.Token(24) : segredo.Trim();
        if (seg.Length > 200) { Erro("O segredo deve ter no máximo 200 caracteres."); return Redirect("/integracao-api"); }
        var webhook = new Webhook { EmpresaId = EmpresaId, Nome = nome, Url = url, Eventos = string.Join(",", listaEventos), SegredoCriptografado = _secretProtector.Protect(seg), Ativo = true, CriadoEmUtc = Dt.UtcNow };
        Db.Webhooks.Add(webhook);
        await Db.SaveChangesAsync(ct);
        await Audit.RegistrarAsync("Criar", "Webhook", webhook.Id.ToString(), $"Webhook \"{nome}\" criado.");
        TempData["NovoSegredo"] = seg;
        Ok("Webhook criado. Guarde o segredo para validar a assinatura HMAC-SHA256.");
        return Redirect("/integracao-api");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AlternarWebhook(Guid id, CancellationToken ct)
    {
        if (!await PodeEditar("integracao_api")) return Negar();
        var webhook = await Db.Webhooks.FirstOrDefaultAsync(w => w.Id == id && w.EmpresaId == EmpresaId, ct);
        if (webhook == null) return NotFound();
        webhook.Ativo = !webhook.Ativo;
        await Db.SaveChangesAsync(ct);
        await Audit.RegistrarAsync(webhook.Ativo ? "Ativar" : "Desativar", "Webhook", id.ToString(), $"Webhook \"{webhook.Nome}\" {(webhook.Ativo ? "ativado" : "desativado")}.");
        Ok(webhook.Ativo ? "Webhook ativado." : "Webhook desativado.");
        return Redirect("/integracao-api");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ExcluirWebhook(Guid id, CancellationToken ct)
    {
        if (!await PodeEditar("integracao_api")) return Negar();
        var webhook = await Db.Webhooks.FirstOrDefaultAsync(w => w.Id == id && w.EmpresaId == EmpresaId, ct);
        if (webhook == null) return NotFound();
        Db.Webhooks.Remove(webhook);
        await Db.SaveChangesAsync(ct);
        await Audit.RegistrarAsync("Excluir", "Webhook", id.ToString(), $"Webhook \"{webhook.Nome}\" excluído.");
        Ok("Webhook excluído.");
        return Redirect("/integracao-api");
    }

    [AllowAnonymous]
    [HttpGet("/api/docs")]
    public async Task<IActionResult> Docs()
    {
        if (Tenant.EmpresaId != null)
        {
            if (!UserAtual.IsAuthenticated) return Redirect($"/entrar?returnUrl={Uri.EscapeDataString("/api/docs")}");
            if (!await PodeVer("integracao_api")) return Negar();
        }
        return View("~/Views/IntegracaoApi/Docs.cshtml");
    }
}
