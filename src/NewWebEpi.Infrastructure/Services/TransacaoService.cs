using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NewWebEpi.Application;
using NewWebEpi.Domain;
using NewWebEpi.Infrastructure.Persistence;

namespace NewWebEpi.Infrastructure.Services;

public sealed class TransacaoService : ITransacaoService
{
    private readonly AppDbContext _db;
    private readonly EstoqueMotor _motor;
    private readonly ITenantContext _tenant;
    private readonly IDateTimeProvider _dt;
    private readonly INotificacaoService _notificacoes;
    private readonly WebhookDispatcher _webhooks;
    private readonly ICurrentUser _user;
    public TransacaoService(AppDbContext db, EstoqueMotor motor, ITenantContext tenant, IDateTimeProvider dt, INotificacaoService notificacoes, WebhookDispatcher webhooks, ICurrentUser user)
    {
        _db = db; _motor = motor; _tenant = tenant; _dt = dt; _notificacoes = notificacoes; _webhooks = webhooks; _user = user;
    }

    public async Task<OperacaoResultado> RegistrarRetiradaAsync(RetiradaInput input, CancellationToken ct = default)
    {
        var empresaId = _tenant.EmpresaId;
        if (empresaId == null) return OperacaoResultado.Falha("Empresa não identificada.");
        if (input.Itens == null || input.Itens.Count == 0) return OperacaoResultado.Falha("Adicione ao menos um item à retirada.");
        if (input.Itens.Any(i => i.Quantidade <= 0)) return OperacaoResultado.Falha("A quantidade dos itens deve ser maior que zero.");

        var func = await _db.Funcionarios.Include(f => f.TamanhosFixados).FirstOrDefaultAsync(f => f.Id == input.FuncionarioId, ct);
        if (func == null) return OperacaoResultado.Falha("Funcionário não encontrado.");
        if (_tenant.SetoresPermitidos is { } permitidosRet && (func.SetorId == null || !permitidosRet.Contains(func.SetorId.Value)))
            return OperacaoResultado.Falha("Funcionário fora dos setores permitidos para o seu nível de acesso.");
        if (func.Situacao != SituacaoFuncionario.Ativo) return OperacaoResultado.Falha("Funcionário inativo ou desligado não pode participar de retiradas.");
        if (!await _db.Armazens.AnyAsync(a => a.Id == input.ArmazemId, ct)) return OperacaoResultado.Falha("Armazém não encontrado.");
        if (func.GrupoId == null) return OperacaoResultado.Falha("Funcionário não possui grupo de EPI definido.");

        var regras = await _db.RegrasNegocio.FirstOrDefaultAsync(r => r.EmpresaId == empresaId, ct) ?? new RegraNegocio();
        var grupoProdutos = await _db.GrupoProdutos.Include(g => g.Produto!).ThenInclude(p => p.Tamanhos)
            .Include(g => g.Produto!).ThenInclude(p => p.Certificados)
            .Where(g => g.GrupoId == func.GrupoId).ToListAsync(ct);
        if (grupoProdutos.Count == 0) return OperacaoResultado.Falha("O grupo do funcionário não possui produtos previstos.");

        var bloqueados = (await _db.FuncionarioProdutosBloqueados.Where(b => b.FuncionarioId == func.Id && b.Bloqueado).Select(b => b.ProdutoId).ToListAsync(ct)).ToHashSet();

        // Histórico de retiradas do funcionário para R02 (pendências vencidas).
        var hist = await (
            from r in _db.Retiradas
            join it in _db.RetiradaItens on r.Id equals it.RetiradaId
            where r.FuncionarioId == func.Id && r.Status == StatusRetirada.Entregue
            select new { it.ProdutoId, r.DataEntrega }).ToListAsync(ct);
        var ultimaPorProduto = hist.GroupBy(h => h.ProdutoId).ToDictionary(g => g.Key, g => g.Max(x => x.DataEntrega));

        var erros = new List<string>();
        var vistos = new HashSet<(Guid, Guid)>();
        foreach (var item in input.Itens)
        {
            var gp = grupoProdutos.FirstOrDefault(g => g.ProdutoId == item.ProdutoId);
            if (gp?.Produto == null) { erros.Add("Produto selecionado não faz parte do grupo do funcionário (R01/R05)."); continue; }
            if (bloqueados.Contains(item.ProdutoId)) { erros.Add($"O produto \"{gp.Produto.Nome}\" está bloqueado para este funcionário (R05)."); continue; }
            if (!vistos.Add((item.ProdutoId, item.TamanhoId))) { erros.Add($"Item duplicado para \"{gp.Produto.Nome}\" (R06)."); continue; }
            var tam = gp.Produto.Tamanhos.FirstOrDefault(t => t.Id == item.TamanhoId);
            if (tam == null) { erros.Add($"Tamanho inválido para \"{gp.Produto.Nome}\"."); continue; }
            if (item.CertificadoId.HasValue && !gp.Produto.Certificados.Any(c => c.Id == item.CertificadoId)) { erros.Add($"Certificado inválido para \"{gp.Produto.Nome}\"."); continue; }

            var fix = func.TamanhosFixados.FirstOrDefault(f => f.ProdutoId == item.ProdutoId);
            if (fix?.TamanhoId != null && fix.TamanhoId != item.TamanhoId
                && Regras.BloqueiaTamanhoDiferente(fix.RegraBloqueio, regras.BloqueioTamanhoPorFuncionario) && !item.TamanhoAutorizado)
                erros.Add($"Tamanho divergente para \"{gp.Produto.Nome}\": exige autorização de supervisor e motivo (R03).");

            if (item.TamanhoAutorizado && (string.IsNullOrWhiteSpace(item.AutorizadoPor) || string.IsNullOrWhiteSpace(item.MotivoAutorizacao)))
                erros.Add($"Informe o supervisor autorizador e o motivo para o tamanho autorizado de \"{gp.Produto.Nome}\" (R03).");
        }

        // R02 — EPI vencido com retirada obrigatória precisa ser reposto na mesma retirada.
        foreach (var gp in grupoProdutos)
        {
            if (gp.Produto == null) continue;
            if (bloqueados.Contains(gp.ProdutoId)) continue;
            if (!Regras.ExigeReposicao(gp.Produto.RetiradaObrigatoria, regras.RetiradaObrigatoria)) continue;
            if (!ultimaPorProduto.TryGetValue(gp.ProdutoId, out var ultima)) continue;
            var dataUltima = DateOnly.FromDateTime(_dt.ParaLocal(ultima).DateTime);
            var vencimento = dataUltima.AddDays(gp.PeriodoDias);
            var (status, _) = Regras.CalcularStatusUso(vencimento, _dt.Hoje, regras.JanelaAvisoVencimentoDias);
            if (status == StatusUsoEpi.Vencido && !input.Itens.Any(i => i.ProdutoId == gp.ProdutoId && i.Quantidade > 0))
                erros.Add($"Retirada obrigatória (R02): o EPI \"{gp.Produto.Nome}\" está vencido e deve ser reposto nesta retirada.");
        }

        if (erros.Count > 0) return OperacaoResultado.Falha(erros);

        var retirada = new Retirada
        {
            EmpresaId = empresaId.Value,
            FuncionarioId = func.Id,
            ArmazemId = input.ArmazemId,
            Status = StatusRetirada.Entregue,
            TipoEntrega = string.IsNullOrWhiteSpace(input.TipoEntrega) ? "Normal" : input.TipoEntrega,
            StatusAprovacao = "Aprovada",
            Origem = OrigemTransacao.Web,
            StatusEntrega = StatusEntrega.Sucesso,
            DataEntrega = _dt.UtcNow,
            Observacao = input.Observacao,
            UsuarioRegistroId = _user.Id,
            CriadoEmUtc = _dt.UtcNow
        };

        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        try
        {
            foreach (var item in input.Itens)
            {
                var gp = grupoProdutos.First(g => g.ProdutoId == item.ProdutoId);
                var produto = gp.Produto!;
                var tam = produto.Tamanhos.First(t => t.Id == item.TamanhoId);
                var cert = item.CertificadoId.HasValue ? produto.Certificados.FirstOrDefault(c => c.Id == item.CertificadoId) : null;
                var baixou = await _motor.BaixarAsync(input.ArmazemId, produto.Id, tam.Id, item.CertificadoId, item.Quantidade,
                    TipoMovimentacao.Saida, OrigemMovimentacao.Retirada, retirada.Id, "Retirada de EPI", _user.Id, ct);
                if (!baixou)
                {
                    await tx.RollbackAsync(ct);
                    _db.ChangeTracker.Clear();
                    return OperacaoResultado.Falha($"Estoque insuficiente para \"{produto.Nome}\" ({tam.Nome}) no armazém selecionado (R06).");
                }
                retirada.Itens.Add(new RetiradaItem
                {
                    EmpresaId = empresaId.Value,
                    RetiradaId = retirada.Id,
                    ProdutoId = produto.Id,
                    TamanhoId = tam.Id,
                    CertificadoId = item.CertificadoId,
                    Quantidade = item.Quantidade,
                    TotalUnidades = item.Quantidade * (produto.UnidadesPorEmbalagem ?? 1),
                    TempoMaxUsoDias = produto.TempoMaximoUsoDias,
                    CodigoTamanho = tam.Codigo,
                    CaNumero = cert?.Numero,
                    TamanhoAutorizado = item.TamanhoAutorizado,
                    AutorizadoPor = item.TamanhoAutorizado ? item.AutorizadoPor?.Trim() : null,
                    MotivoAutorizacao = item.TamanhoAutorizado ? item.MotivoAutorizacao?.Trim() : null
                });
            }
            _db.Retiradas.Add(retirada);

            // R04 — captura automática de tamanhos (primeira retirada de produto com múltiplos tamanhos).
            if (regras.CapturaAutomaticaTamanhos)
            {
                foreach (var item in input.Itens.Where(i => !i.TamanhoAutorizado))
                {
                    var gp = grupoProdutos.First(g => g.ProdutoId == item.ProdutoId);
                    if (gp.Produto!.Tamanhos.Count <= 1) continue;
                    var fix = func.TamanhosFixados.FirstOrDefault(f => f.ProdutoId == item.ProdutoId);
                    if (fix == null)
                    {
                        var novo = new FuncionarioTamanhoFixado
                        {
                            EmpresaId = empresaId.Value, FuncionarioId = func.Id, ProdutoId = item.ProdutoId,
                            TamanhoId = item.TamanhoId, TamanhoSugeridoId = item.TamanhoId, RegraBloqueio = 0, AtualizadoEmUtc = _dt.UtcNow
                        };
                        func.TamanhosFixados.Add(novo);
                        _db.FuncionarioTamanhosFixados.Add(novo);
                    }
                    else if (fix.TamanhoId == null && fix.RegraBloqueio != 2)
                    {
                        fix.TamanhoId = item.TamanhoId;
                        fix.AtualizadoEmUtc = _dt.UtcNow;
                    }
                }
            }

            _db.LogsOperacionais.Add(new LogOperacional
            {
                EmpresaId = empresaId.Value,
                Categoria = "Retiradas",
                Acao = "RegistrarRetirada",
                Titulo = $"Retirada registrada para {func.Nome}",
                Descricao = $"{retirada.Itens.Count} item(ns) entregue(s).",
                Origem = OrigemLog.Usuario,
                UsuarioId = _user.Id,
                DetalhesJson = JsonSerializer.Serialize(new { retiradaId = retirada.Id, funcionarioId = func.Id, itens = retirada.Itens.Count }),
                CriadoEmUtc = _dt.UtcNow
            });

            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }

        await DispararPosRetiradaAsync(empresaId.Value, retirada, func.Nome, ct);
        return OperacaoResultado.Sucesso(retirada.Id, "Retirada registrada com sucesso.");
    }

