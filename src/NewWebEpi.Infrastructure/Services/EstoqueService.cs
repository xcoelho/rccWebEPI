using Microsoft.EntityFrameworkCore;
using NewWebEpi.Application;
using NewWebEpi.Domain;
using NewWebEpi.Infrastructure.Persistence;

namespace NewWebEpi.Infrastructure.Services;

/// <summary>BUG-069: timeout/deadlock de lock convertido em erro de negócio (não HTTP 500).</summary>
public sealed class OperacaoBloqueadaException : InvalidOperationException
{
    public OperacaoBloqueadaException(string mensagem) : base(mensagem) { }
}

/// <summary>Operações atômicas de saldo (UPDATE condicional + verificação de linhas afetadas).</summary>
public sealed class EstoqueMotor
{
    private readonly AppDbContext _db;
    private readonly IDateTimeProvider _dt;
    private readonly ITenantContext _tenant;
    public EstoqueMotor(AppDbContext db, IDateTimeProvider dt, ITenantContext tenant) { _db = db; _dt = dt; _tenant = tenant; }

    // BUG-062: EmpresaId sempre do tenant (nunca fallback do tracker/ Guid.Empty).
    private Guid EmpresaDoTenant(Guid? empresaIdOverride = null)
    {
        var id = empresaIdOverride ?? _tenant.EmpresaId;
        if (!id.HasValue || id.Value == Guid.Empty)
            throw new OperacaoBloqueadaException("Empresa não identificada para o saldo.");
        return id.Value;
    }

    /// <summary>Baixa atômica. Deve ser chamada dentro de uma transação. Retorna false se o saldo for insuficiente.</summary>
    public async Task<bool> BaixarAsync(Guid armazemId, Guid produtoId, Guid tamanhoId, Guid? certificadoId, decimal quantidade,
        TipoMovimentacao tipo, OrigemMovimentacao origem, Guid? origemId, string? motivo, Guid? usuarioId, CancellationToken ct = default)
    {
        if (quantidade <= 0) return false;
        // BUG-069: timeout de applock é tratado pelo chamador como erro de negócio (sem 500).
        if (!await AppLock.TentarLockAsync(_db, AppLock.RecursoSaldo(armazemId, produtoId, tamanhoId, certificadoId), ct))
            throw new OperacaoBloqueadaException("Não foi possível bloquear o saldo para a baixa. Tente novamente.");
        var saldo = await _db.SaldosEstoque.AsNoTracking().FirstOrDefaultAsync(s =>
            s.ArmazemId == armazemId && s.ProdutoId == produtoId && s.TamanhoId == tamanhoId && s.CertificadoId == certificadoId, ct);
        if (saldo == null || saldo.Quantidade < quantidade) return false;
        var anterior = saldo.Quantidade;
        var afetadas = await _db.SaldosEstoque
            .Where(s => s.Id == saldo.Id && s.Quantidade >= quantidade)
            .ExecuteUpdateAsync(u => u.SetProperty(x => x.Quantidade, x => x.Quantidade - quantidade), ct);
        if (afetadas == 0) return false;
        _db.MovimentacoesEstoque.Add(new MovimentacaoEstoque
        {
            EmpresaId = saldo.EmpresaId,
            ArmazemId = armazemId,
            ProdutoId = produtoId,
            TamanhoId = tamanhoId,
            CertificadoId = certificadoId,
            Tipo = tipo,
            Quantidade = -quantidade,
            QuantidadeAnterior = anterior,
            QuantidadePosterior = anterior - quantidade,
            Origem = origem,
            OrigemId = origemId,
            Motivo = motivo,
            UsuarioId = usuarioId,
            CriadoEmUtc = _dt.UtcNow
        });
        return true;
    }

