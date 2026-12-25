using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NewWebEpi.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Fase1R03Supervisor : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "AutorizadoEmUtc",
                table: "EntregaPendenteItens",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SupervisorNome",
                table: "EntregaPendenteItens",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SupervisorUsuarioId",
                table: "EntregaPendenteItens",
                type: "uniqueidentifier",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AutorizadoEmUtc",
                table: "EntregaPendenteItens");

            migrationBuilder.DropColumn(
                name: "SupervisorNome",
                table: "EntregaPendenteItens");

            migrationBuilder.DropColumn(
                name: "SupervisorUsuarioId",
                table: "EntregaPendenteItens");
        }
    }
}
