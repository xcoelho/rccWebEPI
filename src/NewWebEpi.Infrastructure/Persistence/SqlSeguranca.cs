using Microsoft.EntityFrameworkCore;

namespace NewWebEpi.Infrastructure.Persistence;

/// <summary>RLS (FILTER + BLOCK) e triggers de imutabilidade aplicados após as migrations.</summary>
public static class SqlSeguranca
{
    public static readonly string[] TabelasTenant =
    {
        "RegrasNegocio", "NiveisAcesso", "NiveisAcessoSetores", "NiveisAcessoPermissoes", "TokensUsuario", "AuditLogs",
        "Exportacoes", "Setores", "Funcoes", "CentrosCusto", "Funcionarios", "FuncionarioTamanhosFixados",
        "FuncionarioProdutosBloqueados", "Produtos", "ProdutoTamanhos", "ProdutoCertificados", "Armazens", "SaldosEstoque",
        "MovimentacoesEstoque", "Grupos", "GrupoProdutos", "Treinamentos", "TreinamentoArquivos", "TreinamentoVideos",
        "GrupoTreinamentos", "TreinamentoRegistros", "Maquinas", "MaquinaCanais", "LogsOperacionais", "Retiradas",
        "RetiradaItens", "Devolucoes", "DevolucaoItens", "Trocas", "TrocaItens", "TempoUsoEpiSnapshots", "ModelosFicha",
        "ModeloFichaSecoes", "FichasEmitidas", "AlertasNotificacao", "AlertaNotificacaoProdutos",
        "AlertaNotificacaoDestinatarios", "NotificacaoEnvios", "ApiChaves", "Webhooks", "WebhookEntregas",
        "FuncionarioBiometrias", "ConfiguracoesBiometria", "PontosEntrega", "EntregasPendentes",
        "EntregaPendenteItens", "VerificacoesFaciais", "ConfirmacoesEntrega"
    };

    public static string GerarScript()
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine(@"
IF OBJECT_ID('dbo.fn_TenantFilter','IF') IS NULL
BEGIN
  EXEC(N'CREATE FUNCTION dbo.fn_TenantFilter(@EmpresaId uniqueidentifier) RETURNS TABLE WITH SCHEMABINDING AS RETURN SELECT 1 AS ok WHERE CAST(SESSION_CONTEXT(N''EmpresaId'') AS uniqueidentifier) IS NULL OR @EmpresaId = CAST(SESSION_CONTEXT(N''EmpresaId'') AS uniqueidentifier)');
END");
        foreach (var t in TabelasTenant)
        {
            sb.AppendLine($@"
IF OBJECT_ID('dbo.{t}','U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.security_policies WHERE name = 'TenantPolicy_{t}')
BEGIN
  EXEC(N'CREATE SECURITY POLICY dbo.TenantPolicy_{t} ADD FILTER PREDICATE dbo.fn_TenantFilter(EmpresaId) ON dbo.{t}, ADD BLOCK PREDICATE dbo.fn_TenantFilter(EmpresaId) ON dbo.{t} AFTER INSERT, ADD BLOCK PREDICATE dbo.fn_TenantFilter(EmpresaId) ON dbo.{t} AFTER UPDATE WITH (STATE = ON)');
END");
        }
        sb.AppendLine(@"
IF OBJECT_ID('dbo.AuditLogs','U') IS NOT NULL AND OBJECT_ID('dbo.TR_AuditLogs_Imutavel','TR') IS NULL
BEGIN
  EXEC(N'CREATE TRIGGER dbo.TR_AuditLogs_Imutavel ON dbo.AuditLogs AFTER UPDATE, DELETE AS BEGIN SET NOCOUNT ON; IF CAST(SESSION_CONTEXT(N''PermitirPurgaAuditoria'') AS int) = 1 AND NOT EXISTS (SELECT 1 FROM inserted) RETURN; THROW 50001, ''AuditLogs é um registro imutável (append-only).'', 1; END');
END");
        sb.AppendLine(@"
IF OBJECT_ID('dbo.MovimentacoesEstoque','U') IS NOT NULL AND OBJECT_ID('dbo.TR_MovimentacoesEstoque_Imutavel','TR') IS NULL
BEGIN
  EXEC(N'CREATE TRIGGER dbo.TR_MovimentacoesEstoque_Imutavel ON dbo.MovimentacoesEstoque AFTER UPDATE, DELETE AS BEGIN SET NOCOUNT ON; THROW 50001, ''MovimentacoesEstoque é um registro imutável (append-only).'', 1; END');
END");
        return sb.ToString();
    }

    public static async Task AplicarAsync(AppDbContext db, CancellationToken ct = default)
    {
        var script = GerarScript();
        foreach (var lote in script.Split(new[] { "\r\nGO\r\n", "\nGO\n" }, StringSplitOptions.RemoveEmptyEntries))
        {
            var sql = lote.Trim();
            if (sql.Length == 0) continue;
            await db.Database.ExecuteSqlRawAsync(sql, ct);
        }
    }
}
