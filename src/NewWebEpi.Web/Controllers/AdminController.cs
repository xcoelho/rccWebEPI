using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using NewWebEpi.Application;
using NewWebEpi.Domain;
using NewWebEpi.Infrastructure.Identity;
using NewWebEpi.Infrastructure.Persistence;
using NewWebEpi.Infrastructure.Services;
using NewWebEpi.Web.Infrastructure;
using NewWebEpi.Web.Models;

namespace NewWebEpi.Web.Controllers;

[Route("admin")]
public class AdminController : Controller
{
    private readonly AppDbContext _db;
    private readonly UserManager<ApplicationUser> _users;
    private readonly SignInManager<ApplicationUser> _signIn;
    private readonly IAuditService _audit;
    private readonly ICurrentUser _user;

    public AdminController(AppDbContext db, UserManager<ApplicationUser> users, SignInManager<ApplicationUser> signIn, IAuditService audit, ICurrentUser user)
    { _db = db; _users = users; _signIn = signIn; _audit = audit; _user = user; }

    [HttpGet("")]
    [AdminRcAuthorize]
    public async Task<IActionResult> Index()
    {
        var empresas = await _db.Empresas.AsNoTracking().OrderBy(e => e.NomeFantasia).ToListAsync();
        ViewBag.Funcionarios = await _db.Funcionarios.IgnoreQueryFilters().Where(f => f.ExcluidoEmUtc == null).GroupBy(f => f.EmpresaId).Select(g => new { g.Key, Total = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Total);
        ViewBag.Usuarios = await _db.Users.Where(u => u.EmpresaId != null).GroupBy(u => u.EmpresaId!.Value).Select(g => new { g.Key, Total = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Total);
        ViewBag.AdminNome = _user.Nome;
        if (TempData["SenhaProvisoria"] is string senha)
        {
            ViewBag.SenhaProvisoria = senha;
            ViewBag.SenhaEmpresa = TempData["SenhaEmpresa"];
            ViewBag.SenhaLogin = TempData["SenhaLogin"];
        }
        return View(empresas);
    }

    [HttpGet("entrar")]
    [AllowAnonymous]
    public IActionResult Login()
    {
        if (_user.IsAuthenticated && _user.IsAdminRC) return Redirect("/admin");
        return View(new AdminLoginVm());
    }

    [HttpPost("entrar")]
    [AllowAnonymous]
    [EnableRateLimiting("login")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(AdminLoginVm model)
    {
        if (string.IsNullOrWhiteSpace(model.Email) || string.IsNullOrWhiteSpace(model.Senha))
        {
            model.Erro = "Informe e-mail e senha.";
            return View(model);
        }
        var emailUpper = model.Email.Trim().ToUpperInvariant();
        var user = await _db.Users.FirstOrDefaultAsync(u => u.TipoEscopo == TipoEscopoUsuario.AdminRC && (u.NormalizedEmail == emailUpper || u.NormalizedUserName == "RC:" + emailUpper));
        if (user == null || !user.Ativo)
        {
            model.Erro = "E-mail ou senha inválidos.";
            return View(model);
        }
        var result = await _signIn.PasswordSignInAsync(user, model.Senha, isPersistent: false, lockoutOnFailure: true);
        if (result.IsLockedOut)
        {
            // BUG-092.6: mensagem uniforme (não confirma existência/bloqueio da conta).
            model.Erro = "Usuário ou senha inválidos.";
            return View(model);
        }
        if (result.RequiresTwoFactor)
            return Redirect("/admin/entrar/2fa");
        if (!result.Succeeded)
        {
            model.Erro = "E-mail ou senha inválidos.";
            return View(model);
        }
        // BUG-132: o AdminRC também cumpre troca de senha provisória e 2FA obrigatório.
        if (user.DeveTrocarSenha) return Redirect("/conta/trocar-senha");
        if (user.Requer2FA && !user.TwoFactorEnabled) return Redirect("/conta/ativar-2fa");
        await _audit.RegistrarAsync("Login", "AdminRC", user.Id.ToString(), "Login AdminRC realizado.", empresaId: Guid.Empty, origem: "AdminRC");
        return Redirect("/admin");
    }

    [HttpGet("entrar/2fa")]
    [AllowAnonymous]
    public IActionResult TwoFactor() => View(new LoginVm { Erro = null });

    [HttpPost("entrar/2fa")]
    [AllowAnonymous]
    // BUG-104: mesmo freio do login do tenant — sem rate-limit, quem tem a senha do super-admin
    // bruta o TOTP (10^6, janela ±1) sem contenção por IP nem por usuário.
    [EnableRateLimiting("login")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> TwoFactor(LoginVm model)
    {
        var codigo = (model.Codigo ?? "").Replace(" ", "").Replace("-", "");
        // BUG-131: no desafio 2FA o principal da sessão ainda não existe (o cookie é
        // Identity.TwoFactorUserId); GetUserAsync(User) retornava null e o lockout/auditoria
        // de falhas nunca executava. O usuário em verificação vem do novo helper do SignInManager.
        var pendente = await _signIn.GetTwoFactorAuthenticationUserAsync();
        if (pendente == null)
        {
            model.Erro = "Sessão de verificação expirada. Faça login novamente.";
            return View(model);
        }
        var falhasAntes = await _users.GetAccessFailedCountAsync(pendente);
        var result = await _signIn.TwoFactorAuthenticatorSignInAsync(codigo, false, false);
        if (result.Succeeded)
        {
            await _users.ResetAccessFailedCountAsync(pendente);
            await _audit.RegistrarAsync("Login 2FA", "AdminRC", pendente.Id.ToString(), "Login AdminRC com 2FA.", empresaId: Guid.Empty, origem: "AdminRC");
            if (pendente.DeveTrocarSenha) return Redirect("/conta/trocar-senha");
            return Redirect("/admin");
        }
        // BUG-104: conta a falha no usuário em verificação 2FA (lockout Identity após o limiar)
        // e audita a tentativa — fecha força bruta mesmo trocando de IP.
        if (await _users.IsLockedOutAsync(pendente))
        {
            await _audit.RegistrarAsync("Login 2FA bloqueado", "AdminRC", pendente.Id.ToString(), "Conta temporariamente bloqueada por falhas de 2FA.", empresaId: Guid.Empty, origem: "AdminRC");
            model.Erro = "Conta temporariamente bloqueada por tentativas inválidas. Tente novamente em 15 minutos.";
            return View(model);
        }
        // O SignInManager já incrementa a falha em algumas versões do Identity; só conta aqui se não contou.
        if (await _users.GetAccessFailedCountAsync(pendente) == falhasAntes)
            await _users.AccessFailedAsync(pendente);
        var bloqueadoAgora = await _users.IsLockedOutAsync(pendente);
        await _audit.RegistrarAsync(bloqueadoAgora ? "Login 2FA bloqueado" : "Login 2FA falhou", "AdminRC", pendente.Id.ToString(),
            bloqueadoAgora ? "Conta temporariamente bloqueada por falhas de 2FA." : "Código TOTP inválido na segunda etapa do AdminRC.", empresaId: Guid.Empty, origem: "AdminRC");
        model.Erro = bloqueadoAgora
            ? "Conta temporariamente bloqueada por tentativas inválidas. Tente novamente em 15 minutos."
            : "Código inválido ou expirado.";
        return View(model);
    }

    [HttpPost("sair")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        if (_user.IsAuthenticated) await _audit.RegistrarAsync("Logout", "AdminRC", null, "Logout AdminRC.", empresaId: Guid.Empty, origem: "AdminRC");
        await _signIn.SignOutAsync();
        return Redirect("/admin/entrar");
    }

    [HttpPost("empresas/criar")]
    [AdminRcAuthorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CriarEmpresa(string nomeFantasia, string razaoSocial, string cnpj, string slug, string? cidade, string? estado,
        string adminNome, string adminEmail, string? senhaProvisoria)
    {
        var emp = new Empresa
        {
            NomeFantasia = (nomeFantasia ?? "").Trim(), RazaoSocial = (razaoSocial ?? "").Trim(),
            Cnpj = Regras.SomenteAlfanumerico(cnpj), Slug = (slug ?? "").Trim().ToLowerInvariant(),
            Cidade = cidade?.Trim(), Estado = string.IsNullOrWhiteSpace(estado) ? null : estado.Trim().ToUpperInvariant()
        };
        var erros = new List<string>();
        var val = new EmpresaValidator().Validate(emp);
        erros.AddRange(val.Errors.Select(e => e.ErrorMessage));
        if (string.IsNullOrWhiteSpace(adminNome)) erros.Add("Informe o nome do administrador da empresa.");
        var email = (adminEmail ?? "").Trim();
        if (string.IsNullOrWhiteSpace(email) || !email.Contains('@')) erros.Add("Informe um e-mail válido para o administrador.");
        if (await _db.Empresas.AnyAsync(e => e.Slug == emp.Slug)) erros.Add("Já existe uma empresa com este slug.");
        if (await _db.Empresas.AnyAsync(e => e.Cnpj == emp.Cnpj)) erros.Add("Já existe uma empresa com este CNPJ.");
        var login = new string(email.Split('@')[0].ToLowerInvariant().Where(c => char.IsLetterOrDigit(c) || c == '.' || c == '_' || c == '-').ToArray());
        if (string.IsNullOrWhiteSpace(login)) login = "admin";
        var senha = string.IsNullOrWhiteSpace(senhaProvisoria) ? $"Epi@{Guid.NewGuid().ToString("N")[..6]}aA1!" : senhaProvisoria!;
        var erroSenha = Regras.ValidarSenhaForte(senha);
        if (erroSenha != null) erros.Add("Senha provisória: " + erroSenha);
        if (erros.Count > 0)
        {
            TempData["Erro"] = string.Join(" ", erros);
            return Redirect("/admin");
        }

        var empresaId = Guid.CreateVersion7();
        emp.Id = empresaId;
        _db.Empresas.Add(emp);
        _db.RegrasNegocio.Add(new RegraNegocio { EmpresaId = empresaId });
        var nivel = new NivelAcesso { EmpresaId = empresaId, Nome = "Administrador", Descricao = "Acesso total ao sistema.", TodosSetores = true };
        foreach (var ent in Permissoes.Entidades)
            nivel.Permissoes.Add(new NivelAcessoPermissao { EmpresaId = empresaId, NivelAcessoId = nivel.Id, Entidade = ent.Chave, Visualizar = true, Editar = true });
        _db.NiveisAcesso.Add(nivel);

        var modelo = new ModeloFicha
        {
            EmpresaId = empresaId, Nome = "Modelo Padrão", Titulo = "Ficha de Controle de EPI", Padrao = true,
            Pagina = "A4", Orientacao = "Portrait", MargemSuperior = 36, MargemInferior = 36, MargemLateral = 36,
            CorPrimaria = "#127a3c", CorSecundaria = "#10273d", Fonte = "Arial"
        };
        modelo.Secoes.Add(new ModeloFichaSecao { EmpresaId = empresaId, ModeloId = modelo.Id, Ordem = 1, Tipo = TipoSecaoFicha.Cabecalho, OpcoesJson = "{\"titulo\":\"Ficha de Controle de EPI\",\"mostrarLogo\":true,\"mostrarCodigo\":true}" });
        modelo.Secoes.Add(new ModeloFichaSecao { EmpresaId = empresaId, ModeloId = modelo.Id, Ordem = 2, Tipo = TipoSecaoFicha.DadosFuncionario, OpcoesJson = "{\"campos\":[\"nome\",\"matricula\",\"funcao\",\"setor\",\"centro_custo\",\"data_admissao\"]}" });
        modelo.Secoes.Add(new ModeloFichaSecao { EmpresaId = empresaId, ModeloId = modelo.Id, Ordem = 3, Tipo = TipoSecaoFicha.TabelaTransacoes, OpcoesJson = "{\"colunas\":[\"produto\",\"codigo\",\"tamanho\",\"certificado\",\"data\",\"tempo_max\",\"local\",\"autorizacao\"],\"tipos\":[\"retirada\",\"devolucao\",\"troca\"],\"agrupado\":false,\"ordenacao\":\"data_desc\",\"mostrarHorario\":true,\"mostrarRotulos\":true}" });
        modelo.Secoes.Add(new ModeloFichaSecao { EmpresaId = empresaId, ModeloId = modelo.Id, Ordem = 4, Tipo = TipoSecaoFicha.Assinatura, OpcoesJson = "{\"assinantes\":[\"funcionario\",\"supervisor\"],\"rotuloFuncionario\":\"Assinatura do Funcionário\",\"rotuloSupervisor\":\"Assinatura do Supervisor\",\"mostrarData\":true,\"novaPagina\":false}" });
        _db.ModelosFicha.Add(modelo);

        var admin = new ApplicationUser
        {
            Id = Guid.CreateVersion7(), EmpresaId = empresaId, UserName = $"{empresaId:N}:{login}", Email = email,
            EmailConfirmed = true, NomeExibicao = adminNome.Trim(), TipoEscopo = TipoEscopoUsuario.Empresa,
            NivelAcessoId = nivel.Id, Ativo = true, DeveTrocarSenha = true, Requer2FA = true, CriadoEmUtc = DateTimeOffset.UtcNow
        };
        var result = await _users.CreateAsync(admin, senha);
        if (!result.Succeeded)
        {
            TempData["Erro"] = string.Join(" ", result.Errors.Select(e => e.Description));
            return Redirect("/admin");
        }
        await _db.SaveChangesAsync();
        await _audit.RegistrarAsync("CriarEmpresa", "Empresa", empresaId.ToString(), $"Empresa {emp.NomeFantasia} criada com administrador {email}.", empresaId: empresaId, origem: "AdminRC");
        TempData["SenhaProvisoria"] = senha;
        TempData["SenhaEmpresa"] = emp.NomeFantasia;
        TempData["SenhaLogin"] = $"{login} (ou {email})";
        return Redirect("/admin");
    }

    [HttpPost("empresas/{id:guid}/alternar")]
    [AdminRcAuthorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AlternarEmpresa(Guid id)
    {
        var emp = await _db.Empresas.FirstOrDefaultAsync(e => e.Id == id);
        if (emp == null) { TempData["Erro"] = "Empresa não encontrada."; return Redirect("/admin"); }
        emp.Ativo = !emp.Ativo;
        emp.AtualizadoEmUtc = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync();
        await _audit.RegistrarAsync(emp.Ativo ? "AtivarEmpresa" : "DesativarEmpresa", "Empresa", emp.Id.ToString(), $"Empresa {emp.NomeFantasia} {(emp.Ativo ? "ativada" : "desativada")}.", empresaId: emp.Id, origem: "AdminRC");
        TempData["Sucesso"] = emp.Ativo ? "Empresa ativada." : "Empresa desativada.";
        return Redirect("/admin");
    }
}
