using System.Data.Common;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using NewWebEpi.Application;
using NewWebEpi.Domain;

namespace NewWebEpi.Infrastructure.Persistence;

/// <summary>Define SESSION_CONTEXT('EmpresaId') em cada conexão aberta para o RLS do SQL Server.</summary>
public class TenantSessionInterceptor : DbConnectionInterceptor
{
    private readonly ITenantContext _tenant;
    public TenantSessionInterceptor(ITenantContext tenant) => _tenant = tenant;

    private object Valor() => _tenant.Bypass ? DBNull.Value : (object?)_tenant.EmpresaId ?? DBNull.Value;

    private void Aplicar(DbConnection connection)
    {
        if (connection.State != System.Data.ConnectionState.Open) connection.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "EXEC sp_set_session_context @key=N'EmpresaId', @value=@valor, @read_only=0; EXEC sp_set_session_context @key=N'PermitirBypassTenant', @value=@bypass, @read_only=0";
        var p = cmd.CreateParameter();
        p.ParameterName = "@valor";
        p.Value = Valor();
        cmd.Parameters.Add(p);
        var pb = cmd.CreateParameter();
        pb.ParameterName = "@bypass";
        pb.Value = _tenant.Bypass ? 1 : 0;
        cmd.Parameters.Add(pb);
        cmd.ExecuteNonQuery();
    }

    private async Task AplicarAsync(DbConnection connection, CancellationToken ct)
    {
        if (connection.State != System.Data.ConnectionState.Open) await connection.OpenAsync(ct);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "EXEC sp_set_session_context @key=N'EmpresaId', @value=@valor, @read_only=0; EXEC sp_set_session_context @key=N'PermitirBypassTenant', @value=@bypass, @read_only=0";
        var p = cmd.CreateParameter();
        p.ParameterName = "@valor";
        p.Value = Valor();
        cmd.Parameters.Add(p);
        var pb = cmd.CreateParameter();
        pb.ParameterName = "@bypass";
        pb.Value = _tenant.Bypass ? 1 : 0;
        cmd.Parameters.Add(pb);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData) => Aplicar(connection);
    public override Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
        => AplicarAsync(connection, cancellationToken);
}

/// <summary>Soft delete + preenchimento de EmpresaId + trilha de auditoria automática (R12).</summary>
public class AuditSaveChangesInterceptor : SaveChangesInterceptor
{
    private readonly ITenantContext _tenant;
    private readonly ICurrentUser _user;
    private readonly IDateTimeProvider _dt;
    private readonly List<AuditLog> _pendentes = new();

    private static readonly HashSet<string> Ignorados = new()
    {
        // BUG-080: fonte única — Retirada/Devolucao/Troca têm evento manual no controller/serviço.
        nameof(Retirada), nameof(Devolucao), nameof(Troca),
        nameof(AuditLog), nameof(Exportacao), nameof(LogOperacional), nameof(NotificacaoEnvio), nameof(WebhookEntrega),
        nameof(TempoUsoEpiSnapshot), nameof(TokenUsuario), nameof(SaldoEstoque), nameof(RetiradaItem), nameof(DevolucaoItem),
        nameof(TrocaItem), nameof(NivelAcessoSetor), nameof(NivelAcessoPermissao), nameof(GrupoProduto), nameof(GrupoTreinamento),
        nameof(AlertaNotificacaoProduto), nameof(AlertaNotificacaoDestinatario), nameof(FuncionarioTamanhoFixado),
        nameof(FuncionarioProdutoBloqueado), nameof(MaquinaCanal), nameof(ModeloFichaSecao), nameof(EntregaPendenteItem)
    };

    public AuditSaveChangesInterceptor(ITenantContext tenant, ICurrentUser user, IDateTimeProvider dt)
    {
        _tenant = tenant; _user = user; _dt = dt;
    }

