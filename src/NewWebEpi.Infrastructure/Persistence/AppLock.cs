using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace NewWebEpi.Infrastructure.Persistence;

/// <summary>Locks aplicacionais transacionais (sp_getapplock) para serializar operações de estoque e transações.</summary>
public static class AppLock
{
    private const int SqlErroLockTimeout = 51000;

    public static string RecursoFuncionario(Guid empresaId, Guid funcionarioId) =>
        $"webepi:func:{empresaId:N}:{funcionarioId:N}";

    public static string RecursoSaldo(Guid armazemId, Guid produtoId, Guid tamanhoId, Guid? certificadoId) =>
        $"webepi:saldo:{armazemId:N}:{produtoId:N}:{tamanhoId:N}:{(certificadoId.HasValue ? certificadoId.Value.ToString("N") : "null")}";

    /// <summary>
    /// Adquire um lock exclusivo preso à transação corrente. Retorna false apenas em timeout de lock;
    /// erros de banco propagam normalmente.
    /// </summary>
    public static async Task<bool> TentarLockAsync(AppDbContext db, string recurso, CancellationToken ct = default, int timeoutMs = 10000)
    {
        if (db.Database.CurrentTransaction == null)
            throw new InvalidOperationException("sp_getapplock transacional exige uma transação aberta.");

        const string sql = @"
DECLARE @resultado int;
EXEC @resultado = sys.sp_getapplock @Resource = {0}, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = {1};
IF @resultado < 0 THROW 51000, 'Não foi possível adquirir o lock transacional.', 1;";
        try
        {
            await db.Database.ExecuteSqlRawAsync(sql, new object[] { recurso, timeoutMs }, ct);
            return true;
        }
        catch (SqlException ex) when (ex.Number == SqlErroLockTimeout)
        {
            return false;
        }
    }
}
