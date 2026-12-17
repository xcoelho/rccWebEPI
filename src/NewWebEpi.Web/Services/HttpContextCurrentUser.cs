using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using NewWebEpi.Application;
using NewWebEpi.Infrastructure.Identity;

namespace NewWebEpi.Web.Services;

public sealed class HttpContextCurrentUser : ICurrentUser
{
    private readonly IHttpContextAccessor _http;
    public HttpContextCurrentUser(IHttpContextAccessor http) => _http = http;
    private ClaimsPrincipal? Principal => _http.HttpContext?.User;

    public Guid? Id
    {
        get
        {
            var v = Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
            return Guid.TryParse(v, out var g) ? g : null;
        }
    }
    public string? Nome => Principal?.FindFirstValue("nome") ?? Principal?.Identity?.Name;
    public string? Email => Principal?.FindFirstValue(ClaimTypes.Email) ?? Principal?.FindFirstValue("email");
    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated == true;
    public bool IsAdminRC => string.Equals(Principal?.FindFirstValue("escopo"), "AdminRC", StringComparison.OrdinalIgnoreCase);
    public Guid? FuncionarioId => Guid.TryParse(Principal?.FindFirstValue("funcionario_id"), out var g) ? g : null;
    public Guid? NivelAcessoId => Guid.TryParse(Principal?.FindFirstValue("nivel_id"), out var g) ? g : null;
    public string? Ip => _http.HttpContext?.Connection.RemoteIpAddress?.ToString();
    public string? UserAgent
    {
        get
        {
            var ua = _http.HttpContext?.Request.Headers.UserAgent.ToString();
            if (string.IsNullOrEmpty(ua)) return null;
            return ua.Length > 250 ? ua[..250] : ua;
        }
    }
}

public sealed class AppClaimsPrincipalFactory : UserClaimsPrincipalFactory<ApplicationUser, IdentityRole<Guid>>
{
    public AppClaimsPrincipalFactory(UserManager<ApplicationUser> userManager, RoleManager<IdentityRole<Guid>> roleManager, IOptions<IdentityOptions> options)
        : base(userManager, roleManager, options) { }

    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(ApplicationUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);
        identity.AddClaim(new Claim("nome", user.NomeExibicao ?? user.Email ?? "Usuário"));
        identity.AddClaim(new Claim("escopo", user.TipoEscopo.ToString()));
        if (user.FuncionarioId.HasValue) identity.AddClaim(new Claim("funcionario_id", user.FuncionarioId.Value.ToString()));
        if (user.NivelAcessoId.HasValue) identity.AddClaim(new Claim("nivel_id", user.NivelAcessoId.Value.ToString()));
        return identity;
    }
}
