using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NewWebEpi.Application;
using NewWebEpi.Domain;
using NewWebEpi.Infrastructure.Identity;
using NewWebEpi.Infrastructure.Persistence;
using NewWebEpi.Infrastructure.Services;
using NewWebEpi.Web.Models;
using QRCoder;

namespace NewWebEpi.Web.Controllers;

[AllowAnonymous]
public class AccountController : Controller
{
    private readonly AppDbContext _db;
    private readonly UserManager<ApplicationUser> _users;
    private readonly SignInManager<ApplicationUser> _signIn;
    private readonly ITenantContext _tenant;
    private readonly IAuditService _audit;
    private readonly TokenService _tokens;
    private readonly IEmailSenderService _email;
    private readonly IConfiguration _cfg;
    private readonly ILogger<AccountController> _log;

    public AccountController(AppDbContext db, UserManager<ApplicationUser> users, SignInManager<ApplicationUser> signIn,
        ITenantContext tenant, IAuditService audit, TokenService tokens, IEmailSenderService email, IConfiguration cfg, ILogger<AccountController> log)
    { _db = db; _users = users; _signIn = signIn; _tenant = tenant; _audit = audit; _tokens = tokens; _email = email; _cfg = cfg; _log = log; }

    private Guid? EmpresaId => _tenant.EmpresaId;
    private bool ExporLinksDev => _cfg.GetValue("Email:ExposeDevLinks", false);
    private string BaseUrl => $"{Request.Scheme}://{Request.Host}";

    [HttpGet("/entrar")]
    public IActionResult Login(string? returnUrl = null)
    {
        if (EmpresaId == null) return Redirect("/admin/entrar");
        if (User.Identity?.IsAuthenticated == true) return Redirect("/");
        return View(new LoginVm { ReturnUrl = returnUrl });
    }

    [HttpPost("/entrar")]
    [EnableRateLimiting("login")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginVm model)
    {
        if (EmpresaId == null) return Redirect("/admin/entrar");
        if (string.IsNullOrWhiteSpace(model.Usuario) || string.IsNullOrWhiteSpace(model.Senha))
        {
            model.Erro = "Informe usuário e senha.";
            return View(model);
        }
        var empresaId = EmpresaId.Value;
        var login = model.Usuario.Trim();
        var unameUpper = $"{empresaId:N}:{login}".ToUpperInvariant();
        var emailUpper = login.ToUpperInvariant();
        var user = await _db.Users.FirstOrDefaultAsync(u => u.EmpresaId == empresaId && u.TipoEscopo == TipoEscopoUsuario.Empresa
            && (u.NormalizedUserName == unameUpper || u.NormalizedEmail == emailUpper));
        if (user == null)
        {
            await _audit.RegistrarAsync("Login falhou", "Conta", null, "Credenciais inválidas.", empresaId: empresaId);
            model.Erro = "Usuário ou senha inválidos.";
            return View(model);
        }
        var result = await _signIn.PasswordSignInAsync(user, model.Senha, model.Lembrar, lockoutOnFailure: true);
        if (!user.Ativo)
        {
            if (result.Succeeded || result.RequiresTwoFactor) await _signIn.SignOutAsync();
            await _audit.RegistrarAsync("Login falhou", "Conta", user.Id.ToString(), "Usuário inativo.", empresaId: empresaId);
            model.Erro = "Usuário ou senha inválidos.";
            return View(model);
        }
        if (result.IsLockedOut)
        {
            // BUG-092.6: mensagem uniforme (não confirma existência/bloqueio da conta).
            await _audit.RegistrarAsync("Login bloqueado", "Conta", user.Id.ToString(), "Conta bloqueada por tentativas inválidas.", empresaId: empresaId);
            model.Erro = "Usuário ou senha inválidos.";
            return View(model);
        }
        if (result.RequiresTwoFactor)
            return Redirect($"/entrar/2fa?returnUrl={Uri.EscapeDataString(model.ReturnUrl ?? "/")}&lembrar={(model.Lembrar ? "1" : "0")}");
        if (!result.Succeeded)
        {
            await _audit.RegistrarAsync("Login falhou", "Conta", user.Id.ToString(), "Senha inválida.", empresaId: empresaId);
            model.Erro = "Usuário ou senha inválidos.";
            return View(model);
        }
        await _audit.RegistrarAsync("Login", "Conta", user.Id.ToString(), "Login realizado com sucesso.", empresaId: empresaId);
        if (user.DeveTrocarSenha) return Redirect("/conta/trocar-senha");
        if (user.Requer2FA && !user.TwoFactorEnabled) return Redirect("/conta/ativar-2fa");
        if (!string.IsNullOrWhiteSpace(model.ReturnUrl) && Url.IsLocalUrl(model.ReturnUrl)) return LocalRedirect(model.ReturnUrl);
        return Redirect("/");
    }

