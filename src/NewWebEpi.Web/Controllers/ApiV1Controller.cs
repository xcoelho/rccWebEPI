using System.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using NewWebEpi.Application;
using NewWebEpi.Domain;
using NewWebEpi.Infrastructure.Persistence;
using NewWebEpi.Infrastructure.Services;

namespace NewWebEpi.Web.Controllers;

/// <summary>API pública somente leitura /api/v1 com Bearer/X-Api-Key, allowlist de IP e paginação.</summary>
[AllowAnonymous]
[IgnoreAntiforgeryToken]
[EnableRateLimiting("api")]
[Route("api/v1")]
public class ApiV1Controller : Controller
{
    private readonly AppDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly IDateTimeProvider _dt;
    public ApiV1Controller(AppDbContext db, ITenantContext tenant, IDateTimeProvider dt) { _db = db; _tenant = tenant; _dt = dt; }

    private async Task<IActionResult?> AutenticarAsync()
    {
        if (_tenant.EmpresaId == null)
            return Unauthorized(new { error = "Acesse a API pelo subdomínio da empresa." });
        var chave = Request.Headers["X-Api-Key"].ToString();
        if (string.IsNullOrWhiteSpace(chave))
        {
            var auth = Request.Headers.Authorization.ToString();
            if (auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) chave = auth["Bearer ".Length..].Trim();
        }
        if (string.IsNullOrWhiteSpace(chave)) return Unauthorized(new { error = "Informe a chave de API (Authorization: Bearer ou X-Api-Key)." });
        var hash = HashUtil.Sha256Hex(chave);
        var registro = await _db.ApiChaves.AsNoTracking().FirstOrDefaultAsync(c => c.EmpresaId == _tenant.EmpresaId && c.ChaveHash == hash);
        if (registro == null || !registro.Ativo || registro.RevogadaEmUtc != null)
            return Unauthorized(new { error = "Chave de API inválida, revogada ou inativa." });
        if (registro.ExpiraEm.HasValue && registro.ExpiraEm.Value < _dt.UtcNow)
            return Unauthorized(new { error = "Chave de API expirada." });
        if (!string.IsNullOrWhiteSpace(registro.IpsPermitidos))
        {
            var ip = HttpContext.Connection.RemoteIpAddress;
            var permitido = false;
            if (ip != null)
            {
                foreach (var item in registro.IpsPermitidos.Split(new[] { ',', ';', '\n', ' ' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    if (IpRules.Permitido(ip, item)) { permitido = true; break; }
            }
            if (!permitido) return StatusCode(403, new { error = "IP de origem não permitido para esta chave." });
        }
        // ExecuteUpdate não passa pelo interceptor de auditoria/SaveChanges: evita 1 AuditLog por request.
        var agora = _dt.UtcNow;
        await _db.ApiChaves.Where(c => c.Id == registro.Id)
            .ExecuteUpdateAsync(u => u.SetProperty(c => c.UltimoUsoEmUtc, agora));
        return null;
    }

    // BUG-075: teto em page (evita overflow de (p-1)*ps → 500); offset calculado em long nos endpoints.
    private (int Page, int PageSize) Paginacao(int page, int pageSize)
    {
        page = Math.Clamp(page, 1, 10000);
        pageSize = Math.Clamp(pageSize <= 0 ? 50 : pageSize, 1, 100);
        return (page, pageSize);
    }

    private static int SkipDe(int page, int pageSize) => (int)Math.Min(int.MaxValue, (long)(page - 1) * pageSize);

    [HttpGet("funcionarios")]
    public async Task<IActionResult> Funcionarios(int page = 1, int pageSize = 50, string? q = null)
    {
        if (await AutenticarAsync() is { } erro) return erro;
        var (p, ps) = Paginacao(page, pageSize);
        var query = _db.Funcionarios.AsNoTracking().Include(f => f.Setor).Include(f => f.Funcao).Include(f => f.Grupo).Where(f => f.EmpresaId == _tenant.EmpresaId!.Value).AsQueryable();
        if (!string.IsNullOrWhiteSpace(q)) query = query.Where(f => f.Nome.Contains(q) || f.Matricula.Contains(q));
        var total = await query.CountAsync();
        var itens = await query.OrderBy(f => f.Nome).Skip(SkipDe(p, ps)).Take(ps).Select(f => new
        {
            id = f.Id, nome = f.Nome, matricula = f.Matricula, email = f.Email, situacao = f.Situacao.ToString(),
            setor = f.Setor != null ? f.Setor.Nome : null, funcao = f.Funcao != null ? f.Funcao.Nome : null,
            grupo = f.Grupo != null ? f.Grupo.Nome : null, admissao = f.DataAdmissao
        }).ToListAsync();
        return Ok(new { page = p, pageSize = ps, total, items = itens });
    }

    [HttpGet("produtos")]
    public async Task<IActionResult> Produtos(int page = 1, int pageSize = 50, string? q = null)
    {
        if (await AutenticarAsync() is { } erro) return erro;
        var (p, ps) = Paginacao(page, pageSize);
        var query = _db.Produtos.AsNoTracking().Include(x => x.Tamanhos).Include(x => x.Certificados).Where(x => x.EmpresaId == _tenant.EmpresaId!.Value).AsQueryable();
        if (!string.IsNullOrWhiteSpace(q)) query = query.Where(x => x.Nome.Contains(q));
        var total = await query.CountAsync();
        var itens = await query.OrderBy(x => x.Nome).Skip(SkipDe(p, ps)).Take(ps).Select(x => new
        {
            id = x.Id, nome = x.Nome, tempoMaximoUsoDias = x.TempoMaximoUsoDias, permiteDevolucao = x.PermiteDevolucao,
            estoqueMinimo = x.EstoqueMinimo, ativo = x.Ativo,
            tamanhos = x.Tamanhos.Select(t => new { id = t.Id, nome = t.Nome, codigo = t.Codigo }),
            certificados = x.Certificados.Select(c => new { id = c.Id, nome = c.Nome, numero = c.Numero, validade = c.DataValidade })
        }).ToListAsync();
        return Ok(new { page = p, pageSize = ps, total, items = itens });
    }

    [HttpGet("estoque")]
    public async Task<IActionResult> Estoque(int page = 1, int pageSize = 50, Guid? armazemId = null, Guid? produtoId = null)
    {
        if (await AutenticarAsync() is { } erro) return erro;
        var (p, ps) = Paginacao(page, pageSize);
        var query = _db.SaldosEstoque.AsNoTracking().Include(s => s.Armazem).Include(s => s.Produto).Include(s => s.Tamanho).Where(s => s.EmpresaId == _tenant.EmpresaId!.Value).AsQueryable();
        if (armazemId.HasValue) query = query.Where(s => s.ArmazemId == armazemId);
        if (produtoId.HasValue) query = query.Where(s => s.ProdutoId == produtoId);
        var total = await query.CountAsync();
        var itens = await query.OrderBy(s => s.Produto!.Nome).ThenBy(s => s.Tamanho!.Nome).Skip(SkipDe(p, ps)).Take(ps).Select(s => new
        {
            id = s.Id, armazemId = s.ArmazemId, armazem = s.Armazem!.Nome, produtoId = s.ProdutoId, produto = s.Produto!.Nome,
            tamanhoId = s.TamanhoId, tamanho = s.Tamanho!.Nome, certificadoId = s.CertificadoId, quantidade = s.Quantidade
        }).ToListAsync();
        return Ok(new { page = p, pageSize = ps, total, items = itens });
    }

    [HttpGet("retiradas")]
    public async Task<IActionResult> Retiradas(int page = 1, int pageSize = 50, DateTimeOffset? inicio = null, DateTimeOffset? fim = null)
    {
        if (await AutenticarAsync() is { } erro) return erro;
        var (p, ps) = Paginacao(page, pageSize);
        var query = _db.Retiradas.AsNoTracking().Include(r => r.Funcionario).Include(r => r.Armazem).Include(r => r.Itens).ThenInclude(i => i.Produto).Include(r => r.Itens).ThenInclude(i => i.Tamanho).Where(r => r.EmpresaId == _tenant.EmpresaId!.Value).AsQueryable();
        if (inicio.HasValue) query = query.Where(r => r.DataEntrega >= inicio);
        if (fim.HasValue) query = query.Where(r => r.DataEntrega <= fim);
        var total = await query.CountAsync();
        var itens = await query.OrderByDescending(r => r.DataEntrega).Skip(SkipDe(p, ps)).Take(ps).Select(r => new
        {
            id = r.Id, funcionario = r.Funcionario != null ? r.Funcionario.Nome : null, matricula = r.Funcionario != null ? r.Funcionario.Matricula : null,
            pontoEntrega = r.Armazem != null ? r.Armazem.Nome : null, status = r.Status.ToString(), tipoEntrega = r.TipoEntrega,
            origem = r.Origem.ToString(), dataEntrega = r.DataEntrega,
            itens = r.Itens.Select(i => new { produto = i.Produto != null ? i.Produto.Nome : null, tamanhoId = i.TamanhoId, tamanho = i.Tamanho != null ? i.Tamanho.Nome : null, quantidade = i.Quantidade, totalUnidades = i.TotalUnidades })
        }).ToListAsync();
        return Ok(new { page = p, pageSize = ps, total, items = itens });
    }

    [HttpGet("devolucoes")]
    public async Task<IActionResult> Devolucoes(int page = 1, int pageSize = 50)
    {
        if (await AutenticarAsync() is { } erro) return erro;
        var (p, ps) = Paginacao(page, pageSize);
        var query = _db.Devolucoes.AsNoTracking().Include(d => d.Funcionario).Include(d => d.Armazem).Include(d => d.Itens).ThenInclude(i => i.Produto).Where(d => d.EmpresaId == _tenant.EmpresaId!.Value);
        var total = await query.CountAsync();
        var itens = await query.OrderByDescending(d => d.DataHora).Skip(SkipDe(p, ps)).Take(ps).Select(d => new
        {
            id = d.Id, funcionario = d.Funcionario != null ? d.Funcionario.Nome : null, pontoDevolucao = d.Armazem != null ? d.Armazem.Nome : null,
            dataHora = d.DataHora, status = d.Status.ToString(),
            itens = d.Itens.Select(i => new { produto = i.Produto != null ? i.Produto.Nome : null, quantidade = i.Quantidade })
        }).ToListAsync();
        return Ok(new { page = p, pageSize = ps, total, items = itens });
    }

    [HttpGet("trocas")]
    public async Task<IActionResult> Trocas(int page = 1, int pageSize = 50)
    {
        if (await AutenticarAsync() is { } erro) return erro;
        var (p, ps) = Paginacao(page, pageSize);
        var query = _db.Trocas.AsNoTracking().Include(t => t.Funcionario).Include(t => t.Armazem).Include(t => t.Itens).ThenInclude(i => i.ProdutoDevolvido).Include(t => t.Itens).ThenInclude(i => i.ProdutoNovo).Where(t => t.EmpresaId == _tenant.EmpresaId!.Value);
        var total = await query.CountAsync();
        var itens = await query.OrderByDescending(t => t.DataHora).Skip(SkipDe(p, ps)).Take(ps).Select(t => new
        {
            id = t.Id, funcionario = t.Funcionario != null ? t.Funcionario.Nome : null, pontoTroca = t.Armazem != null ? t.Armazem.Nome : null,
            dataHora = t.DataHora, status = t.Status.ToString(),
            itens = t.Itens.Select(i => new { produtoDevolvido = i.ProdutoDevolvido != null ? i.ProdutoDevolvido.Nome : null, produtoNovo = i.ProdutoNovo != null ? i.ProdutoNovo.Nome : null, quantidade = i.Quantidade })
        }).ToListAsync();
        return Ok(new { page = p, pageSize = ps, total, items = itens });
    }

    [HttpGet("treinamentos/registros")]
    public async Task<IActionResult> RegistrosTreinamento(int page = 1, int pageSize = 50)
    {
        if (await AutenticarAsync() is { } erro) return erro;
        var (p, ps) = Paginacao(page, pageSize);
        var query = _db.TreinamentoRegistros.AsNoTracking().Include(r => r.Treinamento).Include(r => r.Funcionario).Where(r => r.EmpresaId == _tenant.EmpresaId!.Value);
        var total = await query.CountAsync();
        var itens = await query.OrderByDescending(r => r.DataHora).Skip(SkipDe(p, ps)).Take(ps).Select(r => new
        {
            id = r.Id, treinamento = r.Treinamento != null ? r.Treinamento.Nome : null, funcionario = r.Funcionario != null ? r.Funcionario.Nome : null,
            status = r.Status.ToString(), origem = r.Origem.ToString(), dataHora = r.DataHora, duracaoSegundos = r.DuracaoSegundos
        }).ToListAsync();
        return Ok(new { page = p, pageSize = ps, total, items = itens });
    }
}
