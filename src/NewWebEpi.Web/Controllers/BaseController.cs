using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NewWebEpi.Application;
using NewWebEpi.Domain;
using NewWebEpi.Infrastructure.Persistence;
using NewWebEpi.Web.Services;

namespace NewWebEpi.Web.Controllers;

[Authorize]
public abstract class BaseController : Controller
{
    protected readonly AppDbContext Db;
    protected readonly ITenantContext Tenant;
    protected readonly ICurrentUser UserAtual;
    protected readonly IDateTimeProvider Dt;
    protected readonly IAuditService Audit;
    protected readonly PermissionService Perm;
    protected readonly IConfiguration Cfg;

    protected BaseController(AppDbContext db, ITenantContext tenant, ICurrentUser user, IDateTimeProvider dt, IAuditService audit, PermissionService perm, IConfiguration cfg)
    { Db = db; Tenant = tenant; UserAtual = user; Dt = dt; Audit = audit; Perm = perm; Cfg = cfg; }

    protected Guid EmpresaId => Tenant.EmpresaId ?? Guid.Empty;
    protected bool RestricaoSetoresAtiva => Tenant.SetoresPermitidos is not null;
    protected bool SetorPermitido(Guid? setorId) =>
        Tenant.SetoresPermitidos is not { } permitidos || (setorId.HasValue && permitidos.Contains(setorId.Value));
    protected async Task<bool> FuncionarioNoEscopoAsync(Guid funcionarioId, CancellationToken ct = default)
    {
        if (!RestricaoSetoresAtiva) return true;
        var setorId = await Db.Funcionarios.Where(f => f.Id == funcionarioId).Select(f => (Guid?)f.SetorId).FirstOrDefaultAsync(ct);
        return SetorPermitido(setorId);
    }
    protected string BaseUrl => $"{Request.Scheme}://{Request.Host}";
    protected bool ExporLinksDev => Cfg.GetValue("Email:ExposeDevLinks", false);

    protected void Pagina(string titulo, string subtitulo, string nav)
    {
        ViewBag.PageTitle = titulo;
        ViewBag.PageSub = subtitulo;
        ViewBag.ActiveNav = nav;
    }

    protected void Ok(string mensagem) => TempData["Sucesso"] = mensagem;
    protected void Erro(string mensagem) => TempData["Erro"] = mensagem;

    protected IActionResult Negar()
    {
        Response.StatusCode = 403;
        ViewBag.PageTitle = "Acesso negado";
        ViewBag.PageSub = "Você não tem permissão para acessar esta área.";
        ViewBag.ActiveNav = "";
        return View("~/Views/Shared/AcessoNegado.cshtml");
    }

    protected async Task<bool> PodeVer(string entidade) => await Perm.PodeVerAsync(entidade);
    protected async Task<bool> PodeEditar(string entidade) => await Perm.PodeEditarAsync(entidade);

    protected async Task<GuiaNegocio> ObterGuiaAsync()
    {
        var regras = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.FirstOrDefaultAsync(Db.RegrasNegocio, r => r.EmpresaId == EmpresaId)
                     ?? new RegraNegocio { EmpresaId = EmpresaId };
        return new GuiaNegocio(regras);
    }

    protected static string DataLocal(DateTimeOffset utc, TimeZoneInfo tz) =>
        TimeZoneInfo.ConvertTime(utc, tz).ToString("dd/MM/yyyy HH:mm");
    protected string DataLocal(DateTimeOffset utc) => DataLocal(utc, Dt.TimeZone);
    protected DateOnly DataDe(DateTimeOffset utc) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utc, Dt.TimeZone).DateTime);
    protected DateTimeOffset InicioDiaUtc(DateOnly d)
    {
        var local = d.ToDateTime(TimeOnly.MinValue);
        var offset = Dt.TimeZone.GetUtcOffset(local);
        return new DateTimeOffset(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), offset).ToUniversalTime();
    }

    public sealed record GuiaNegocio(RegraNegocio Regras);
}