    private async Task DispararPosRetiradaAsync(Guid empresaId, Retirada retirada, string nomeFuncionario, CancellationToken ct)
    {
        try
        {
            await _notificacoes.DispararAsync(empresaId, TipoAlerta.EstoqueBaixo, null, ct);
        }
        catch { /* notificação não deve impedir a transação */ }
        try
        {
            await _webhooks.EnviarAsync(empresaId, "retirada.criada", new { retiradaId = retirada.Id, funcionario = nomeFuncionario, dataEntrega = retirada.DataEntrega }, ct);
        }
        catch { }
        foreach (var item in retirada.Itens)
        {
            try { await _webhooks.EnviarEstoqueBaixoAsync(empresaId, retirada.ArmazemId, item.ProdutoId, item.TamanhoId, ct); }
            catch { }
        }
    }

    private async Task<decimal> QuantidadeRetiradaDisponivelAsync(Guid funcionarioId, Guid produtoId, Guid tamanhoId, Guid? retiradaItemId, CancellationToken ct)
    {
        var retirado = await (
            from r in _db.Retiradas
            join it in _db.RetiradaItens on r.Id equals it.RetiradaId
            where r.FuncionarioId == funcionarioId && r.Status == StatusRetirada.Entregue
                  && it.ProdutoId == produtoId && it.TamanhoId == tamanhoId
                  && (retiradaItemId == null || it.Id == retiradaItemId)
            select it.Quantidade).SumAsync(ct);
        var devolvido = await _db.DevolucaoItens.Where(di => di.ProdutoId == produtoId && di.TamanhoId == tamanhoId
                && _db.Devolucoes.Any(d => d.Id == di.DevolucaoId && d.FuncionarioId == funcionarioId && d.Status == StatusRetirada.Entregue))
            .SumAsync(di => di.Quantidade, ct);
        var trocado = await (from t in _db.Trocas
                             join ti in _db.TrocaItens on t.Id equals ti.TrocaId
                             where t.FuncionarioId == funcionarioId && t.Status == StatusRetirada.Entregue
                                   && ti.ProdutoDevolvidoId == produtoId && ti.TamanhoDevolvidoId == tamanhoId
                             select ti.Quantidade).SumAsync(ct);
        return retirado - devolvido - trocado;
    }