    /// <summary>Entrada/aumento de saldo. Cria a linha de saldo se não existir.</summary>
    public async Task<decimal> EntrarAsync(Guid armazemId, Guid produtoId, Guid tamanhoId, Guid? certificadoId, decimal quantidade,
        TipoMovimentacao tipo, OrigemMovimentacao origem, Guid? origemId, string? motivo, Guid? usuarioId, Guid? empresaIdOverride = null, CancellationToken ct = default)
    {
        if (quantidade <= 0) throw new OperacaoBloqueadaException("A quantidade deve ser maior que zero.");
        // BUG-069: timeout de applock vira erro de negócio no chamador.
        if (!await AppLock.TentarLockAsync(_db, AppLock.RecursoSaldo(armazemId, produtoId, tamanhoId, certificadoId), ct))
            throw new OperacaoBloqueadaException("Não foi possível bloquear o saldo para a entrada. Tente novamente.");
        // BUG-053: enxerga saldo pendente no tracker (mesmo SaveChanges não gera 2ª linha).
        var saldoPendente = _db.SaldosEstoque.Local.FirstOrDefault(s => s.ArmazemId == armazemId && s.ProdutoId == produtoId && s.TamanhoId == tamanhoId && s.CertificadoId == certificadoId);
        if (saldoPendente != null)
        {
            var anteriorPend = saldoPendente.Quantidade;
            saldoPendente.Quantidade += quantidade;
            var empresaMov = saldoPendente.EmpresaId != Guid.Empty ? saldoPendente.EmpresaId : EmpresaDoTenant(empresaIdOverride);
            _db.MovimentacoesEstoque.Add(new MovimentacaoEstoque
            {
                EmpresaId = empresaMov, ArmazemId = armazemId, ProdutoId = produtoId, TamanhoId = tamanhoId, CertificadoId = certificadoId,
                Tipo = tipo, Quantidade = quantidade, QuantidadeAnterior = anteriorPend, QuantidadePosterior = anteriorPend + quantidade,
                Origem = origem, OrigemId = origemId, Motivo = motivo, UsuarioId = usuarioId, CriadoEmUtc = _dt.UtcNow
            });
            // Se o saldo já está persistido e rastreado, o SaveChanges tentaria um UPDATE
            // concorrente com RowVersion; aplica via ExecuteUpdate e desanexa para um único UPDATE.
            var entryPend = _db.Entry(saldoPendente);
            if (entryPend.State == EntityState.Modified || (entryPend.State == EntityState.Unchanged && saldoPendente.Id != Guid.Empty))
            {
                var saldoId = saldoPendente.Id;
                var novaQtd = saldoPendente.Quantidade;
                _db.Entry(saldoPendente).State = EntityState.Detached;
                await _db.SaldosEstoque.Where(s => s.Id == saldoId)
                    .ExecuteUpdateAsync(u => u.SetProperty(x => x.Quantidade, novaQtd), ct);
            }
            return anteriorPend + quantidade;
        }
        var saldo = await _db.SaldosEstoque.AsNoTracking().FirstOrDefaultAsync(s =>
            s.ArmazemId == armazemId && s.ProdutoId == produtoId && s.TamanhoId == tamanhoId && s.CertificadoId == certificadoId, ct);
        decimal anterior = saldo?.Quantidade ?? 0;
        if (saldo == null)
        {
            var empresaId = EmpresaDoTenant(empresaIdOverride);
            saldo = new SaldoEstoque { EmpresaId = empresaId, ArmazemId = armazemId, ProdutoId = produtoId, TamanhoId = tamanhoId, CertificadoId = certificadoId, Quantidade = quantidade };
            _db.SaldosEstoque.Add(saldo);
        }
        else
        {
            await _db.SaldosEstoque.Where(s => s.Id == saldo.Id)
                .ExecuteUpdateAsync(u => u.SetProperty(x => x.Quantidade, x => x.Quantidade + quantidade), ct);
        }
        var empresa = saldo.EmpresaId != Guid.Empty ? saldo.EmpresaId : EmpresaDoTenant(empresaIdOverride);
        _db.MovimentacoesEstoque.Add(new MovimentacaoEstoque
        {
            EmpresaId = empresa,
            ArmazemId = armazemId,
            ProdutoId = produtoId,
            TamanhoId = tamanhoId,
            CertificadoId = certificadoId,
            Tipo = tipo,
            Quantidade = quantidade,
            QuantidadeAnterior = anterior,
            QuantidadePosterior = anterior + quantidade,
            Origem = origem,
            OrigemId = origemId,
            Motivo = motivo,
            UsuarioId = usuarioId,
            CriadoEmUtc = _dt.UtcNow
        });
        return anterior + quantidade;
    }
}

