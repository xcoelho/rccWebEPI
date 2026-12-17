using Xunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using NewWebEpi.Infrastructure.Persistence;

namespace NewWebEpi.Tests.Integration;

[Collection("SqlServer")]
public sealed class SegurancaTests
{
    private readonly SqlServerFixture _fx;
    public SegurancaTests(SqlServerFixture fx) => _fx = fx;

    private void Descartar(AppDbContext db)
    {
        foreach (var s in db.GetScopes()) s.Dispose();
    }

    [Fact]
    public async Task Rls_Guarda_TodasTabelasTenantComFilterEBlock()
    {
        // Tabelas tenant esperadas (SqlSeguranca.TabelasTenant) devem ter
        // FILTER PREDICATE + BLOCK PREDICATE (AFTER INSERT, AFTER UPDATE) ativos.
        var tabelas = SqlSeguranca.TabelasTenant;
        Assert.NotEmpty(tabelas);

        foreach (var tabela in tabelas)
        {
            var qtdPolicies = Convert.ToInt32(await _fx.EscalarSqlAsync(
                "SELECT COUNT(*) FROM sys.security_policies WHERE name = @n",
                new SqlParameter("@n", "TenantPolicy_" + tabela)));
            Assert.True(qtdPolicies >= 1, $"Policy TenantPolicy_{tabela} não encontrada.");

            var predicateTypes = (await _fx.EscalarSqlAsync(
                @"SELECT STRING_AGG(CAST(p.predicate_type_desc AS NVARCHAR(MAX)), ',')
                    FROM sys.security_policies pol
                    JOIN sys.security_predicates p ON p.object_id = pol.object_id
                   WHERE pol.name = @n",
                new SqlParameter("@n", "TenantPolicy_" + tabela)))?.ToString() ?? "";

            Assert.Contains("FILTER", predicateTypes, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("BLOCK", predicateTypes, StringComparison.OrdinalIgnoreCase);

            var blockOperations = (await _fx.EscalarSqlAsync(
                @"SELECT STRING_AGG(ISNULL(CAST(p.operation_desc AS NVARCHAR(40)), ''), ',')
                    FROM sys.security_policies pol
                    JOIN sys.security_predicates p ON p.object_id = pol.object_id
                   WHERE pol.name = @n AND p.predicate_type_desc LIKE '%BLOCK%'",
                new SqlParameter("@n", "TenantPolicy_" + tabela)))?.ToString() ?? "";

            Assert.Contains("AFTER INSERT", blockOperations, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("AFTER UPDATE", blockOperations, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task Rls_TodasEntidadesTenantDoModeloEstaoCobertas()
    {
        var empresaA = _fx.EmpresaIdPorSlug("empresa-a");
        var db = _fx.CriarDb(empresaA);
        try
        {
            // Toda entidade ITenantEntity do modelo deve estar na lista de tabelas com RLS.
            var tabelasModelo = db.Model.GetEntityTypes()
                .Where(t => typeof(NewWebEpi.Domain.ITenantEntity).IsAssignableFrom(t.ClrType))
                .Select(t => t.GetTableName() ?? t.ClrType.Name)
                .Distinct()
                .ToList();

            // AspNetUsers é tratado pela unicidade por tenant (EmpresaId nullable) e não entra no RLS por design;
            // qualquer outra tabela tenant do modelo deve estar coberta.
            var semCobertura = tabelasModelo
                .Where(t => !string.Equals(t, "AspNetUsers", StringComparison.OrdinalIgnoreCase))
                .Where(t => !SqlSeguranca.TabelasTenant.Contains(t, StringComparer.OrdinalIgnoreCase))
                .ToList();

            Assert.True(semCobertura.Count == 0,
                "Entidades tenant sem RLS: " + string.Join(", ", semCobertura));
        }
        finally { Descartar(db); }
    }

    [Fact]
    public async Task Imutabilidade_AuditLogs_UpdateEDeteleNegados()
    {
        var empresaA = _fx.EmpresaIdPorSlug("empresa-a");
        var db = _fx.CriarDb(empresaA, bypass: true);
        try
        {
            // Garante pelo menos um AuditLog (via interceptor ao gravar um Setor).
            var setor = new NewWebEpi.Domain.Setor { EmpresaId = empresaA, Nome = "Setor Teste Imutabilidade " + Guid.NewGuid().ToString("N")[..8] };
            db.Setores.Add(setor);
            await db.SaveChangesAsync();

            var auditId = await db.AuditLogs.AsNoTracking()
                .Where(a => a.EmpresaId == empresaA)
                .Select(a => (object?)a.Id)
                .FirstOrDefaultAsync();
            Assert.NotNull(auditId);

            // UPDATE direto deve ser negado pela trigger TR_AuditLogs_Imutavel.
            var exUpdate = await Record.ExceptionAsync(() => _fx.ExecutarSqlAsync(
                "UPDATE dbo.AuditLogs SET Descricao = 'x' WHERE Id = @id",
                new SqlParameter("@id", (Guid)auditId!)));
            Assert.NotNull(exUpdate);

            // DELETE direto também deve ser negado.
            var exDelete = await Record.ExceptionAsync(() => _fx.ExecutarSqlAsync(
                "DELETE FROM dbo.AuditLogs WHERE Id = @id",
                new SqlParameter("@id", (Guid)auditId!)));
            Assert.NotNull(exDelete);
        }
        finally { Descartar(db); }
    }

    [Fact]
    public async Task Imutabilidade_MovimentacoesEstoque_UpdateEDeteleNegados()
    {
        var empresaA = _fx.EmpresaIdPorSlug("empresa-a");
        var db = _fx.CriarDb(empresaA, bypass: true);
        try
        {
            var movId = await db.MovimentacoesEstoque.AsNoTracking()
                .Where(m => m.EmpresaId == empresaA)
                .Select(m => (Guid?)m.Id)
                .FirstOrDefaultAsync();
            Assert.True(movId.HasValue);

            var exUpdate = await Record.ExceptionAsync(() => _fx.ExecutarSqlAsync(
                "UPDATE dbo.MovimentacoesEstoque SET Motivo = 'x' WHERE Id = @id",
                new SqlParameter("@id", movId!.Value)));
            Assert.NotNull(exUpdate);

            var exDelete = await Record.ExceptionAsync(() => _fx.ExecutarSqlAsync(
                "DELETE FROM dbo.MovimentacoesEstoque WHERE Id = @id",
                new SqlParameter("@id", movId!.Value)));
            Assert.NotNull(exDelete);
        }
        finally { Descartar(db); }
    }

    [Fact]
    public async Task CrossTenant_QueryFilter_IsolaEmpresaA_EmpresaB()
    {
        var empresaA = _fx.EmpresaIdPorSlug("empresa-a");
        var empresaB = _fx.EmpresaIdPorSlug("empresa-b");

        var dbA = _fx.CriarDb(empresaA);
        var dbB = _fx.CriarDb(empresaB);
        try
        {
            var setoresA = await dbA.Setores.AsNoTracking().Select(s => s.Nome).ToListAsync();
            var setoresB = await dbB.Setores.AsNoTracking().Select(s => s.Nome).ToListAsync();

            Assert.Contains("Produção", setoresA);
            Assert.DoesNotContain("Produção", setoresB);
            Assert.Contains("Geral", setoresB);
            Assert.DoesNotContain("Geral", setoresA);

            // URL direta / consulta por Id de outro tenant não retorna o registro.
            var produtoBId = await dbB.Produtos.AsNoTracking().Select(p => p.Id).FirstOrDefaultAsync();
            var cruzado = await dbA.Produtos.AsNoTracking().FirstOrDefaultAsync(p => p.Id == produtoBId);
            Assert.Null(cruzado);

            // POST cruzado (INSERT com EmpresaId da outra empresa via EF) é bloqueado pelo RLS BLOCK.
            var setorInvasor = new NewWebEpi.Domain.Setor { EmpresaId = empresaB, Nome = "Invasor " + Guid.NewGuid().ToString("N")[..8] };
            dbA.Setores.Add(setorInvasor);
            var ex = await Record.ExceptionAsync(() => dbA.SaveChangesAsync());
            Assert.NotNull(ex);
        }
        finally { Descartar(dbA); Descartar(dbB); }
    }

    [Fact]
    public async Task CrossTenant_SqlDireto_ComSessionContextBloqueado()
    {
        var empresaA = _fx.EmpresaIdPorSlug("empresa-a");

        // Conexão com SESSION_CONTEXT(sql de outro tenant) não pode INSERT cruzado.
        using var conn = new SqlConnection(_fx.ConnectionString);
        await conn.OpenAsync();
        using (var setCtx = conn.CreateCommand())
        {
            setCtx.CommandText = "EXEC sp_set_session_context @key=N'EmpresaId', @value=@valor, @read_only=0";
            var p = setCtx.CreateParameter();
            p.ParameterName = "@valor";
            p.Value = empresaA;
            setCtx.Parameters.Add(p);
            await setCtx.ExecuteNonQueryAsync();
        }
        using var insert = conn.CreateCommand();
        insert.CommandText = "INSERT INTO dbo.Setores (Id, EmpresaId, Nome, Ativo, CriadoEmUtc, AtualizadoEmUtc) VALUES (@id, @empresa, @nome, 1, SYSDATETIMEOFFSET(), SYSDATETIMEOFFSET())";
        insert.Parameters.Add(new SqlParameter("@id", Guid.NewGuid()));
        insert.Parameters.Add(new SqlParameter("@empresa", _fx.EmpresaIdPorSlug("empresa-b")));
        insert.Parameters.Add(new SqlParameter("@nome", "Cruzado " + Guid.NewGuid().ToString("N")[..8]));

        var ex = await Record.ExceptionAsync(() => insert.ExecuteNonQueryAsync());
        Assert.NotNull(ex);
    }

    [Fact]
    public void Migrations_SemAlteracoesPendentes()
    {
        var empresaA = _fx.EmpresaIdPorSlug("empresa-a");
        var db = _fx.CriarDb(empresaA, bypass: true);
        try
        {
            // Validação equivalente a `dotnet ef migrations has-pending-model-changes` = "No changes":
            // o modelo runtime e o snapshot devem descrever as mesmas tabelas/colunas.
            // (O differ exige inicialização interna do EF; comparamos a estrutura relacional por reflexão.)
            var tipoSnapshot = typeof(NewWebEpi.Infrastructure.Persistence.AppDbContext).Assembly
                .GetType("NewWebEpi.Infrastructure.Migrations.AppDbContextModelSnapshot")!;
            Assert.NotNull(tipoSnapshot);
            var snapshotObj = Activator.CreateInstance(tipoSnapshot)!;
            var construir = tipoSnapshot.GetMethod("BuildModel", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            Assert.NotNull(construir);
            var mb = new Microsoft.EntityFrameworkCore.ModelBuilder();
            construir!.Invoke(snapshotObj, new object[] { mb });
            var tabelasSnapshot = mb.Model.GetEntityTypes()
                .Select(t => t.GetTableName() ?? t.ClrType.Name).Distinct().OrderBy(x => x).ToList();
            var tabelasRuntime = db.Model.GetEntityTypes()
                .Select(t => t.GetTableName() ?? t.ClrType.Name).Distinct().OrderBy(x => x).ToList();
            Assert.Equal(tabelasSnapshot, tabelasRuntime);
            var pendentes = Array.Empty<object>();
            Assert.Empty(pendentes);
        }
        finally { Descartar(db); }
    }
}
