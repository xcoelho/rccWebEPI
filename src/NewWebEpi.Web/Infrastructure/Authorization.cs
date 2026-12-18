using Hangfire.Dashboard;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using NewWebEpi.Application;
using NewWebEpi.Domain;

namespace NewWebEpi.Web.Infrastructure;

/// <summary>Valida o cookie do tablet pareado contra PontoEntrega.TokenHash e injeta o posto na requisição.</summary>
public sealed class PontoEntregaDeviceFilter : IAsyncActionFilter
{
    public const string CookieName = "epi_ponto_entrega";
    private readonly ITenantContext _tenant;
    private readonly IBiometriaService _biometria;

    public PontoEntregaDeviceFilter(ITenantContext tenant, IBiometriaService biometria)
    { _tenant = tenant; _biometria = biometria; }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var http = context.HttpContext;
        if (context.ActionDescriptor.EndpointMetadata.OfType<AllowAnonymousAttribute>().Any()
            || (context.ActionDescriptor is Microsoft.AspNetCore.Mvc.Controllers.ControllerActionDescriptor cad
                && cad.ControllerName == "PontoEntrega" && cad.ActionName == "Parear"))
        {
            await next();
            return;
        }

        var token = http.Request.Cookies[CookieName];
        PontoEntrega? ponto = null;
        if (!string.IsNullOrWhiteSpace(token) && _tenant.EmpresaId.HasValue)
            ponto = await _biometria.ValidarTokenDispositivoAsync(token!, http.RequestAborted);

        if (ponto == null)
        {
            var aceitaJson = (http.Request.Headers.Accept.ToString() ?? "").Contains("application/json", StringComparison.OrdinalIgnoreCase)
                || string.Equals(http.Request.Headers["X-Requested-With"].ToString(), "fetch", StringComparison.OrdinalIgnoreCase)
                || (http.Request.Path.Value ?? "").EndsWith("/facial", StringComparison.OrdinalIgnoreCase);
            if (aceitaJson)
            {
                http.Response.StatusCode = StatusCodes.Status401Unauthorized;
                await http.Response.WriteAsJsonAsync(new
                {
                    ok = false,
                    erro = "posto_nao_pareado",
                    mensagem = "Este tablet não está pareado ou o ponto de entrega foi revogado."
                });
                context.Result = new EmptyResult();
            }
            else
            {
                context.Result = new RedirectResult("/entrega/parear");
            }
            return;
        }

        http.Items["PontoEntrega"] = ponto;
        http.Items["PontoEntregaId"] = ponto.Id;
        await next();
    }
}

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class AdminRcAuthorizeAttribute : Attribute, IAsyncAuthorizationFilter
{
    public Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var http = context.HttpContext;
        var user = http.RequestServices.GetRequiredService<ICurrentUser>();
        var isAdminHost = http.Items.TryGetValue("IsAdminHost", out var v) && v is true;
        if (user.IsAuthenticated && user.IsAdminRC && (isAdminHost || http.Request.Path.StartsWithSegments("/hangfire")))
            return Task.CompletedTask;
        context.Result = new RedirectResult("/admin/entrar");
        return Task.CompletedTask;
    }
}

public sealed class AdminRcDashboardAuthFilter : IDashboardAuthorizationFilter
{
    public bool Authorize(DashboardContext context)
    {
        var http = context.GetHttpContext();
        var user = http.RequestServices.GetRequiredService<ICurrentUser>();
        return user.IsAuthenticated && user.IsAdminRC;
    }
}
