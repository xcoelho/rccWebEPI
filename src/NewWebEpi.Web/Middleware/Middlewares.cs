using System.Net;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using NewWebEpi.Application;
using NewWebEpi.Domain;
using NewWebEpi.Infrastructure.Identity;
using NewWebEpi.Infrastructure.Persistence;

namespace NewWebEpi.Web.Middleware;

/// <summary>Resolve o tenant pelo subdomínio ({slug}.{dominio_base}) e aplica bloqueios de sessão/empresa.</summary>
public sealed class TenantResolutionMiddleware
{
    private readonly RequestDelegate _next;
    private readonly IConfiguration _cfg;
    private readonly ILogger<TenantResolutionMiddleware> _log;
    public TenantResolutionMiddleware(RequestDelegate next, IConfiguration cfg, ILogger<TenantResolutionMiddleware> log)
    { _next = next; _cfg = cfg; _log = log; }

    public async Task InvokeAsync(HttpContext ctx, AppDbContext db, ITenantContext tenant, SignInManager<ApplicationUser> signIn)
    {
        var path = ctx.Request.Path.Value ?? "/";
        // Recursos estáticos/PWA ficam fora dos bloqueios de sessão (senão manifest/service worker somem
        // para quem está com senha provisória ou 2FA pendente).
        if (path.StartsWith("/health") || path.StartsWith("/internal/caddy") || path.StartsWith("/css") || path.StartsWith("/js") || path.StartsWith("/lib")
            || path.StartsWith("/favicon") || path.StartsWith("/img") || path.StartsWith("/sw.js") || path.StartsWith("/manifest.webmanifest"))
        {
            await _next(ctx);
            return;
        }

        var host = (ctx.Request.Host.Host ?? "").TrimEnd('.').ToLowerInvariant();
        var baseDomain = (_cfg["Tenant:BaseDomain"] ?? "localhost").ToLowerInvariant();
        var adminHosts = new HashSet<string> { baseDomain, "www." + baseDomain, "admin." + baseDomain, "127.0.0.1", "admin.localhost" };

        var isAdminHost = adminHosts.Contains(host);
        string? slug = null;
        if (!isAdminHost)
        {
            if (host.EndsWith("." + baseDomain, StringComparison.Ordinal))
            {
                var prefix = host[..^(baseDomain.Length + 1)];
                if (prefix == "admin") isAdminHost = true;
                else if (!prefix.Contains('.')) slug = prefix;
            }
        }

        if (!isAdminHost && slug == null)
        {
            await EscreverPaginaAsync(ctx, 404, "Host não reconhecido", "Este endereço não corresponde a nenhuma empresa cadastrada.");
            return;
        }

        // BUG-086: host AdminRC/seed/jobs usa bypass explícito (fail-closed p/ tenant sem contexto).
        if (isAdminHost) tenant.DefinirBypass(true);

        Empresa? empresa = null;
        if (slug != null)
        {
            empresa = await db.Empresas.AsNoTracking().FirstOrDefaultAsync(e => e.Slug == slug);
            if (empresa == null)
            {
                await EscreverPaginaAsync(ctx, 404, "Empresa não encontrada", "Não existe empresa cadastrada para este endereço. Verifique o link ou fale com o administrador.");
                return;
            }
            if (!empresa.Ativo)
            {
                await EscreverPaginaAsync(ctx, 403, "Empresa desativada", "O acesso desta empresa está temporariamente desativado. Fale com o administrador do sistema.");
                return;
            }
            tenant.DefinirEmpresa(empresa.Id, empresa.Slug, empresa.NomeFantasia, empresa.LogoStorageKey);
            ctx.Items["Empresa"] = empresa;
        }
        ctx.Items["IsAdminHost"] = isAdminHost;

        if (isAdminHost && path == "/")
        {
            ctx.Response.Redirect("/admin");
            return;
        }

        if (ctx.User.Identity?.IsAuthenticated == true)
        {
            var userIdClaim = ctx.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
            if (Guid.TryParse(userIdClaim, out var userId))
            {
                var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
                var invalido = user == null || !user.Ativo;
                if (!invalido && slug != null && empresa != null)
                    invalido = user!.TipoEscopo != TipoEscopoUsuario.Empresa || user.EmpresaId != empresa.Id;
                if (!invalido && isAdminHost)
                    invalido = user!.TipoEscopo != TipoEscopoUsuario.AdminRC;

                if (invalido)
                {
                    await signIn.SignOutAsync();
                    ctx.Response.Redirect(isAdminHost ? "/admin/entrar" : "/entrar");
                    return;
                }

                if (user != null)
                {
                    if (slug != null && empresa != null && user.NivelAcessoId.HasValue)
                    {
                        var nivel = await db.NiveisAcesso.AsNoTracking().Include(n => n.Setores)
                            .FirstOrDefaultAsync(n => n.Id == user.NivelAcessoId.Value && n.EmpresaId == empresa.Id);
                        if (nivel != null && !nivel.TodosSetores)
                            tenant.DefinirSetoresPermitidos(nivel.Setores.Select(s => s.SetorId).ToList());
                    }
                    // BUG-132: os bloqueios de sessão valem também para o AdminRC (host admin), não só para tenants.
                    bool Pular(string p) => path.StartsWith(p, StringComparison.OrdinalIgnoreCase);
                    var pular = Pular("/conta") || Pular("/sair") || Pular("/fichas/verificar")
                        || Pular("/entrar") || Pular("/admin/entrar") || Pular("/admin/sair");
                    if (!pular && user.DeveTrocarSenha)
                    {
                        ctx.Response.Redirect("/conta/trocar-senha");
                        return;
                    }
                    if (!pular && user.Requer2FA && !user.TwoFactorEnabled)
                    {
                        ctx.Response.Redirect("/conta/ativar-2fa");
                        return;
                    }
                }
            }
        }

        await _next(ctx);
    }

