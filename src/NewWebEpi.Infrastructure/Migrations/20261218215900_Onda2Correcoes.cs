using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NewWebEpi.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Onda2Correcoes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // BUG-052: idempotência em Devolucao/Troca (Retirada já tinha desde AjustesAnaliseWebSonnet).
            migrationBuilder.AddColumn<Guid>(
                name: "ChaveIdempotencia",
                table: "Trocas",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ChaveIdempotencia",
                table: "Devolucoes",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "UX_Trocas_Idempotencia",
                table: "Trocas",
                columns: new[] { "EmpresaId", "ChaveIdempotencia" },
                unique: true,
                filter: "[ChaveIdempotencia] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_Devolucoes_Idempotencia",
                table: "Devolucoes",
                columns: new[] { "EmpresaId", "ChaveIdempotencia" },
                unique: true,
                filter: "[ChaveIdempotencia] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_Trocas_Idempotencia",
                table: "Trocas");

            migrationBuilder.DropIndex(
                name: "UX_Devolucoes_Idempotencia",
                table: "Devolucoes");

            migrationBuilder.DropColumn(
                name: "ChaveIdempotencia",
                table: "Trocas");

            migrationBuilder.DropColumn(
                name: "ChaveIdempotencia",
                table: "Devolucoes");
        }
    }
}
