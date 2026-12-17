using Hangfire.Dashboard;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using NewWebEpi.Application;

namespace NewWebEpi.Web.Infrastructure;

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
