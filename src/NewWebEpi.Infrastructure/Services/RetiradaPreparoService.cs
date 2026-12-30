using Microsoft.EntityFrameworkCore;
using NewWebEpi.Application;
using NewWebEpi.Domain;
using NewWebEpi.Infrastructure.Persistence;

namespace NewWebEpi.Infrastructure.Services;

/// <summary>Preparação compartilhada entre a tela legada de retirada e o Ponto de Entrega.</summary>
public sealed class RetiradaPreparoService
{
    private readonly AppDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly IDateTimeProvider _dt;
    public RetiradaPreparoService(AppDbContext db, ITenantContext tenant, IDateTimeProvider dt)
    { _db = db; _tenant = tenant; _dt = dt; }

    public async Task<RetiradaPreparoResultado> PrepararAsync(Guid? funcionarioId, Guid? armazemId, CancellationToken ct = default)
    {
        var empresaId = _tenant.EmpresaId ?? Guid.Empty;
        var funcs = _db.Funcionarios.Include(f => f.Setor).Where(f => f.EmpresaId == empresaId && f.Situacao == SituacaoFuncionario.Ativo);
        if (_tenant.SetoresPermitidos is not null)
        {
            var ids = _tenant.SetoresPermitidos.ToList();
            funcs = funcs.Where(f => f.SetorId != null && ids.Contains(f.SetorId.Value));
        }
        // BUG-051 (D3): supervisores elegíveis (conta ativa da empresa com permissão de edição).
        // BUG-137: o mesmo critério da validação (BUG-105) — só quem tem ponto_entrega Editar.
        var supervisores = await (from u in _db.Users.AsNoTracking()
            where u.EmpresaId == empresaId && u.Ativo && u.TipoEscopo == TipoEscopoUsuario.Empresa
                && u.NivelAcessoId != null
                && _db.NiveisAcessoPermissoes.Any(p => p.EmpresaId == empresaId && p.NivelAcessoId == u.NivelAcessoId.Value && p.Entidade == "ponto_entrega" && p.Editar)
            orderby u.NomeExibicao
            select new SupervisorOpcao(u.Id, u.NomeExibicao ?? u.Email ?? u.UserName ?? "Supervisor")).ToListAsync(ct);
        var vm = new RetiradaPreparoResultado
        {
            Supervisores = supervisores,
            Funcionarios = await funcs.OrderBy(f => f.Nome).ToListAsync(ct),
            Armazens = await _db.Armazens.Where(a => a.EmpresaId == empresaId && a.Ativo).OrderBy(a => a.Nome).ToListAsync(ct),
            FuncionarioId = funcionarioId, ArmazemId = armazemId
        };
        if (vm.ArmazemId == null && vm.Armazens.Count > 0)
            vm.ArmazemId = vm.Armazens.FirstOrDefault(a => a.Tipo == TipoArmazem.PontoEntrega)?.Id ?? vm.Armazens[0].Id;
        if (!funcionarioId.HasValue) return vm;

        var func = await _db.Funcionarios.Include(f => f.TamanhosFixados).Include(f => f.ProdutosBloqueados).Include(f => f.Setor).Include(f => f.Grupo)
            .FirstOrDefaultAsync(f => f.Id == funcionarioId.Value && f.EmpresaId == empresaId, ct);
        if (func == null) { vm.Erro = "Funcionário não encontrado."; return vm; }
        if (_tenant.SetoresPermitidos is { } permitidos && (func.SetorId == null || !permitidos.Contains(func.SetorId.Value)))
        { vm.Erro = "Funcionário fora dos setores permitidos para o seu nível de acesso."; return vm; }
        vm.Funcionario = func;
        if (func.GrupoId == null) { vm.Erro = "Funcionário não possui grupo de EPI definido. Vincule um grupo no cadastro do funcionário."; return vm; }

        var regras = await _db.RegrasNegocio.FirstOrDefaultAsync(r => r.EmpresaId == empresaId, ct) ?? new RegraNegocio { EmpresaId = empresaId };
        var gps = await _db.GrupoProdutos.Include(g => g.Produto!).ThenInclude(p => p.Tamanhos).Include(g => g.Produto!).ThenInclude(p => p.Certificados)
            .Where(g => g.EmpresaId == empresaId && g.GrupoId == func.GrupoId).ToListAsync(ct);
        if (gps.Count == 0) { vm.Erro = "O grupo do funcionário não possui produtos previstos."; return vm; }
        var bloqueados = func.ProdutosBloqueados.Where(b => b.Bloqueado).Select(b => b.ProdutoId).ToHashSet();
        var hist = await (from r in _db.Retiradas
                          join it in _db.RetiradaItens on r.Id equals it.RetiradaId
                          where r.FuncionarioId == func.Id && r.Status == StatusRetirada.Entregue
                          select new { it.ProdutoId, Data = r.DataEntrega }).ToListAsync(ct);
        // BUG-136: troca reinicia o relógio (mesma regra do TransacaoService/BUG-055); sem isto a tela
        // exibia EPI recém-trocado como vencido e divergia do servidor na R05/R02.
        var histTroca = await (from t in _db.Trocas
                               join ti in _db.TrocaItens on t.Id equals ti.TrocaId
                               where t.FuncionarioId == func.Id && t.Status == StatusRetirada.Entregue
                               select new { ProdutoId = ti.ProdutoNovoId, Data = t.DataHora }).ToListAsync(ct);
        var ultimaPorProduto = hist.Concat(histTroca)
            .GroupBy(h => h.ProdutoId).ToDictionary(g => g.Key, g => g.Max(x => x.Data));
        foreach (var gp in gps)
        {
            if (gp.Produto == null) continue;
            if (!gp.Produto.Ativo) continue;
            var fix = func.TamanhosFixados.FirstOrDefault(x => x.ProdutoId == gp.ProdutoId);
            DateTimeOffset? ultima = ultimaPorProduto.TryGetValue(gp.ProdutoId, out var ultimaData) ? ultimaData : null;
            StatusUsoEpi? status = null; int? dias = null;
            var periodo = gp.PeriodoDias > 0 ? gp.PeriodoDias : gp.Produto.TempoMaximoUsoDias;
            if (ultima.HasValue)
            {
                var venc = DateOnly.FromDateTime(_dt.ParaLocal(ultima.Value).DateTime).AddDays(periodo);
                var (st, dr) = Regras.CalcularStatusUso(venc, _dt.Hoje, regras.JanelaAvisoVencimentoDias);
                status = st; dias = dr;
            }
            vm.Itens.Add(new ItemRetiradaPreparo
            {
                Produto = gp.Produto, QuantidadeSugerida = gp.Quantidade, PeriodoDias = periodo,
                TamanhoFixoId = fix?.TamanhoId, RegraBloqueio = fix?.RegraBloqueio ?? 0, StatusUso = status, DiasRestantes = dias,
                RetiradaObrigatoria = Regras.ExigeReposicao(gp.Produto.RetiradaObrigatoria, regras.RetiradaObrigatoria),
                Bloqueado = bloqueados.Contains(gp.ProdutoId), UltimaRetirada = ultima
            });
        }
        return vm;
    }
}