public sealed class EstoqueService : IEstoqueService
{
    private readonly AppDbContext _db;
    private readonly EstoqueMotor _motor;
    private readonly ITenantContext _tenant;
    private readonly IDateTimeProvider _dt;
    private readonly WebhookDispatcher _webhooks;
    public EstoqueService(AppDbContext db, EstoqueMotor motor, ITenantContext tenant, IDateTimeProvider dt, WebhookDispatcher webhooks)
    { _db = db; _motor = motor; _tenant = tenant; _dt = dt; _webhooks = webhooks; }

    private async Task<string?> ValidarAsync(Guid armazemId, Guid produtoId, Guid tamanhoId, Guid? certificadoId, CancellationToken ct)
    {
        if (!await _db.Armazens.AnyAsync(a => a.Id == armazemId && a.Ativo, ct)) return "Armazém não encontrado ou inativo.";
        if (!await _db.Produtos.AnyAsync(p => p.Id == produtoId, ct)) return "Produto não encontrado.";
        if (!await _db.ProdutoTamanhos.AnyAsync(t => t.Id == tamanhoId && t.ProdutoId == produtoId, ct)) return "Tamanho não pertence ao produto.";
        if (certificadoId.HasValue && !await _db.ProdutoCertificados.AnyAsync(c => c.Id == certificadoId && c.ProdutoId == produtoId, ct)) return "Certificado não pertence ao produto.";
        return null;
    }

    public async Task<OperacaoResultado> RegistrarEntradaAsync(Guid armazemId, Guid produtoId, Guid tamanhoId, Guid? certificadoId, decimal quantidade, string? motivo, Guid? usuarioId, Guid? origemId = null, OrigemMovimentacao origem = OrigemMovimentacao.Manual, CancellationToken ct = default)
    {
        if (quantidade <= 0) return OperacaoResultado.Falha("A quantidade deve ser maior que zero.");
        var erro = await ValidarAsync(armazemId, produtoId, tamanhoId, certificadoId, ct);
        if (erro != null) return OperacaoResultado.Falha(erro);
        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        try
        {
            var posterior = await _motor.EntrarAsync(armazemId, produtoId, tamanhoId, certificadoId, quantidade, TipoMovimentacao.Entrada, origem, origemId, motivo, usuarioId, _tenant.EmpresaId, ct);
            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return OperacaoResultado.Sucesso(mensagem: $"Entrada registrada. Novo saldo: {posterior:0.####}.");
        }
        catch (OperacaoBloqueadaException ex) { await tx.RollbackAsync(ct); _db.ChangeTracker.Clear(); return OperacaoResultado.Falha(ex.Message); }
        catch (DbUpdateException) { await tx.RollbackAsync(ct); _db.ChangeTracker.Clear(); return OperacaoResultado.Falha("Conflito ao registrar a entrada (saldo duplicado/concorrência). Tente novamente."); }
        catch (Microsoft.Data.SqlClient.SqlException ex) when (ex.Number is 1205 or 1222) { await tx.RollbackAsync(ct); _db.ChangeTracker.Clear(); return OperacaoResultado.Falha("Operação bloqueada por concorrência. Tente novamente."); }
    }

