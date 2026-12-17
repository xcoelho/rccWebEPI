using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NewWebEpi.Application;
using NewWebEpi.Domain;
using NewWebEpi.Infrastructure.Persistence;
using NewWebEpi.Web.Models;
using NewWebEpi.Web.Services;

namespace NewWebEpi.Web.Controllers;

public class HomeController : BaseController
{
    private readonly IWebHostEnvironment _env;
    public HomeController(AppDbContext db, ITenantContext tenant, ICurrentUser user, IDateTimeProvider dt,
        IAuditService audit, PermissionService perm, IConfiguration cfg, IWebHostEnvironment env)
        : base(db, tenant, user, dt, audit, perm, cfg)
    { _env = env; }

    public async Task<IActionResult> Index()
    {
        Pagina("Dashboard", "Visão geral de retiradas, estoque e operação", "dashboard");
        var empresaId = EmpresaId;
        var setores = Tenant.SetoresPermitidos;
        var hoje = Dt.Hoje;
        var inicioHoje = InicioDiaUtc(hoje);
        var inicioSemana = InicioDiaUtc(hoje.AddDays(-(((int)hoje.DayOfWeek + 6) % 7)));
        var inicioMes = InicioDiaUtc(new DateOnly(hoje.Year, hoje.Month, 1));

        var retiradas = Db.Retiradas.AsNoTracking().Where(r => r.EmpresaId == empresaId);
        if (setores != null)
        {
            var ids = setores.ToList();
            retiradas = retiradas.Where(r => r.Funcionario!.SetorId != null && ids.Contains(r.Funcionario.SetorId.Value));
        }

        var vm = new DashboardVm
        {
            RetiradasHoje = await retiradas.CountAsync(r => r.Status == StatusRetirada.Entregue && r.DataEntrega >= inicioHoje),
            RetiradasSemana = await retiradas.CountAsync(r => r.Status == StatusRetirada.Entregue && r.DataEntrega >= inicioSemana),
            RetiradasMes = await retiradas.CountAsync(r => r.Status == StatusRetirada.Entregue && r.DataEntrega >= inicioMes),
            Sucesso = await retiradas.CountAsync(r => r.Status == StatusRetirada.Entregue),
            Falha = await retiradas.CountAsync(r => r.Status == StatusRetirada.Cancelada),
            Maquinas = await Db.Maquinas.CountAsync(m => m.EmpresaId == empresaId),
            Produtos = await Db.Produtos.CountAsync(p => p.EmpresaId == empresaId),
        };
        var funcs = Db.Funcionarios.Where(f => f.EmpresaId == empresaId && f.Situacao == SituacaoFuncionario.Ativo);
        if (setores != null) { var ids = setores.ToList(); funcs = funcs.Where(f => f.SetorId != null && ids.Contains(f.SetorId.Value)); }
        vm.Funcionarios = await funcs.CountAsync();

        // Retiradas por dia (últimos 10 dias).
        var inicioGrafico = InicioDiaUtc(hoje.AddDays(-9));
        var datas = await retiradas.Where(r => r.Status == StatusRetirada.Entregue && r.DataEntrega >= inicioGrafico)
            .Select(r => r.DataEntrega).ToListAsync();
        var porDia = datas.GroupBy(d => DataDe(d)).ToDictionary(g => g.Key, g => g.Count());
        for (var i = 9; i >= 0; i--)
        {
            var dia = hoje.AddDays(-i);
            vm.Dias.Add(dia.ToString("dd/MM"));
            vm.RetiradasPorDia.Add(porDia.GetValueOrDefault(dia, 0));
        }

        // Produtos mais retirados (top 5).
        var porProduto = await (from r in retiradas
                                join it in Db.RetiradaItens on r.Id equals it.RetiradaId
                                where r.Status == StatusRetirada.Entregue
                                group it by it.ProdutoId into g
                                orderby g.Sum(x => x.Quantidade) descending
                                select new { ProdutoId = g.Key, Total = g.Sum(x => x.Quantidade) }).Take(5).ToListAsync();
        var prodIds = porProduto.Select(p => p.ProdutoId).ToList();
        var nomesProdutos = await Db.Produtos.IgnoreQueryFilters().Where(p => prodIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Nome);
        foreach (var p in porProduto)
        {
            vm.TopProdutos.Add(nomesProdutos.GetValueOrDefault(p.ProdutoId, "Produto"));
            vm.TopQuantidades.Add(p.Total);
        }

        return View(vm);
    }

    [AllowAnonymous]
    public IActionResult Styleguide()
    {
        if (!_env.IsDevelopment() && !_env.IsEnvironment("Test")) return NotFound();
        Pagina("Guia de estilos", "Componentes do design system (somente Development/Test)", "styleguide");
        return View();
    }
}
