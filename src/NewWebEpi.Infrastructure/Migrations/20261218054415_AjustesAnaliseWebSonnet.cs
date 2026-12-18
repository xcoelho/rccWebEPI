using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NewWebEpi.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AjustesAnaliseWebSonnet : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ChaveIdempotencia",
                table: "Retiradas",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TentativasFallback",
                table: "EntregasPendentes",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateIndex(
                name: "UX_Retiradas_Idempotencia",
                table: "Retiradas",
                columns: new[] { "EmpresaId", "ChaveIdempotencia" },
                unique: true,
                filter: "[ChaveIdempotencia] IS NOT NULL");

            // Permite a purga de retenção somente quando o job define SESSION_CONTEXT
            // 'PermitirPurgaAuditoria' = 1; UPDATE e DELETE fora desse contexto continuam bloqueados.
            migrationBuilder.Sql(@"
IF OBJECT_ID('dbo.TR_AuditLogs_Imutavel','TR') IS NOT NULL
    DROP TRIGGER dbo.TR_AuditLogs_Imutavel;
EXEC(N'CREATE TRIGGER dbo.TR_AuditLogs_Imutavel ON dbo.AuditLogs AFTER UPDATE, DELETE AS BEGIN SET NOCOUNT ON; IF CAST(SESSION_CONTEXT(N''PermitirPurgaAuditoria'') AS int) = 1 AND NOT EXISTS (SELECT 1 FROM inserted) RETURN; THROW 50001, ''AuditLogs é um registro imutável (append-only).'', 1; END');");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
IF OBJECT_ID('dbo.TR_AuditLogs_Imutavel','TR') IS NOT NULL
    DROP TRIGGER dbo.TR_AuditLogs_Imutavel;
EXEC(N'CREATE TRIGGER dbo.TR_AuditLogs_Imutavel ON dbo.AuditLogs AFTER UPDATE, DELETE AS BEGIN SET NOCOUNT ON; THROW 50001, ''AuditLogs é um registro imutável (append-only).'', 1; END');");

            migrationBuilder.DropIndex(
                name: "UX_Retiradas_Idempotencia",
                table: "Retiradas");

            migrationBuilder.DropColumn(
                name: "ChaveIdempotencia",
                table: "Retiradas");

            migrationBuilder.DropColumn(
                name: "TentativasFallback",
                table: "EntregasPendentes");
        }
    }
}