    [HttpGet("/entrar/2fa")]
    public IActionResult TwoFactor(string? returnUrl = null, string? lembrar = null)
    {
        if (EmpresaId == null) return Redirect("/admin/entrar");
        return View(new LoginVm { ReturnUrl = returnUrl, Lembrar = lembrar == "1" });
    }

    [HttpPost("/entrar/2fa")]
    [EnableRateLimiting("login")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> TwoFactor(LoginVm model)
    {
        if (EmpresaId == null) return Redirect("/admin/entrar");
        var codigo = (model.Codigo ?? "").Replace(" ", "").Replace("-", "");
        if (codigo.Length != 6)
        {
            model.Erro = "Informe o código de 6 dígitos do aplicativo autenticador.";
            return View(model);
        }
        // BUG-140: no desafio 2FA o principal ainda não está autenticado; auditoria e contagem de
        // falhas (lockout Identity) usam o usuário do cookie Identity.TwoFactorUserId.
        var pendente = await _signIn.GetTwoFactorAuthenticationUserAsync();
        if (pendente == null)
        {
            model.Erro = "Sessão de verificação expirada. Faça login novamente.";
            return View(model);
        }
        var falhasAntes = await _users.GetAccessFailedCountAsync(pendente);
        var result = await _signIn.TwoFactorAuthenticatorSignInAsync(codigo, model.Lembrar, rememberClient: false);
        if (result.Succeeded)
        {
            await _users.ResetAccessFailedCountAsync(pendente);
            await _audit.RegistrarAsync("Login 2FA", "Conta", pendente.Id.ToString(), "Login com código 2FA.", empresaId: EmpresaId);
            if (!string.IsNullOrWhiteSpace(model.ReturnUrl) && Url.IsLocalUrl(model.ReturnUrl)) return LocalRedirect(model.ReturnUrl);
            return Redirect("/");
        }
        if (await _users.IsLockedOutAsync(pendente))
        {
            await _audit.RegistrarAsync("Login 2FA bloqueado", "Conta", pendente.Id.ToString(), "Conta temporariamente bloqueada por falhas de 2FA.", empresaId: EmpresaId);
            model.Erro = "Conta temporariamente bloqueada por tentativas inválidas. Tente novamente em 15 minutos.";
            return View(model);
        }
        // Algumas versões do Identity já incrementam a falha dentro do SignInManager; evita contagem dupla.
        if (await _users.GetAccessFailedCountAsync(pendente) == falhasAntes)
            await _users.AccessFailedAsync(pendente);
        var bloqueadoAgora = await _users.IsLockedOutAsync(pendente);
        await _audit.RegistrarAsync(bloqueadoAgora ? "Login 2FA bloqueado" : "Login 2FA falhou", "Conta", pendente.Id.ToString(),
            bloqueadoAgora ? "Conta temporariamente bloqueada por falhas de 2FA." : "Código TOTP inválido na segunda etapa do login.",
            empresaId: EmpresaId);
        model.Erro = bloqueadoAgora
            ? "Conta temporariamente bloqueada por tentativas inválidas. Tente novamente em 15 minutos."
            : "Código inválido ou expirado.";
        return View(model);
    }

    [HttpPost("/sair")]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        var empresaId = EmpresaId;
        if (empresaId.HasValue) await _audit.RegistrarAsync("Logout", "Conta", null, "Logout realizado.", empresaId: empresaId);
        await _signIn.SignOutAsync();
        return empresaId.HasValue ? Redirect("/entrar") : Redirect("/admin/entrar");
    }

    [HttpGet("/conta")]
    [Authorize]
    public async Task<IActionResult> Conta()
    {
        var user = await _users.GetUserAsync(User);
        if (user == null) return Redirect("/entrar");
        ViewBag.PageTitle = "Minha conta";
        ViewBag.PageSub = "Segurança e dados de acesso";
        ViewBag.ActiveNav = "conta";
        ViewBag.LogoEmpresa = _tenant.LogoStorageKey;
        ViewBag.EmpresaNome = _tenant.NomeEmpresa;
        return View(user);
    }

