using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NewWebEpi.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Fase3SaldoUnicoSemCa : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // BUG-108: recria UX_SaldosEstoque_Chave SEM o filtro [CertificadoId] IS NOT NULL.
            // Sem filtro, no SQL Server o índice único admite no máximo 1 linha com
            // CertificadoId NULL por chave (empresa/armazém/produto/tamanho) — o banco passa
            // a impedir saldo duplicado sem CA. Pré-condição verificada antes da migração:
            // nenhum grupo duplicado sem CA nos bancos existentes (dev/teste/prod).
            migrationBuilder.Sql(@"
                IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_SaldosEstoque_Chave' AND object_id = OBJECT_ID(N'dbo.SaldosEstoque'))
                    DROP INDEX UX_SaldosEstoque_Chave ON dbo.SaldosEstoque;
                CREATE UNIQUE INDEX UX_SaldosEstoque_Chave
                    ON dbo.SaldosEstoque (EmpresaId, ArmazemId, ProdutoId, TamanhoId, CertificadoId);
            ");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Volta ao índice filtrado (comportamento anterior).
            migrationBuilder.Sql(@"
                IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_SaldosEstoque_Chave' AND object_id = OBJECT_ID(N'dbo.SaldosEstoque'))
                    DROP INDEX UX_SaldosEstoque_Chave ON dbo.SaldosEstoque;
                CREATE UNIQUE INDEX UX_SaldosEstoque_Chave
                    ON dbo.SaldosEstoque (EmpresaId, ArmazemId, ProdutoId, TamanhoId, CertificadoId)
                    WHERE CertificadoId IS NOT NULL;
            ");
        }
    }
}
