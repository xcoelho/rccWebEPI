using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NewWebEpi.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Fase5TrocaR03Desligado : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AutorizadoPor",
                table: "TrocaItens",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MotivoAutorizacao",
                table: "TrocaItens",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "TamanhoAutorizado",
                table: "TrocaItens",
                type: "bit",
                nullable: false,
                defaultValue: false);

            // BUG-122: limpeza única dos funcionários já desligados — desativa o usuário web
            // (renova o security stamp), revoga a biometria ativa (apaga o template) e remove a
            // senha do dispositivo. Bypass de RLS explícito para rodar também em banco já protegido.
            migrationBuilder.Sql(@"
                EXEC sp_set_session_context @key=N'PermitirBypassTenant', @value=1, @read_only=0;
                EXEC sp_set_session_context @key=N'EmpresaId', @value=NULL, @read_only=0;

                UPDATE u
                   SET u.Ativo = 0,
                       u.SecurityStamp = CONVERT(nvarchar(MAX), NEWID())
                  FROM [AspNetUsers] u
                  INNER JOIN [Funcionarios] f ON f.[Id] = u.[FuncionarioId]
                 WHERE f.[Situacao] = 3 AND f.[ExcluidoEmUtc] IS NULL;

                UPDATE b
                   SET b.Status = 2,
                       b.TemplateProtegido = N'',
                       b.RevogadoEmUtc = SYSDATETIMEOFFSET(),
                       b.RevogadoMotivo = N'Desligamento do funcionário (limpeza única)'
                  FROM [FuncionarioBiometrias] b
                  INNER JOIN [Funcionarios] f ON f.[Id] = b.[FuncionarioId]
                 WHERE f.[Situacao] = 3 AND f.[ExcluidoEmUtc] IS NULL AND b.[Status] = 1;

                UPDATE [Funcionarios]
                   SET [SenhaDispositivoHash] = NULL
                 WHERE [Situacao] = 3 AND [ExcluidoEmUtc] IS NULL AND [SenhaDispositivoHash] IS NOT NULL;

                EXEC sp_set_session_context @key=N'PermitirBypassTenant', @value=0, @read_only=0;
            ");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AutorizadoPor",
                table: "TrocaItens");

            migrationBuilder.DropColumn(
                name: "MotivoAutorizacao",
                table: "TrocaItens");

            migrationBuilder.DropColumn(
                name: "TamanhoAutorizado",
                table: "TrocaItens");
        }
    }
}
