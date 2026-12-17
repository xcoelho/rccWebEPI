using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using NewWebEpi.Application;
using NewWebEpi.Infrastructure.Services;
using NewWebEpi.Web.Middleware;

namespace NewWebEpi.Web.Controllers;

[AllowAnonymous]
public class ErroController : Controller
{
    [Route("erro/{code:int}")]
    public async Task<IActionResult> Index(int code)
    {
        Response.StatusCode = code;
        var (titulo, msg) = code switch
        {
            404 => ("Página não encontrada", "O endereço solicitado não existe ou foi movido."),
            403 => ("Acesso negado", "Você não tem permissão para acessar este recurso."),
            429 => ("Muitas tentativas", "Aguarde um momento e tente novamente."),
            _ => ("Erro interno", "Ocorreu um erro inesperado. Tente novamente.")
        };
        await TenantResolutionMiddleware.EscreverPaginaAsync(HttpContext, code, titulo, msg);
        return new EmptyResult();
    }

    [Route("acesso-negado")]
    public async Task<IActionResult> AcessoNegado()
    {
        await TenantResolutionMiddleware.EscreverPaginaAsync(HttpContext, 403, "Acesso negado", "Você não tem permissão para acessar este recurso.");
        return new EmptyResult();
    }
}

[AllowAnonymous]
[Route("arquivos")]
public class ArquivosController : Controller
{
    private readonly ITenantContext _tenant;
    private readonly IFileStorageService _storage;
    public ArquivosController(ITenantContext tenant, IFileStorageService storage) { _tenant = tenant; _storage = storage; }

    [HttpGet("logo")]
    public async Task<IActionResult> Logo(CancellationToken ct)
    {
        var key = _tenant.LogoStorageKey;
        if (string.IsNullOrWhiteSpace(key) || !await _storage.ExisteAsync(key, ct)) return NotFound();
        var bytes = await _storage.LerAsync(key, ct);
        var ext = Path.GetExtension(key).ToLowerInvariant();
        var tipo = ext == ".png" ? "image/png" : "image/jpeg";
        Response.Headers.CacheControl = "public,max-age=300";
        return File(bytes, tipo);
    }
}
