using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NewWebEpi.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPontoEntregaBiometria : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ConfiguracoesBiometria",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ExigirConfirmacao = table.Column<bool>(type: "bit", nullable: false),
                    LimiarSimilaridade = table.Column<int>(type: "int", nullable: false),
                    ExigirVivacidade = table.Column<bool>(type: "bit", nullable: false),
                    PermitirFallbackSenha = table.Column<bool>(type: "bit", nullable: false),
                    PermitirFallbackSupervisor = table.Column<bool>(type: "bit", nullable: false),
                    AtualizadoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    AtualizadoPorUsuarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConfiguracoesBiometria", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ConfiguracoesBiometria_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "ConfirmacoesEntrega",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EntregaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RetiradaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FuncionarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PontoEntregaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OperadorUsuarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Metodo = table.Column<int>(type: "int", nullable: false),
                    VerificacaoFacialId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SupervisorUsuarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SupervisorNome = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    MotivoFallback = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CodigoVerificacao = table.Column<string>(type: "varchar(24)", unicode: false, maxLength: 24, nullable: false),
                    ConfirmadoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Ip = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    UserAgent = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: true),
                    Origem = table.Column<int>(type: "int", nullable: false),
                    ClientId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConfirmacoesEntrega", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ConfirmacoesEntrega_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "FuncionarioBiometrias",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FuncionarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TemplateProtegido = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Engine = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    ModeloVersao = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    Qualidade = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    ConsentimentoVersao = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    ConsentimentoAceitoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CriadoPorUsuarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CriadoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RevogadoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    RevogadoPorUsuarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RevogadoMotivo = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FuncionarioBiometrias", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FuncionarioBiometrias_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_FuncionarioBiometrias_Funcionarios_FuncionarioId",
                        column: x => x.FuncionarioId,
                        principalTable: "Funcionarios",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "PontosEntrega",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Nome = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    ArmazemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Ativo = table.Column<bool>(type: "bit", nullable: false),
                    TokenHash = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: true),
                    TokenEmitidoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CodigoPareamentoHash = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: true),
                    CodigoPareamentoExpiraEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    UltimoAcessoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CriadoPorUsuarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CriadoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RevogadoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PontosEntrega", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PontosEntrega_Armazens_ArmazemId",
                        column: x => x.ArmazemId,
                        principalTable: "Armazens",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_PontosEntrega_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "VerificacoesFaciais",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EntregaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FuncionarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FuncionarioBiometriaId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    PontoEntregaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OperadorUsuarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DesafioId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Resultado = table.Column<int>(type: "int", nullable: false),
                    ScoreSimilaridade = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: true),
                    VivacidadeAprovada = table.Column<bool>(type: "bit", nullable: true),
                    Motivo = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Engine = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: true),
                    ModeloVersao = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: true),
                    IniciadaEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ExpiraEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ConcluidaEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    UsadaEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VerificacoesFaciais", x => x.Id);
                    table.ForeignKey(
                        name: "FK_VerificacoesFaciais_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "EntregasPendentes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FuncionarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ArmazemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PontoEntregaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OperadorUsuarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    Observacao = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Origem = table.Column<int>(type: "int", nullable: false),
                    ClientId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CriadaEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ExpiraEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ConfirmadaEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CanceladaEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    RetiradaId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EntregasPendentes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EntregasPendentes_Armazens_ArmazemId",
                        column: x => x.ArmazemId,
                        principalTable: "Armazens",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EntregasPendentes_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EntregasPendentes_Funcionarios_FuncionarioId",
                        column: x => x.FuncionarioId,
                        principalTable: "Funcionarios",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EntregasPendentes_PontosEntrega_PontoEntregaId",
                        column: x => x.PontoEntregaId,
                        principalTable: "PontosEntrega",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "EntregaPendenteItens",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EntregaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProdutoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TamanhoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CertificadoId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Quantidade = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    TamanhoAutorizado = table.Column<bool>(type: "bit", nullable: false),
                    AutorizadoPor = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    MotivoAutorizacao = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EntregaPendenteItens", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EntregaPendenteItens_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EntregaPendenteItens_EntregasPendentes_EntregaId",
                        column: x => x.EntregaId,
                        principalTable: "EntregasPendentes",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EntregaPendenteItens_ProdutoCertificados_CertificadoId",
                        column: x => x.CertificadoId,
                        principalTable: "ProdutoCertificados",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EntregaPendenteItens_ProdutoTamanhos_TamanhoId",
                        column: x => x.TamanhoId,
                        principalTable: "ProdutoTamanhos",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EntregaPendenteItens_Produtos_ProdutoId",
                        column: x => x.ProdutoId,
                        principalTable: "Produtos",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "UX_ConfiguracoesBiometria_Empresa",
                table: "ConfiguracoesBiometria",
                column: "EmpresaId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ConfirmacoesEntrega_Empresa_Data",
                table: "ConfirmacoesEntrega",
                columns: new[] { "EmpresaId", "ConfirmadoEmUtc" });

            migrationBuilder.CreateIndex(
                name: "UX_ConfirmacoesEntrega_Codigo",
                table: "ConfirmacoesEntrega",
                columns: new[] { "EmpresaId", "CodigoVerificacao" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_ConfirmacoesEntrega_Entrega",
                table: "ConfirmacoesEntrega",
                columns: new[] { "EmpresaId", "EntregaId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_ConfirmacoesEntrega_Retirada",
                table: "ConfirmacoesEntrega",
                columns: new[] { "EmpresaId", "RetiradaId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EntregaPendenteItens_CertificadoId",
                table: "EntregaPendenteItens",
                column: "CertificadoId");

            migrationBuilder.CreateIndex(
                name: "IX_EntregaPendenteItens_Entrega",
                table: "EntregaPendenteItens",
                columns: new[] { "EmpresaId", "EntregaId" });

            migrationBuilder.CreateIndex(
                name: "IX_EntregaPendenteItens_EntregaId",
                table: "EntregaPendenteItens",
                column: "EntregaId");

            migrationBuilder.CreateIndex(
                name: "IX_EntregaPendenteItens_ProdutoId",
                table: "EntregaPendenteItens",
                column: "ProdutoId");

            migrationBuilder.CreateIndex(
                name: "IX_EntregaPendenteItens_TamanhoId",
                table: "EntregaPendenteItens",
                column: "TamanhoId");

            migrationBuilder.CreateIndex(
                name: "IX_EntregasPendentes_ArmazemId",
                table: "EntregasPendentes",
                column: "ArmazemId");

            migrationBuilder.CreateIndex(
                name: "IX_EntregasPendentes_Empresa_Expira",
                table: "EntregasPendentes",
                columns: new[] { "EmpresaId", "Status", "ExpiraEmUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_EntregasPendentes_FuncionarioId",
                table: "EntregasPendentes",
                column: "FuncionarioId");

            migrationBuilder.CreateIndex(
                name: "IX_EntregasPendentes_PontoEntregaId",
                table: "EntregasPendentes",
                column: "PontoEntregaId");

            migrationBuilder.CreateIndex(
                name: "IX_EntregasPendentes_Posto_Status",
                table: "EntregasPendentes",
                columns: new[] { "EmpresaId", "PontoEntregaId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_FuncionarioBiometrias_Funcionario",
                table: "FuncionarioBiometrias",
                columns: new[] { "EmpresaId", "FuncionarioId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_FuncionarioBiometrias_FuncionarioId",
                table: "FuncionarioBiometrias",
                column: "FuncionarioId");

            migrationBuilder.CreateIndex(
                name: "UX_FuncionarioBiometrias_Ativa",
                table: "FuncionarioBiometrias",
                columns: new[] { "EmpresaId", "FuncionarioId" },
                unique: true,
                filter: "[Status] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_PontosEntrega_ArmazemId",
                table: "PontosEntrega",
                column: "ArmazemId");

            migrationBuilder.CreateIndex(
                name: "IX_PontosEntrega_CodigoPareamento",
                table: "PontosEntrega",
                column: "CodigoPareamentoHash",
                filter: "[CodigoPareamentoHash] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PontosEntrega_TokenHash",
                table: "PontosEntrega",
                column: "TokenHash",
                filter: "[TokenHash] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_PontosEntrega_Empresa_Nome",
                table: "PontosEntrega",
                columns: new[] { "EmpresaId", "Nome" },
                unique: true,
                filter: "[RevogadoEmUtc] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_VerificacoesFaciais_Entrega",
                table: "VerificacoesFaciais",
                columns: new[] { "EmpresaId", "EntregaId" });

            migrationBuilder.CreateIndex(
                name: "UX_VerificacoesFaciais_Desafio",
                table: "VerificacoesFaciais",
                column: "DesafioId",
                unique: true);

            // Backfill: configuração padrão (flag desligada) para empresas existentes.
            migrationBuilder.Sql(@"
INSERT INTO [dbo].[ConfiguracoesBiometria] ([Id], [EmpresaId], [ExigirConfirmacao], [LimiarSimilaridade], [ExigirVivacidade], [PermitirFallbackSenha], [PermitirFallbackSupervisor], [AtualizadoEmUtc], [AtualizadoPorUsuarioId])
SELECT NEWID(), e.[Id], 0, 85, 1, 0, 0, SYSDATETIMEOFFSET(), NULL
FROM [dbo].[Empresas] e
WHERE NOT EXISTS (SELECT 1 FROM [dbo].[ConfiguracoesBiometria] c WHERE c.[EmpresaId] = e.[Id]);

INSERT INTO [dbo].[NiveisAcessoPermissoes] ([EmpresaId], [NivelAcessoId], [Entidade], [Visualizar], [Editar])
SELECT p.[EmpresaId], p.[NivelAcessoId], N'ponto_entrega', 1, 1
FROM [dbo].[NiveisAcessoPermissoes] p
INNER JOIN [dbo].[NiveisAcesso] n ON n.[Id] = p.[NivelAcessoId] AND n.[EmpresaId] = p.[EmpresaId]
WHERE p.[Entidade] = N'retiradas' AND p.[Editar] = 1 AND n.[ExcluidoEmUtc] IS NULL
  AND NOT EXISTS (SELECT 1 FROM [dbo].[NiveisAcessoPermissoes] x WHERE x.[EmpresaId] = p.[EmpresaId] AND x.[NivelAcessoId] = p.[NivelAcessoId] AND x.[Entidade] = N'ponto_entrega');

INSERT INTO [dbo].[NiveisAcessoPermissoes] ([EmpresaId], [NivelAcessoId], [Entidade], [Visualizar], [Editar])
SELECT DISTINCT p.[EmpresaId], p.[NivelAcessoId], N'biometria', 1, 1
FROM [dbo].[NiveisAcessoPermissoes] p
INNER JOIN [dbo].[NiveisAcesso] n ON n.[Id] = p.[NivelAcessoId] AND n.[EmpresaId] = p.[EmpresaId]
WHERE p.[Editar] = 1 AND p.[Entidade] IN (N'usuarios', N'niveis_acesso', N'regras_negocio', N'empresa') AND n.[ExcluidoEmUtc] IS NULL
  AND NOT EXISTS (SELECT 1 FROM [dbo].[NiveisAcessoPermissoes] x WHERE x.[EmpresaId] = p.[EmpresaId] AND x.[NivelAcessoId] = p.[NivelAcessoId] AND x.[Entidade] = N'biometria');
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ConfiguracoesBiometria");

            migrationBuilder.DropTable(
                name: "ConfirmacoesEntrega");

            migrationBuilder.DropTable(
                name: "EntregaPendenteItens");

            migrationBuilder.DropTable(
                name: "FuncionarioBiometrias");

            migrationBuilder.DropTable(
                name: "VerificacoesFaciais");

            migrationBuilder.DropTable(
                name: "EntregasPendentes");

            migrationBuilder.DropTable(
                name: "PontosEntrega");
        }
    }
}