    [HttpGet("/conta/trocar-senha")]
    [Authorize]
    public async Task<IActionResult> TrocarSenha()
    {
        ViewBag.PageTitle = "Trocar senha";
        ViewBag.PageSub = "Defina uma nova senha com no mínimo 10 caracteres, letras maiúsculas, minúsculas, número e símbolo.";
        ViewBag.ActiveNav = "conta";
        var user = await _users.GetUserAsync(User);
        ViewBag.ForcarTroca = user?.DeveTrocarSenha == true;
        return View(new LoginVm());
    }

    [HttpPost("/conta/trocar-senha")]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> TrocarSenha(LoginVm model, string? novaSenha = null, string? confirmar = null)
    {
        ViewBag.PageTitle = "Trocar senha";
        ViewBag.PageSub = "Defina uma nova senha forte.";
        ViewBag.ActiveNav = "conta";
        var user = await _users.GetUserAsync(User);
        if (user == null) return Redirect("/entrar");
        ViewBag.ForcarTroca = user.DeveTrocarSenha;
        var nova = novaSenha ?? "";
        var erro = Regras.ValidarSenhaForte(nova);
        if (erro == null && nova != confirmar) erro = "A confirmação não confere com a nova senha.";
        if (erro != null)
        {
            ModelState.AddModelError("", erro);
            return View(model);
        }
        var res = await _users.ChangePasswordAsync(user, model.Senha, nova);
        if (!res.Succeeded)
        {
            var msg = res.Errors.Any(e => e.Code == "PasswordMismatch") ? "Senha atual incorreta." : string.Join(" ", res.Errors.Select(e => e.Description));
            ModelState.AddModelError("", msg);
            return View(model);
        }
        user.DeveTrocarSenha = false;
        await _users.UpdateAsync(user);
        await _signIn.RefreshSignInAsync(user);
        if (EmpresaId.HasValue) await _audit.RegistrarAsync("AlterarSenha", "Conta", user.Id.ToString(), "Senha alterada pelo próprio usuário.", empresaId: EmpresaId);
        TempData["Sucesso"] = "Senha alterada com sucesso.";
        return Redirect("/");
    }

    [HttpGet("/conta/ativar-2fa")]
    [Authorize]
    public async Task<IActionResult> Ativar2FA()
    {
        var user = await _users.GetUserAsync(User);
        if (user == null) return Redirect("/entrar");
        if (user.TwoFactorEnabled)
        {
            TempData["Sucesso"] = "Autenticação em dois fatores já está ativada.";
            return Redirect("/conta");
        }
        await Preparar2FAAsync(user);
        ViewBag.PageTitle = "Ativar autenticação em dois fatores";
        ViewBag.PageSub = "Escaneie o QR Code com um aplicativo autenticador ou informe a chave manualmente.";
        ViewBag.ActiveNav = "conta";
        return View(model: null);
    }