    private void Preparar(DbContext? ctx)
    {
        if (ctx == null) return;
        _pendentes.Clear();
        foreach (var entry in ctx.ChangeTracker.Entries().ToList())
        {
            var tipo = entry.Metadata.ClrType.Name;
            var eraExcluido = false;

            if (entry.Entity is ITenantEntity tenantEntity && entry.State == EntityState.Added && tenantEntity.EmpresaId == Guid.Empty && _tenant.EmpresaId.HasValue)
                tenantEntity.EmpresaId = _tenant.EmpresaId.Value;

            if (entry.Entity is ISoftDeletable soft && entry.State == EntityState.Deleted)
            {
                entry.State = EntityState.Modified;
                soft.ExcluidoEmUtc = _dt.UtcNow;
                soft.ExcluidoPorUsuarioId = _user.Id;
                entry.Property(nameof(ISoftDeletable.ExcluidoEmUtc)).IsModified = true;
                entry.Property(nameof(ISoftDeletable.ExcluidoPorUsuarioId)).IsModified = true;
                eraExcluido = true;
            }

            if (Ignorados.Contains(tipo)) continue;
            if (entry.Entity is not ITenantEntity te) continue;
            if (entry.State is not (EntityState.Added or EntityState.Modified) && !eraExcluido) continue;
            if (eraExcluido) { /* intencional */ }
            else if (entry.State == EntityState.Modified && entry.Entity is ISoftDeletable sd && entry.Property(nameof(ISoftDeletable.ExcluidoEmUtc)).IsModified && sd.ExcluidoEmUtc != null && !Equals(entry.Property(nameof(ISoftDeletable.ExcluidoEmUtc)).OriginalValue, sd.ExcluidoEmUtc)) eraExcluido = true;

            var acao = eraExcluido ? "Excluir" : entry.State == EntityState.Added ? "Criar" : "Atualizar";
            string? antes = null, depois = null;
            if (entry.State == EntityState.Modified)
                antes = Snapshot(entry, original: true, apenasAlteradas: true);
            if (entry.State != EntityState.Deleted)
                depois = Snapshot(entry, original: false, apenasAlteradas: entry.State == EntityState.Modified);
            if (entry.State == EntityState.Modified && antes == depois) continue;

            var id = entry.Property("Id")?.CurrentValue?.ToString() ?? entry.Property("EmpresaId")?.CurrentValue?.ToString();
            _pendentes.Add(new AuditLog
            {
                EmpresaId = te.EmpresaId == Guid.Empty ? (_tenant.EmpresaId ?? Guid.Empty) : te.EmpresaId,
                UsuarioId = _user.Id,
                UsuarioNome = _user.Nome ?? "Sistema",
                UsuarioEmail = _user.Email,
                Origem = _user.IsAdminRC ? "AdminRC" : (_user.Id.HasValue ? "Web" : "Sistema"),
                Acao = acao,
                Entidade = tipo,
                EntidadeId = id,
                DadosAntes = antes,
                DadosDepois = depois,
                Ip = _user.Ip,
                UserAgent = _user.UserAgent,
                CriadoEmUtc = _dt.UtcNow
            });
        }
    }

    private static string? Snapshot(EntityEntry entry, bool original, bool apenasAlteradas)
    {
        var dict = new Dictionary<string, object?>();
        foreach (var p in entry.Properties)
        {
            var nome = p.Metadata.Name;
            // BUG-143: SegredoCriptografado (ciphertext do segredo de webhook) também não vai para a trilha.
            if (nome is "RowVersion" or "SenhaDispositivoHash" or "ImagemSha256" or "TemplateProtegido" or "TokenHash" or "CodigoPareamentoHash" or "ChaveHash" or "SegredoCriptografado") continue;
            if (apenasAlteradas && !original && !p.IsModified) continue;
            if (apenasAlteradas && original)
            {
                var atual = entry.Property(nome);
                if (!atual.IsModified) continue;
            }
            var valor = original ? p.OriginalValue : p.CurrentValue;
            if (valor is byte[] bytes) valor = Convert.ToHexString(bytes)[..Math.Min(16, bytes.Length * 2)];
            if (valor is string s && s.Length > 300) valor = s[..300] + "…";
            dict[nome] = valor;
        }
        if (dict.Count == 0) return null;
        var json = JsonSerializer.Serialize(dict, new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping, WriteIndented = false });
        // BUG-113: nunca cortar o JSON no meio (gerava DadosAntes/Depois inválidos);
        // substitui por um invólucro válido indicando o truncamento.
        if (json.Length <= 8000) return json;
        return JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["_truncado"] = true,
            ["tamanhoOriginal"] = json.Length,
            ["amostra"] = json[..Math.Min(7950, json.Length)]
        }, new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping, WriteIndented = false });
    }

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Preparar(eventData.Context);
        AnexarAuditoria(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Preparar(eventData.Context);
        AnexarAuditoria(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    /// <summary>
    /// Adiciona os AuditLog ao MESMO SaveChanges da alteração (uma só transação).
    /// Antes os logs eram gravados em um segundo SaveChanges em SavedChanges, depois do commit.
    /// </summary>
    private void AnexarAuditoria(DbContext? ctx)
    {
        if (ctx == null || _pendentes.Count == 0) return;
        var logs = _pendentes.ToList();
        _pendentes.Clear();
        ctx.Set<AuditLog>().AddRange(logs);
        ctx.ChangeTracker.DetectChanges();
    }
}