    public async Task<OperacaoResultado> RegistrarDevolucaoAsync(DevolucaoInput input, CancellationToken ct = default)
    {
        var empresaId = _tenant.EmpresaId;
        if (empresaId == null) return OperacaoResultado.Falha("Empresa não identificada.");
        if (input.Itens == null || input.Itens.Count == 0) return OperacaoResultado.Falha("Adicione ao menos um item à devolução.");
        if (input.Itens.Any(i => i.Quantidade <= 0)) return OperacaoResultado.Falha("A quantidade deve ser maior que zero.");
        var func = await _db.Funcionarios.FirstOrDefaultAsync(f => f.Id == input.FuncionarioId, ct);
        if (func == null) return OperacaoResultado.Falha("Funcionário não encontrado.");
        if (_tenant.SetoresPermitidos is { } permitidosDev && (func.SetorId == null || !permitidosDev.Contains(func.SetorId.Value)))
            return OperacaoResultado.Falha("Funcionário fora dos setores permitidos para o seu nível de acesso.");
        if (!await _db.Armazens.AnyAsync(a => a.Id == input.ArmazemId, ct)) return OperacaoResultado.Falha("Armazém não encontrado.");

        var erros = new List<string>();
        var produtos = new Dictionary<Guid, Produto>();
        foreach (var item in input.Itens)
        {
            var produto = await _db.Produtos.Include(p => p.Tamanhos).FirstOrDefaultAsync(p => p.Id == item.ProdutoId, ct);
            if (produto == null) { erros.Add("Produto não encontrado."); continue; }
            if (produto.Tamanhos.All(t => t.Id != item.TamanhoId)) { erros.Add($"Tamanho inválido para \"{produto.Nome}\"."); continue; }
            if (item.CertificadoId.HasValue && !await _db.ProdutoCertificados.AnyAsync(c => c.Id == item.CertificadoId && c.ProdutoId == produto.Id, ct))
            { erros.Add($"Certificado inválido para \"{produto.Nome}\"."); continue; }
            produtos[produto.Id] = produto;
        }
        foreach (var grupo in input.Itens.Where(i => produtos.ContainsKey(i.ProdutoId)).GroupBy(i => new { i.ProdutoId, i.TamanhoId, i.RetiradaItemId }))
        {
            var produto = produtos[grupo.Key.ProdutoId];
            var disponivel = await QuantidadeRetiradaDisponivelAsync(func.Id, grupo.Key.ProdutoId, grupo.Key.TamanhoId, grupo.Key.RetiradaItemId, ct);
            var total = grupo.Sum(i => i.Quantidade);
            if (total > disponivel)
                erros.Add($"Quantidade devolvida de \"{produto.Nome}\" excede a quantidade retirada ({disponivel:0.####}) (R07).");
        }
        if (erros.Count > 0) return OperacaoResultado.Falha(erros);

        var devolucao = new Devolucao
        {
            EmpresaId = empresaId.Value, FuncionarioId = func.Id, ArmazemId = input.ArmazemId, Status = StatusRetirada.Entregue,
            Origem = OrigemTransacao.Web, DataHora = _dt.UtcNow, Observacao = input.Observacao, UsuarioId = _user.Id, CriadoEmUtc = _dt.UtcNow
        };
        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        try
        {
            foreach (var item in input.Itens)
            {
                var produto = produtos[item.ProdutoId];
                devolucao.Itens.Add(new DevolucaoItem
                {
                    EmpresaId = empresaId.Value, DevolucaoId = devolucao.Id, RetiradaItemId = item.RetiradaItemId,
                    ProdutoId = item.ProdutoId, TamanhoId = item.TamanhoId, CertificadoId = item.CertificadoId,
                    Quantidade = item.Quantidade, TotalUnidades = item.Quantidade * (produto.UnidadesPorEmbalagem ?? 1)
                });
                if (produto.PermiteDevolucao)
                {
                    await _motor.EntrarAsync(input.ArmazemId, produto.Id, item.TamanhoId, item.CertificadoId, item.Quantidade,
                        TipoMovimentacao.Devolucao, OrigemMovimentacao.Devolucao, devolucao.Id, "Devolução de EPI", _user.Id, empresaId, ct);
                }
            }
            _db.Devolucoes.Add(devolucao);
            _db.LogsOperacionais.Add(new LogOperacional
            {
                EmpresaId = empresaId.Value, Categoria = "Devoluções", Acao = "RegistrarDevolucao",
                Titulo = $"Devolução registrada para {func.Nome}", Origem = OrigemLog.Usuario, UsuarioId = _user.Id,
                DetalhesJson = JsonSerializer.Serialize(new { devolucaoId = devolucao.Id, itens = devolucao.Itens.Count }), CriadoEmUtc = _dt.UtcNow
            });
            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
        var semEntrada = input.Itens.Where(i => !produtos[i.ProdutoId].PermiteDevolucao).Select(i => produtos[i.ProdutoId].Nome).Distinct().ToList();
        var msg = "Devolução registrada com sucesso.";
        if (semEntrada.Count > 0) msg += $" Sem entrada em estoque (produto não permite devolução): {string.Join(", ", semEntrada)}.";
        return OperacaoResultado.Sucesso(devolucao.Id, msg);
    }

    public async Task<OperacaoResultado> RegistrarTrocaAsync(TrocaInput input, CancellationToken ct = default)
    {
        var empresaId = _tenant.EmpresaId;
        if (empresaId == null) return OperacaoResultado.Falha("Empresa não identificada.");
        if (input.Itens == null || input.Itens.Count == 0) return OperacaoResultado.Falha("Adicione ao menos um item à troca.");
        if (input.Itens.Any(i => i.Quantidade <= 0)) return OperacaoResultado.Falha("A quantidade deve ser maior que zero.");
        var func = await _db.Funcionarios.FirstOrDefaultAsync(f => f.Id == input.FuncionarioId, ct);
        if (func == null) return OperacaoResultado.Falha("Funcionário não encontrado.");
        if (_tenant.SetoresPermitidos is { } permitidosTroca && (func.SetorId == null || !permitidosTroca.Contains(func.SetorId.Value)))
            return OperacaoResultado.Falha("Funcionário fora dos setores permitidos para o seu nível de acesso.");
        if (!await _db.Armazens.AnyAsync(a => a.Id == input.ArmazemId, ct)) return OperacaoResultado.Falha("Armazém não encontrado.");

        var erros = new List<string>();
        var produtos = new Dictionary<Guid, Produto>();
        foreach (var item in input.Itens)
        {
            var dev = await _db.Produtos.Include(p => p.Tamanhos).Include(p => p.Certificados).FirstOrDefaultAsync(p => p.Id == item.ProdutoDevolvidoId, ct);
            var novo = await _db.Produtos.Include(p => p.Tamanhos).Include(p => p.Certificados).FirstOrDefaultAsync(p => p.Id == item.ProdutoNovoId, ct);
            if (dev == null || novo == null) { erros.Add("Produto não encontrado."); continue; }
            if (dev.Tamanhos.All(t => t.Id != item.TamanhoDevolvidoId)) { erros.Add($"Tamanho devolvido inválido para \"{dev.Nome}\"."); continue; }
            if (novo.Tamanhos.All(t => t.Id != item.TamanhoNovoId)) { erros.Add($"Tamanho novo inválido para \"{novo.Nome}\"."); continue; }
            if (item.CertificadoDevolvidoId.HasValue && !dev.Certificados.Any(c => c.Id == item.CertificadoDevolvidoId))
            { erros.Add($"Certificado devolvido inválido para \"{dev.Nome}\"."); continue; }
            if (item.CertificadoNovoId.HasValue && !novo.Certificados.Any(c => c.Id == item.CertificadoNovoId))
            { erros.Add($"Certificado novo inválido para \"{novo.Nome}\"."); continue; }
            produtos[dev.Id] = dev; produtos[novo.Id] = novo;
        }
        foreach (var grupo in input.Itens.Where(i => produtos.ContainsKey(i.ProdutoDevolvidoId) && produtos.ContainsKey(i.ProdutoNovoId)).GroupBy(i => new { i.ProdutoDevolvidoId, i.TamanhoDevolvidoId }))
        {
            var dev = produtos[grupo.Key.ProdutoDevolvidoId];
            var disponivel = await QuantidadeRetiradaDisponivelAsync(func.Id, grupo.Key.ProdutoDevolvidoId, grupo.Key.TamanhoDevolvidoId, null, ct);
            var total = grupo.Sum(i => i.Quantidade);
            if (total > disponivel)
                erros.Add($"Quantidade devolvida de \"{dev.Nome}\" excede a quantidade retirada ({disponivel:0.####}) (R07).");
        }
        if (erros.Count > 0) return OperacaoResultado.Falha(erros);

        var troca = new Troca
        {
            EmpresaId = empresaId.Value, FuncionarioId = func.Id, ArmazemId = input.ArmazemId, Status = StatusRetirada.Entregue,
            DataHora = _dt.UtcNow, Observacao = input.Observacao, UsuarioId = _user.Id, CriadoEmUtc = _dt.UtcNow
        };
        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        try
        {
            foreach (var item in input.Itens)
            {
                var dev = produtos[item.ProdutoDevolvidoId];
                var novo = produtos[item.ProdutoNovoId];
                var baixou = await _motor.BaixarAsync(input.ArmazemId, novo.Id, item.TamanhoNovoId, item.CertificadoNovoId, item.Quantidade,
                    TipoMovimentacao.TrocaSaida, OrigemMovimentacao.Troca, troca.Id, "Troca - item novo", _user.Id, ct);
                if (!baixou)
                {
                    await tx.RollbackAsync(ct);
                    _db.ChangeTracker.Clear();
                    return OperacaoResultado.Falha($"Estoque insuficiente para \"{novo.Nome}\" (R06).");
                }
                if (dev.PermiteDevolucao)
                {
                    await _motor.EntrarAsync(input.ArmazemId, dev.Id, item.TamanhoDevolvidoId, item.CertificadoDevolvidoId, item.Quantidade,
                        TipoMovimentacao.TrocaEntrada, OrigemMovimentacao.Troca, troca.Id, "Troca - item devolvido", _user.Id, empresaId, ct);
                }
                troca.Itens.Add(new TrocaItem
                {
                    EmpresaId = empresaId.Value, TrocaId = troca.Id,
                    ProdutoDevolvidoId = dev.Id, TamanhoDevolvidoId = item.TamanhoDevolvidoId, CertificadoDevolvidoId = item.CertificadoDevolvidoId,
                    ProdutoNovoId = novo.Id, TamanhoNovoId = item.TamanhoNovoId, CertificadoNovoId = item.CertificadoNovoId,
                    Quantidade = item.Quantidade, TotalUnidades = item.Quantidade * (novo.UnidadesPorEmbalagem ?? 1)
                });
            }
            _db.Trocas.Add(troca);
            _db.LogsOperacionais.Add(new LogOperacional
            {
                EmpresaId = empresaId.Value, Categoria = "Trocas", Acao = "RegistrarTroca",
                Titulo = $"Troca registrada para {func.Nome}", Origem = OrigemLog.Usuario, UsuarioId = _user.Id,
                DetalhesJson = JsonSerializer.Serialize(new { trocaId = troca.Id, itens = troca.Itens.Count }), CriadoEmUtc = _dt.UtcNow
            });
            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
        foreach (var item in input.Itens)
        {
            try { await _webhooks.EnviarEstoqueBaixoAsync(empresaId.Value, input.ArmazemId, item.ProdutoNovoId, item.TamanhoNovoId, ct); }
            catch { }
        }
        return OperacaoResultado.Sucesso(troca.Id, "Troca registrada com sucesso.");
    }

    public async Task<int> RecalcularTempoUsoAsync(Guid empresaId, CancellationToken ct = default)
    {
        var regras = await _db.RegrasNegocio.FirstOrDefaultAsync(r => r.EmpresaId == empresaId, ct) ?? new RegraNegocio();
        var funcionarios = await _db.Funcionarios.Where(f => f.EmpresaId == empresaId && f.Situacao == SituacaoFuncionario.Ativo && f.GrupoId != null)
            .Select(f => new { f.Id, f.GrupoId }).ToListAsync(ct);
        var grupoProdutos = await _db.GrupoProdutos.Where(g => g.EmpresaId == empresaId).ToListAsync(ct);
        var produtos = await _db.Produtos.IgnoreQueryFilters().Where(p => p.EmpresaId == empresaId).Select(p => new { p.Id, p.TempoMaximoUsoDias }).ToListAsync(ct);
        var cutoff = _dt.UtcNow.AddMonths(-6);
        var retiradas = await _db.Retiradas.Where(r => r.EmpresaId == empresaId && r.Status == StatusRetirada.Entregue && r.DataEntrega >= cutoff)
            .Select(r => new { r.Id, r.FuncionarioId, r.DataEntrega }).ToListAsync(ct);
        var retIds = retiradas.Select(r => r.Id).ToList();
        var itens = retIds.Count == 0
            ? new List<RetiradaItem>()
            : await _db.RetiradaItens.Where(i => retIds.Contains(i.RetiradaId)).Select(i => new RetiradaItem { RetiradaId = i.RetiradaId, ProdutoId = i.ProdutoId }).ToListAsync(ct);
        var retMap = retiradas.ToDictionary(r => r.Id);

        var resultado = new List<TempoUsoEpiSnapshot>();
        var agora = _dt.UtcNow;
        var hoje = _dt.Hoje;
        foreach (var func in funcionarios)
        {
            var gpFunc = grupoProdutos.Where(g => g.GrupoId == func.GrupoId).ToList();
            if (gpFunc.Count == 0) continue;
            var retiradasFunc = itens.Where(i => retMap.ContainsKey(i.RetiradaId) && retMap[i.RetiradaId].FuncionarioId == func.Id).ToList();
            if (retiradasFunc.Count == 0) continue;
            var ultimaGeral = retiradasFunc.Max(i => retMap[i.RetiradaId].DataEntrega);
            foreach (var gp in gpFunc)
            {
                var ultimaProduto = retiradasFunc.Where(i => i.ProdutoId == gp.ProdutoId).Select(i => (DateTimeOffset?)retMap[i.RetiradaId].DataEntrega).Max();
                if (ultimaProduto == null) continue;
                var periodo = gp.PeriodoDias > 0 ? gp.PeriodoDias : (produtos.FirstOrDefault(p => p.Id == gp.ProdutoId)?.TempoMaximoUsoDias ?? 30);
                var vencimento = DateOnly.FromDateTime(_dt.ParaLocal(ultimaProduto.Value).DateTime).AddDays(periodo);
                var (status, dias) = Regras.CalcularStatusUso(vencimento, hoje, regras.JanelaAvisoVencimentoDias);
                resultado.Add(new TempoUsoEpiSnapshot
                {
                    EmpresaId = empresaId, FuncionarioId = func.Id, ProdutoId = gp.ProdutoId, Status = status,
                    DataVencimento = vencimento, DiasRestantes = dias, UltimaRetiradaProdutoEmUtc = ultimaProduto,
                    UltimaRetiradaEmUtc = ultimaGeral, CalculadoEmUtc = agora
                });
            }
        }

        await _db.TempoUsoEpiSnapshots.Where(s => s.EmpresaId == empresaId).ExecuteDeleteAsync(ct);
        _db.TempoUsoEpiSnapshots.AddRange(resultado);
        await _db.SaveChangesAsync(ct);
        return resultado.Count;
    }
}