    public static async Task EscreverPaginaAsync(HttpContext ctx, int status, string titulo, string mensagem)
    {
        ctx.Response.StatusCode = status;
        ctx.Response.ContentType = "text/html; charset=utf-8";
        var html = $$"""
        <!DOCTYPE html><html lang="pt-BR"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
        <title>{{WebUtility.HtmlEncode(titulo)}} · Gestão de EPI</title>
        <link rel="stylesheet" href="/css/app.css"></head>
        <body class="status-page"><main class="status-card">
        <svg class="logo-shield" viewBox="0 0 24 24" aria-hidden="true"><path d="M12 2.4 4.6 5.1v6.2c0 4.6 3 8.2 7.4 10.1 4.4-1.9 7.4-5.5 7.4-10.1V5.1L12 2.4Z" fill="rgba(141,255,77,.12)" stroke="#8dff4d" stroke-width="1.5"/><path d="m8.6 12.1 2.2 2.2 4.6-4.7" fill="none" stroke="#8dff4d" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"/></svg>
        <span class="status-code">{{status}}</span><h1>{{WebUtility.HtmlEncode(titulo)}}</h1><p>{{WebUtility.HtmlEncode(mensagem)}}</p>
        <a class="btn primary" href="/">Voltar</a></main></body></html>
        """;
        await ctx.Response.WriteAsync(html, Encoding.UTF8);
    }
}

public sealed class SecurityHeadersMiddleware
{
    private readonly RequestDelegate _next;
    private readonly IWebHostEnvironment _env;
    public SecurityHeadersMiddleware(RequestDelegate next, IWebHostEnvironment env) { _next = next; _env = env; }

    public async Task InvokeAsync(HttpContext ctx)
    {
        ctx.Response.OnStarting(() =>
        {
            var h = ctx.Response.Headers;
            h["X-Content-Type-Options"] = "nosniff";
            h["X-Frame-Options"] = "DENY";
            h["Referrer-Policy"] = "strict-origin-when-cross-origin";
            h["Permissions-Policy"] = "camera=(self), microphone=(), geolocation=()";
            h["Content-Security-Policy"] = "default-src 'self'; script-src 'self' 'unsafe-inline'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; media-src 'self' blob:; font-src 'self' data:; connect-src 'self'; worker-src 'self'; manifest-src 'self'; frame-ancestors 'none'; base-uri 'self'; form-action 'self'";
            if (!_env.IsDevelopment() && ctx.Request.IsHttps)
                h["Strict-Transport-Security"] = "max-age=31536000; includeSubDomains";
            if (ctx.Request.Path.StartsWithSegments("/hangfire")) h["X-Frame-Options"] = "SAMEORIGIN";
            return Task.CompletedTask;
        });
        await _next(ctx);
    }
}

public sealed class ExceptionHandlingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _log;
    public ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> log) { _next = next; _log = log; }

    public async Task InvokeAsync(HttpContext ctx)
    {
        try { await _next(ctx); }
        catch (Exception ex)
        {
            _log.LogError(ex, "Erro não tratado em {Path}", ctx.Request.Path);
            if (ctx.Response.HasStarted) throw;
            ctx.Response.Clear();
            if (ctx.Request.Path.StartsWithSegments("/api"))
            {
                ctx.Response.StatusCode = 500;
                ctx.Response.ContentType = "application/problem+json";
                await ctx.Response.WriteAsJsonAsync(new { type = "about:blank", title = "Erro interno", status = 500, detail = "Não foi possível processar a solicitação." });
            }
            else
            {
                await TenantResolutionMiddleware.EscreverPaginaAsync(ctx, 500, "Erro interno", "Ocorreu um erro inesperado. Tente novamente ou contate o administrador.");
            }
        }
    }
}