    public async Task<OperacaoResultado> AjustarAsync(Guid armazemId, Guid produtoId, Guid tamanhoId, Guid? certificadoId, decimal novaQuantidade, string motivo, Guid? usuarioId, CancellationToken ct = default)
    {
        if (novaQuantidade < 0) return OperacaoResultado.Falha("O saldo não pode ficar negativo.");
        if (string.IsNullOrWhiteSpace(motivo)) return OperacaoResultado.Falha("Informe o motivo do ajuste.");
        var erro = await ValidarAsync(armazemId, produtoId, tamanhoId, certificadoId, ct);
        if (erro != null) return OperacaoResultado.Falha(erro);
        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        decimal anterior = 0;
        try
        {
            if (!await AppLock.TentarLockAsync(_db, AppLock.RecursoSaldo(armazemId, produtoId, tamanhoId, certificadoId), ct))
            {
                await tx.RollbackAsync(ct);
                return OperacaoResultado.Falha("Não foi possível bloquear o saldo para o ajuste. Tente novamente.");
            }
            var saldo = await _db.SaldosEstoque.AsNoTracking().FirstOrDefaultAsync(s =>
                s.ArmazemId == armazemId && s.ProdutoId == produtoId && s.TamanhoId == tamanhoId && s.CertificadoId == certificadoId, ct);
            anterior = saldo?.Quantidade ?? 0;
            var delta = novaQuantidade - anterior;
            if (delta == 0) { await tx.RollbackAsync(ct); return OperacaoResultado.Falha("O novo saldo é igual ao saldo atual."); }
            // BUG-062: exige tenant (nunca Guid.Empty).
            if (!_tenant.EmpresaId.HasValue || _tenant.EmpresaId.Value == Guid.Empty)
            {
                await tx.RollbackAsync(ct);
                return OperacaoResultado.Falha("Empresa não identificada.");
            }
            var empresaAjuste = _tenant.EmpresaId!.Value;
            if (saldo == null)
            {
                _db.SaldosEstoque.Add(new SaldoEstoque { EmpresaId = empresaAjuste, ArmazemId = armazemId, ProdutoId = produtoId, TamanhoId = tamanhoId, CertificadoId = certificadoId, Quantidade = novaQuantidade });
            }
            else
            {
                await _db.SaldosEstoque.Where(s => s.Id == saldo.Id).ExecuteUpdateAsync(u => u.SetProperty(x => x.Quantidade, novaQuantidade), ct);
            }
            _db.MovimentacoesEstoque.Add(new MovimentacaoEstoque
            {
                EmpresaId = empresaAjuste, ArmazemId = armazemId, ProdutoId = produtoId, TamanhoId = tamanhoId, CertificadoId = certificadoId,
                Tipo = TipoMovimentacao.Ajuste, Quantidade = delta, QuantidadeAnterior = anterior, QuantidadePosterior = novaQuantidade,
                Origem = OrigemMovimentacao.Manual, Motivo = motivo, UsuarioId = usuarioId, CriadoEmUtc = _dt.UtcNow
            });
            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (OperacaoBloqueadaException ex) { await tx.RollbackAsync(ct); _db.ChangeTracker.Clear(); return OperacaoResultado.Falha(ex.Message); }
        catch (DbUpdateConcurrencyException) { await tx.RollbackAsync(ct); _db.ChangeTracker.Clear(); return OperacaoResultado.Falha("Conflito ao ajustar o saldo (concorrência). Tente novamente."); }
        catch (DbUpdateException) { await tx.RollbackAsync(ct); _db.ChangeTracker.Clear(); return OperacaoResultado.Falha("Conflito ao ajustar o saldo (concorrência/deadlock). Tente novamente."); }
        catch (Microsoft.Data.SqlClient.SqlException ex) when (ex.Number is 1205 or 1222) { await tx.RollbackAsync(ct); _db.ChangeTracker.Clear(); return OperacaoResultado.Falha("Operação bloqueada por concorrência. Tente novamente."); }
        if (_tenant.EmpresaId.HasValue)
        {
            try { await _webhooks.EnviarEstoqueBaixoAsync(_tenant.EmpresaId.Value, armazemId, produtoId, tamanhoId, ct); }
            catch { }
        }
        return OperacaoResultado.Sucesso(mensagem: $"Ajuste registrado. Saldo: {anterior:0.####} → {novaQuantidade:0.####}.");
    }

    public async Task<OperacaoResultado> TransferirAsync(Guid armazemOrigemId, Guid armazemDestinoId, Guid produtoId, Guid tamanhoId, Guid? certificadoId, decimal quantidade, string? motivo, Guid? usuarioId, CancellationToken ct = default)
    {
        if (quantidade <= 0) return OperacaoResultado.Falha("A quantidade deve ser maior que zero.");
        if (armazemOrigemId == armazemDestinoId) return OperacaoResultado.Falha("Os armazéns de origem e destino devem ser diferentes.");
        var erro = await ValidarAsync(armazemOrigemId, produtoId, tamanhoId, certificadoId, ct);
        if (erro != null) return OperacaoResultado.Falha(erro);
        if (!await _db.Armazens.AnyAsync(a => a.Id == armazemDestinoId && a.Ativo, ct)) return OperacaoResultado.Falha("Armazém de destino não encontrado ou inativo.");
        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        var recursos = new[]
        {
            AppLock.RecursoSaldo(armazemOrigemId, produtoId, tamanhoId, certificadoId),
            AppLock.RecursoSaldo(armazemDestinoId, produtoId, tamanhoId, certificadoId)
        }.OrderBy(x => x, StringComparer.Ordinal).ToArray();
        foreach (var recurso in recursos)
        {
            if (!await AppLock.TentarLockAsync(_db, recurso, ct))
            {
                await tx.RollbackAsync(ct);
                return OperacaoResultado.Falha("Não foi possível bloquear os saldos da transferência. Tente novamente.");
            }
        }
        var ok = await _motor.BaixarAsync(armazemOrigemId, produtoId, tamanhoId, certificadoId, quantidade, TipoMovimentacao.TransferenciaSaida,
            OrigemMovimentacao.Manual, null, motivo ?? "Transferência", usuarioId, ct);
        if (!ok)
        {
            await tx.RollbackAsync(ct);
            _db.ChangeTracker.Clear();
            return OperacaoResultado.Falha("Saldo insuficiente no armazém de origem.");
        }
        try
        {
            await _motor.EntrarAsync(armazemDestinoId, produtoId, tamanhoId, certificadoId, quantidade, TipoMovimentacao.TransferenciaEntrada,
                OrigemMovimentacao.Manual, null, motivo ?? "Transferência", usuarioId, _tenant.EmpresaId, ct);
            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (OperacaoBloqueadaException ex) { await tx.RollbackAsync(ct); _db.ChangeTracker.Clear(); return OperacaoResultado.Falha(ex.Message); }
        catch (DbUpdateException) { await tx.RollbackAsync(ct); _db.ChangeTracker.Clear(); return OperacaoResultado.Falha("Conflito na transferência (concorrência/deadlock). Tente novamente."); }
        catch (Microsoft.Data.SqlClient.SqlException ex) when (ex.Number is 1205 or 1222) { await tx.RollbackAsync(ct); _db.ChangeTracker.Clear(); return OperacaoResultado.Falha("Operação bloqueada por concorrência. Tente novamente."); }
        if (_tenant.EmpresaId.HasValue)
        {
            try { await _webhooks.EnviarEstoqueBaixoAsync(_tenant.EmpresaId.Value, armazemOrigemId, produtoId, tamanhoId, ct); }
            catch { }
        }
        return OperacaoResultado.Sucesso(mensagem: "Transferência registrada com sucesso.");
    }
}