    [HttpPost("/conta/ativar-2fa")]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Ativar2FA(string codigo, string? returnUrl = null)
    {
        var user = await _users.GetUserAsync(User);
        if (user == null) return Redirect("/entrar");
        var limpo = (codigo ?? "").Replace(" ", "").Replace("-", "");
        var ok = await _users.VerifyTwoFactorTokenAsync(user, TokenOptions.DefaultAuthenticatorProvider, limpo);
        if (!ok)
        {
            await Preparar2FAAsync(user);
            ViewBag.PageTitle = "Ativar autenticação em dois fatores";
            ViewBag.PageSub = "Código inválido. Tente novamente.";
            ViewBag.ActiveNav = "conta";
            ViewBag.Erro2FA = "Código inválido. Confira o horário do dispositivo e tente novamente.";
            return View(model: null);
        }
        user.TwoFactorEnabled = true;
        await _users.UpdateAsync(user);
        await _signIn.RefreshSignInAsync(user);
        if (EmpresaId.HasValue) await _audit.RegistrarAsync("Ativar2FA", "Conta", user.Id.ToString(), "2FA ativado pelo usuário.", empresaId: EmpresaId);
        TempData["Sucesso"] = "Autenticação em dois fatores ativada.";
        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl)) return LocalRedirect(returnUrl);
        return Redirect("/");
    }

    [HttpPost("/conta/desativar-2fa")]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Desativar2FA(string? senhaAtual = null)
    {
        var user = await _users.GetUserAsync(User);
        if (user == null) return Redirect("/entrar");
        // BUG-092.6: reautenticação obrigatória para desativar o 2FA.
        if (string.IsNullOrWhiteSpace(senhaAtual) || !await _users.CheckPasswordAsync(user, senhaAtual))
        {
            TempData["Erro"] = "Informe a senha atual para desativar a autenticação em dois fatores.";
            return Redirect("/conta");
        }
        if (user.Requer2FA)
        {
            TempData["Erro"] = "A autenticação em dois fatores é obrigatória para administradores.";
            return Redirect("/conta");
        }
        user.TwoFactorEnabled = false;
        await _users.UpdateAsync(user);
        await _signIn.RefreshSignInAsync(user);
        if (EmpresaId.HasValue) await _audit.RegistrarAsync("Desativar2FA", "Conta", user.Id.ToString(), "2FA desativado pelo usuário.", empresaId: EmpresaId);
        TempData["Sucesso"] = "Autenticação em dois fatores desativada.";
        return Redirect("/conta");
    }

    private async Task Preparar2FAAsync(ApplicationUser user)
    {
        var key = await _users.GetAuthenticatorKeyAsync(user);
        if (string.IsNullOrEmpty(key))
        {
            await _users.ResetAuthenticatorKeyAsync(user);
            key = await _users.GetAuthenticatorKeyAsync(user);
        }
        var issuer = Uri.EscapeDataString("NewWebEpi");
        var conta = Uri.EscapeDataString(user.Email ?? user.UserName ?? "usuario");
        var uri = $"otpauth://totp/{issuer}:{conta}?secret={key}&issuer={issuer}&digits=6";
        using var gen = new QRCodeGenerator();
        using var data = gen.CreateQrCode(uri, QRCodeGenerator.ECCLevel.M);
        ViewBag.QrDataUri = "data:image/png;base64," + Convert.ToBase64String(new PngByteQRCode(data).GetGraphic(8));
        ViewBag.Secret = key;
        ViewBag.Email = user.Email;
    }

    [HttpGet("/esqueci-senha")]
    public IActionResult EsqueciSenha()
    {
        if (EmpresaId == null) return Redirect("/admin/entrar");
        return View();
    }

    [HttpPost("/esqueci-senha")]
    [EnableRateLimiting("login")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EsqueciSenha(string email)
    {
        if (EmpresaId == null) return Redirect("/admin/entrar");
        var empresaId = EmpresaId.Value;
        var emailNormalizado = (email ?? "").Trim().ToUpperInvariant();
        if (emailNormalizado.Length == 0)
        {
            ViewBag.Erro = "Informe seu e-mail.";
            return View();
        }
        var user = await _db.Users.FirstOrDefaultAsync(u => u.EmpresaId == empresaId && u.TipoEscopo == TipoEscopoUsuario.Empresa && u.NormalizedEmail == emailNormalizado && u.Ativo);
        if (user != null)
        {
            var token = await _tokens.CriarAsync(empresaId, user.Id, TipoTokenUsuario.Redefinicao, TimeSpan.FromHours(2));
            var link = $"{BaseUrl}/redefinir-senha?token={Uri.EscapeDataString(token)}&email={Uri.EscapeDataString(user.Email ?? email)}";
            try
            {
                await _email.EnviarAsync(new EmailMessage(user.Email ?? email, "Redefinição de senha — Gestão de EPI",
                    $"<p>Olá, {System.Net.WebUtility.HtmlEncode(user.NomeExibicao)}.</p><p>Recebemos uma solicitação para redefinir sua senha. Use o link abaixo (válido por 2 horas):</p><p><a href=\"{link}\">{link}</a></p><p>Se você não solicitou, ignore este e-mail.</p>", user.NomeExibicao));
            }
            catch (Exception ex)
            {
                // BUG-107: falha de envio logada (resposta ao usuário segue neutra anti-enumeração).
                _log.LogError(ex, "Falha ao enviar e-mail de redefinição para o usuário {UsuarioId} da empresa {EmpresaId}.", user.Id, empresaId);
            }
            await _audit.RegistrarAsync("SolicitarRedefinicao", "Conta", user.Id.ToString(), "Link de redefinição gerado.", empresaId: empresaId);
            if (ExporLinksDev) ViewBag.LinkDev = link;
        }
        ViewBag.Mensagem = "Se o e-mail informado estiver cadastrado, enviaremos as instruções para redefinir a senha.";
        return View();
    }

    [HttpGet("/redefinir-senha")]
    public IActionResult RedefinirSenha(string? token, string? email)
    {
        if (EmpresaId == null) return Redirect("/admin/entrar");
        ViewBag.Token = token ?? "";
        ViewBag.Email = email ?? "";
        return View();
    }

    [HttpPost("/redefinir-senha")]
    [EnableRateLimiting("login")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RedefinirSenha(string token, string email, string novaSenha, string confirmar)
    {
        if (EmpresaId == null) return Redirect("/admin/entrar");
        var empresaId = EmpresaId.Value;
        ViewBag.Token = token; ViewBag.Email = email;
        var registro = await _tokens.ValidarAsync(empresaId, token ?? "", TipoTokenUsuario.Redefinicao);
        if (registro == null)
        {
            ViewBag.Erro = "Link inválido ou expirado. Solicite uma nova redefinição de senha.";
            return View();
        }
        var erro = Regras.ValidarSenhaForte(novaSenha);
        if (erro == null && novaSenha != confirmar) erro = "A confirmação não confere com a nova senha.";
        if (erro != null) { ViewBag.Erro = erro; return View(); }
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == registro.UsuarioId && u.EmpresaId == empresaId);
        if (user == null) { ViewBag.Erro = "Usuário não encontrado."; return View(); }
        // BUG-140: token emitido enquanto a conta estava ativa não pode trocar a senha de conta inativa.
        if (!user.Ativo) { ViewBag.Erro = "Conta inativa. Procure o administrador do sistema."; return View(); }
        // BUG-103: consome o token ANTES do reset (UPDATE atômico) — duas requisições concorrentes
        // com o mesmo token não trocam a senha duas vezes; se o reset falhar depois, o usuário
        // solicita um novo link (comportamento seguro). Reset NÃO reativa conta desativada.
        if (!await _tokens.ConsumirAsync(empresaId, token ?? "", TipoTokenUsuario.Redefinicao))
        {
            ViewBag.Erro = "Link inválido ou expirado. Solicite uma nova redefinição de senha.";
            return View();
        }
        var resetToken = await _users.GeneratePasswordResetTokenAsync(user);
        var res = await _users.ResetPasswordAsync(user, resetToken, novaSenha);
        if (!res.Succeeded)
        {
            ViewBag.Erro = string.Join(" ", res.Errors.Select(e => e.Description));
            return View();
        }
        user.DeveTrocarSenha = false;
        await _users.UpdateAsync(user);
        await _audit.RegistrarAsync("RedefinirSenha", "Conta", user.Id.ToString(), "Senha redefinida por link.", empresaId: empresaId);
        TempData["Sucesso"] = "Senha redefinida com sucesso. Faça login.";
        return Redirect("/entrar");
    }

    [HttpGet("/convite")]
    public IActionResult Convite(string? token, string? email)
    {
        if (EmpresaId == null) return Redirect("/admin/entrar");
        ViewBag.Token = token ?? "";
        ViewBag.Email = email ?? "";
        return View("RedefinirSenha");
    }

    [HttpPost("/convite")]
    [EnableRateLimiting("login")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Convite(string token, string email, string novaSenha, string confirmar)
    {
        if (EmpresaId == null) return Redirect("/admin/entrar");
        var empresaId = EmpresaId.Value;
        ViewBag.Token = token; ViewBag.Email = email;
        var registro = await _tokens.ValidarAsync(empresaId, token ?? "", TipoTokenUsuario.Convite);
        if (registro == null)
        {
            ViewBag.Erro = "Convite inválido ou expirado. Solicite um novo convite ao administrador.";
            return View("RedefinirSenha");
        }
        var erro = Regras.ValidarSenhaForte(novaSenha);
        if (erro == null && novaSenha != confirmar) erro = "A confirmação não confere com a nova senha.";
        if (erro != null) { ViewBag.Erro = erro; return View("RedefinirSenha"); }
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == registro.UsuarioId && u.EmpresaId == empresaId);
        if (user == null) { ViewBag.Erro = "Usuário não encontrado."; return View("RedefinirSenha"); }
        // BUG-103: consumo atômico do convite ANTES do reset; ativação é intencional no convite (primeiro acesso).
        if (!await _tokens.ConsumirAsync(empresaId, token ?? "", TipoTokenUsuario.Convite))
        {
            ViewBag.Erro = "Convite inválido ou expirado. Solicite um novo convite ao administrador.";
            return View("RedefinirSenha");
        }
        var resetToken = await _users.GeneratePasswordResetTokenAsync(user);
        var res = await _users.ResetPasswordAsync(user, resetToken, novaSenha);
        if (!res.Succeeded) { ViewBag.Erro = string.Join(" ", res.Errors.Select(e => e.Description)); return View("RedefinirSenha"); }
        user.Ativo = true;
        user.EmailConfirmed = true;
        user.DeveTrocarSenha = false;
        await _users.UpdateAsync(user);
        await _audit.RegistrarAsync("AceitarConvite", "Conta", user.Id.ToString(), "Convite aceito e senha definida.", empresaId: empresaId);
        TempData["Sucesso"] = "Convite aceito. Sua senha foi definida; faça login.";
        return Redirect("/entrar");
    }
}
