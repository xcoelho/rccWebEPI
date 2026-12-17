using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NewWebEpi.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AspNetRoles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    NormalizedName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    ConcurrencyStamp = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AspNetRoles", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "AspNetUsers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    TipoEscopo = table.Column<int>(type: "int", nullable: false),
                    NomeExibicao = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    FuncionarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    NivelAcessoId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Requer2FA = table.Column<bool>(type: "bit", nullable: false),
                    DeveTrocarSenha = table.Column<bool>(type: "bit", nullable: false),
                    Ativo = table.Column<bool>(type: "bit", nullable: false),
                    CriadoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UserName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    NormalizedUserName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    Email = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    NormalizedEmail = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    EmailConfirmed = table.Column<bool>(type: "bit", nullable: false),
                    PasswordHash = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    SecurityStamp = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ConcurrencyStamp = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    PhoneNumber = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    PhoneNumberConfirmed = table.Column<bool>(type: "bit", nullable: false),
                    TwoFactorEnabled = table.Column<bool>(type: "bit", nullable: false),
                    LockoutEnd = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LockoutEnabled = table.Column<bool>(type: "bit", nullable: false),
                    AccessFailedCount = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AspNetUsers", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Empresas",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Slug = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: false),
                    RazaoSocial = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    NomeFantasia = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Cnpj = table.Column<string>(type: "char(14)", unicode: false, fixedLength: true, maxLength: 14, nullable: false),
                    Logradouro = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    Numero = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Complemento = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Bairro = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Cidade = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Estado = table.Column<string>(type: "char(2)", unicode: false, fixedLength: true, maxLength: 2, nullable: true),
                    Cep = table.Column<string>(type: "char(8)", unicode: false, fixedLength: true, maxLength: 8, nullable: true),
                    LogoStorageKey = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Ativo = table.Column<bool>(type: "bit", nullable: false),
                    CriadoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    AtualizadoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Empresas", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "RegrasNegocio",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RetiradaObrigatoria = table.Column<bool>(type: "bit", nullable: false),
                    BloqueioTamanhoPorFuncionario = table.Column<bool>(type: "bit", nullable: false),
                    CapturaAutomaticaTamanhos = table.Column<bool>(type: "bit", nullable: false),
                    JanelaAvisoVencimentoDias = table.Column<int>(type: "int", nullable: false),
                    EstoqueBaixoPadrao = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    AtualizadoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    AtualizadoPorUsuarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RegrasNegocio", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "AspNetRoleClaims",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    RoleId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ClaimType = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ClaimValue = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AspNetRoleClaims", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AspNetRoleClaims_AspNetRoles_RoleId",
                        column: x => x.RoleId,
                        principalTable: "AspNetRoles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AspNetUserClaims",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ClaimType = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ClaimValue = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AspNetUserClaims", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AspNetUserClaims_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AspNetUserLogins",
                columns: table => new
                {
                    LoginProvider = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    ProviderKey = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    ProviderDisplayName = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AspNetUserLogins", x => new { x.LoginProvider, x.ProviderKey });
                    table.ForeignKey(
                        name: "FK_AspNetUserLogins_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AspNetUserRoles",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RoleId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AspNetUserRoles", x => new { x.UserId, x.RoleId });
                    table.ForeignKey(
                        name: "FK_AspNetUserRoles_AspNetRoles_RoleId",
                        column: x => x.RoleId,
                        principalTable: "AspNetRoles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AspNetUserRoles_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AspNetUserTokens",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LoginProvider = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    Value = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AspNetUserTokens", x => new { x.UserId, x.LoginProvider, x.Name });
                    table.ForeignKey(
                        name: "FK_AspNetUserTokens_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AlertasNotificacao",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Nome = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Tipo = table.Column<int>(type: "int", nullable: false),
                    Ativo = table.Column<bool>(type: "bit", nullable: false),
                    CriadoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    AtualizadoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ExcluidoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ExcluidoPorUsuarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AlertasNotificacao", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AlertasNotificacao_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "ApiChaves",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Nome = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Prefixo = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    ChaveHash = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    UltimoUsoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ExpiraEm = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    IpsPermitidos = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Ativo = table.Column<bool>(type: "bit", nullable: false),
                    CriadoPorUsuarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CriadoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RevogadaEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ApiChaves", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ApiChaves_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "Armazens",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Nome = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Tipo = table.Column<int>(type: "int", nullable: false),
                    Ativo = table.Column<bool>(type: "bit", nullable: false),
                    CriadoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    AtualizadoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ExcluidoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ExcluidoPorUsuarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Armazens", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Armazens_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "AuditLogs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UsuarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UsuarioNome = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    UsuarioEmail = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Origem = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Acao = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Entidade = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    EntidadeId = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Descricao = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    DadosAntes = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    DadosDepois = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Ip = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    UserAgent = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    CriadoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AuditLogs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AuditLogs_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "CentrosCusto",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Nome = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Codigo = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    CriadoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    AtualizadoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ExcluidoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ExcluidoPorUsuarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CentrosCusto", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CentrosCusto_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "Exportacoes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Tipo = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    ParametrosJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    Progresso = table.Column<int>(type: "int", nullable: false),
                    Total = table.Column<int>(type: "int", nullable: false),
                    StorageKey = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    NomeArquivo = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    MensagemErro = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    UsuarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CriadoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    IniciadoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ConcluidoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Exportacoes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Exportacoes_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "Funcoes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Nome = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    CriadoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    AtualizadoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ExcluidoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ExcluidoPorUsuarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Funcoes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Funcoes_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "Grupos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Nome = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    CriadoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    AtualizadoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ExcluidoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ExcluidoPorUsuarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Grupos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Grupos_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "LogsOperacionais",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MaquinaId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Categoria = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    Acao = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Titulo = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Descricao = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Origem = table.Column<int>(type: "int", nullable: false),
                    UsuarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    DetalhesJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    CriadoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LogsOperacionais", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LogsOperacionais_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "Maquinas",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Nome = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Codigo = table.Column<string>(type: "varchar(4)", unicode: false, maxLength: 4, nullable: false),
                    VersaoApp = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    UltimaSincronizacaoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    EnviosPendentes = table.Column<int>(type: "int", nullable: false),
                    Saude = table.Column<int>(type: "int", nullable: false),
                    UltimoHealthCheckEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ConfiguracaoJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    CriadoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    AtualizadoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ExcluidoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ExcluidoPorUsuarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Maquinas", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Maquinas_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "ModelosFicha",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Nome = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Titulo = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Pagina = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    Orientacao = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    MargemSuperior = table.Column<int>(type: "int", nullable: false),
                    MargemInferior = table.Column<int>(type: "int", nullable: false),
                    MargemLateral = table.Column<int>(type: "int", nullable: false),
                    LogoStorageKey = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    CorPrimaria = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    CorSecundaria = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Fonte = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    Padrao = table.Column<bool>(type: "bit", nullable: false),
                    CriadoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    AtualizadoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ExcluidoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ExcluidoPorUsuarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ModelosFicha", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ModelosFicha_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "MovimentacoesEstoque",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ArmazemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProdutoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TamanhoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CertificadoId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Tipo = table.Column<int>(type: "int", nullable: false),
                    Quantidade = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    QuantidadeAnterior = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    QuantidadePosterior = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    Origem = table.Column<int>(type: "int", nullable: false),
                    OrigemId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Motivo = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    UsuarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CriadoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MovimentacoesEstoque", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MovimentacoesEstoque_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "NiveisAcesso",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Nome = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Descricao = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    TodosSetores = table.Column<bool>(type: "bit", nullable: false),
                    CriadoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    AtualizadoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ExcluidoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ExcluidoPorUsuarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NiveisAcesso", x => x.Id);
                    table.ForeignKey(
                        name: "FK_NiveisAcesso_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "NotificacaoEnvios",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AlertaId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Tipo = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Assunto = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Destinatarios = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    Erro = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    PayloadJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    CriadoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NotificacaoEnvios", x => x.Id);
                    table.ForeignKey(
                        name: "FK_NotificacaoEnvios_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "Produtos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Nome = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    TempoMaximoUsoDias = table.Column<int>(type: "int", nullable: false),
                    RetiradaObrigatoria = table.Column<int>(type: "int", nullable: false),
                    UnidadesPorEmbalagem = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: true),
                    UnidadeMedida = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    PermiteDevolucao = table.Column<bool>(type: "bit", nullable: false),
                    EstoqueMinimo = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: true),
                    Ativo = table.Column<bool>(type: "bit", nullable: false),
                    ImagemStorageKey = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    ImagemSha256 = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: true),
                    ImagemContentType = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: true),
                    CriadoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    AtualizadoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ExcluidoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ExcluidoPorUsuarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Produtos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Produtos_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "Setores",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Nome = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Ativo = table.Column<bool>(type: "bit", nullable: false),
                    CriadoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    AtualizadoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ExcluidoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ExcluidoPorUsuarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Setores", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Setores_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "TokensUsuario",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UsuarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Tipo = table.Column<int>(type: "int", nullable: false),
                    TokenHash = table.Column<string>(type: "varchar(128)", unicode: false, maxLength: 128, nullable: false),
                    ExpiraEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UsadoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TokensUsuario", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TokensUsuario_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "Treinamentos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Nome = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Descricao = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    CriadoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    AtualizadoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ExcluidoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ExcluidoPorUsuarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Treinamentos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Treinamentos_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "WebhookEntregas",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    WebhookId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Evento = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    PayloadJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    Tentativas = table.Column<int>(type: "int", nullable: false),
                    RespostaHttp = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    CriadoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ConcluidoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebhookEntregas", x => x.Id);
                    table.ForeignKey(
                        name: "FK_WebhookEntregas_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "Webhooks",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Nome = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Url = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Eventos = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    SegredoCriptografado = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Ativo = table.Column<bool>(type: "bit", nullable: false),
                    CriadoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Webhooks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Webhooks_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "AlertaNotificacaoDestinatarios",
                columns: table => new
                {
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AlertaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Email = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AlertaNotificacaoDestinatarios", x => new { x.EmpresaId, x.AlertaId, x.Email });
                    table.ForeignKey(
                        name: "FK_AlertaNotificacaoDestinatarios_AlertasNotificacao_AlertaId",
                        column: x => x.AlertaId,
                        principalTable: "AlertasNotificacao",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_AlertaNotificacaoDestinatarios_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "ModeloFichaSecoes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ModeloId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Ordem = table.Column<int>(type: "int", nullable: false),
                    Tipo = table.Column<int>(type: "int", nullable: false),
                    OpcoesJson = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ModeloFichaSecoes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ModeloFichaSecoes_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_ModeloFichaSecoes_ModelosFicha_ModeloId",
                        column: x => x.ModeloId,
                        principalTable: "ModelosFicha",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "NiveisAcessoPermissoes",
                columns: table => new
                {
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    NivelAcessoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Entidade = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    Visualizar = table.Column<bool>(type: "bit", nullable: false),
                    Editar = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NiveisAcessoPermissoes", x => new { x.EmpresaId, x.NivelAcessoId, x.Entidade });
                    table.ForeignKey(
                        name: "FK_NiveisAcessoPermissoes_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_NiveisAcessoPermissoes_NiveisAcesso_NivelAcessoId",
                        column: x => x.NivelAcessoId,
                        principalTable: "NiveisAcesso",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "NiveisAcessoSetores",
                columns: table => new
                {
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    NivelAcessoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SetorId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NiveisAcessoSetores", x => new { x.EmpresaId, x.NivelAcessoId, x.SetorId });
                    table.ForeignKey(
                        name: "FK_NiveisAcessoSetores_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_NiveisAcessoSetores_NiveisAcesso_NivelAcessoId",
                        column: x => x.NivelAcessoId,
                        principalTable: "NiveisAcesso",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "AlertaNotificacaoProdutos",
                columns: table => new
                {
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AlertaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProdutoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AlertaNotificacaoProdutos", x => new { x.EmpresaId, x.AlertaId, x.ProdutoId });
                    table.ForeignKey(
                        name: "FK_AlertaNotificacaoProdutos_AlertasNotificacao_AlertaId",
                        column: x => x.AlertaId,
                        principalTable: "AlertasNotificacao",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_AlertaNotificacaoProdutos_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_AlertaNotificacaoProdutos_Produtos_ProdutoId",
                        column: x => x.ProdutoId,
                        principalTable: "Produtos",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "GrupoProdutos",
                columns: table => new
                {
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    GrupoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProdutoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Quantidade = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    PeriodoDias = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GrupoProdutos", x => new { x.EmpresaId, x.GrupoId, x.ProdutoId });
                    table.CheckConstraint("CK_GrupoProdutos_Periodo", "[PeriodoDias] >= 1");
                    table.CheckConstraint("CK_GrupoProdutos_Quantidade", "[Quantidade] >= 1");
                    table.ForeignKey(
                        name: "FK_GrupoProdutos_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_GrupoProdutos_Grupos_GrupoId",
                        column: x => x.GrupoId,
                        principalTable: "Grupos",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_GrupoProdutos_Produtos_ProdutoId",
                        column: x => x.ProdutoId,
                        principalTable: "Produtos",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "ProdutoCertificados",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProdutoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Nome = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Numero = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    DataValidade = table.Column<DateOnly>(type: "date", nullable: true),
                    ExcluidoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ExcluidoPorUsuarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProdutoCertificados", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ProdutoCertificados_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_ProdutoCertificados_Produtos_ProdutoId",
                        column: x => x.ProdutoId,
                        principalTable: "Produtos",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "ProdutoTamanhos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProdutoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Nome = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Codigo = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    ExcluidoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ExcluidoPorUsuarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProdutoTamanhos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ProdutoTamanhos_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_ProdutoTamanhos_Produtos_ProdutoId",
                        column: x => x.ProdutoId,
                        principalTable: "Produtos",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "Funcionarios",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Nome = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Matricula = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Email = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    DataAdmissao = table.Column<DateOnly>(type: "date", nullable: true),
                    Situacao = table.Column<int>(type: "int", nullable: false),
                    SetorId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    FuncaoId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CentroCustoId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CentroCusto2Id = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    GrupoId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    TipoAcesso = table.Column<int>(type: "int", nullable: false),
                    SenhaDispositivoHash = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    AcessoWeb = table.Column<bool>(type: "bit", nullable: false),
                    CriadoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    AtualizadoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ExcluidoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ExcluidoPorUsuarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Funcionarios", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Funcionarios_CentrosCusto_CentroCusto2Id",
                        column: x => x.CentroCusto2Id,
                        principalTable: "CentrosCusto",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Funcionarios_CentrosCusto_CentroCustoId",
                        column: x => x.CentroCustoId,
                        principalTable: "CentrosCusto",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Funcionarios_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Funcionarios_Funcoes_FuncaoId",
                        column: x => x.FuncaoId,
                        principalTable: "Funcoes",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Funcionarios_Grupos_GrupoId",
                        column: x => x.GrupoId,
                        principalTable: "Grupos",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Funcionarios_Setores_SetorId",
                        column: x => x.SetorId,
                        principalTable: "Setores",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "GrupoTreinamentos",
                columns: table => new
                {
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    GrupoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TreinamentoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Obrigatorio = table.Column<bool>(type: "bit", nullable: false),
                    ValidadeDias = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GrupoTreinamentos", x => new { x.EmpresaId, x.GrupoId, x.TreinamentoId });
                    table.ForeignKey(
                        name: "FK_GrupoTreinamentos_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_GrupoTreinamentos_Grupos_GrupoId",
                        column: x => x.GrupoId,
                        principalTable: "Grupos",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_GrupoTreinamentos_Treinamentos_TreinamentoId",
                        column: x => x.TreinamentoId,
                        principalTable: "Treinamentos",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "TreinamentoArquivos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TreinamentoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    NomeOriginal = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    StorageKey = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    ContentType = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    TamanhoBytes = table.Column<long>(type: "bigint", nullable: false),
                    CriadoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TreinamentoArquivos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TreinamentoArquivos_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_TreinamentoArquivos_Treinamentos_TreinamentoId",
                        column: x => x.TreinamentoId,
                        principalTable: "Treinamentos",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "TreinamentoVideos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TreinamentoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    NomeOriginal = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    StorageKey = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    ContentType = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    TamanhoBytes = table.Column<long>(type: "bigint", nullable: false),
                    CriadoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TreinamentoVideos", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TreinamentoVideos_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_TreinamentoVideos_Treinamentos_TreinamentoId",
                        column: x => x.TreinamentoId,
                        principalTable: "Treinamentos",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "MaquinaCanais",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MaquinaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    NumeroCanal = table.Column<int>(type: "int", nullable: false),
                    ProdutoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TamanhoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CertificadoId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Quantidade = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    Ativo = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MaquinaCanais", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MaquinaCanais_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_MaquinaCanais_Maquinas_MaquinaId",
                        column: x => x.MaquinaId,
                        principalTable: "Maquinas",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_MaquinaCanais_ProdutoTamanhos_TamanhoId",
                        column: x => x.TamanhoId,
                        principalTable: "ProdutoTamanhos",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_MaquinaCanais_Produtos_ProdutoId",
                        column: x => x.ProdutoId,
                        principalTable: "Produtos",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "SaldosEstoque",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ArmazemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProdutoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TamanhoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CertificadoId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Quantidade = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    EstoqueMinimo = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SaldosEstoque", x => x.Id);
                    table.CheckConstraint("CK_SaldosEstoque_Quantidade", "[Quantidade] >= 0");
                    table.ForeignKey(
                        name: "FK_SaldosEstoque_Armazens_ArmazemId",
                        column: x => x.ArmazemId,
                        principalTable: "Armazens",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_SaldosEstoque_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_SaldosEstoque_ProdutoCertificados_CertificadoId",
                        column: x => x.CertificadoId,
                        principalTable: "ProdutoCertificados",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_SaldosEstoque_ProdutoTamanhos_TamanhoId",
                        column: x => x.TamanhoId,
                        principalTable: "ProdutoTamanhos",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_SaldosEstoque_Produtos_ProdutoId",
                        column: x => x.ProdutoId,
                        principalTable: "Produtos",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "Devolucoes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FuncionarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ArmazemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    Origem = table.Column<int>(type: "int", nullable: false),
                    DataHora = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Observacao = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    UsuarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CriadoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Devolucoes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Devolucoes_Armazens_ArmazemId",
                        column: x => x.ArmazemId,
                        principalTable: "Armazens",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Devolucoes_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Devolucoes_Funcionarios_FuncionarioId",
                        column: x => x.FuncionarioId,
                        principalTable: "Funcionarios",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "FichasEmitidas",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FuncionarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ModeloId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ModeloSnapshotJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    CodigoVerificacao = table.Column<string>(type: "varchar(24)", unicode: false, maxLength: 24, nullable: false),
                    PeriodoInicio = table.Column<DateOnly>(type: "date", nullable: true),
                    PeriodoFim = table.Column<DateOnly>(type: "date", nullable: true),
                    StorageKey = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    HashSha256 = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    EmitidoPorUsuarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    EmitidoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FichasEmitidas", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FichasEmitidas_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_FichasEmitidas_Funcionarios_FuncionarioId",
                        column: x => x.FuncionarioId,
                        principalTable: "Funcionarios",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "FuncionarioProdutosBloqueados",
                columns: table => new
                {
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FuncionarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProdutoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Bloqueado = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FuncionarioProdutosBloqueados", x => new { x.EmpresaId, x.FuncionarioId, x.ProdutoId });
                    table.ForeignKey(
                        name: "FK_FuncionarioProdutosBloqueados_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_FuncionarioProdutosBloqueados_Funcionarios_FuncionarioId",
                        column: x => x.FuncionarioId,
                        principalTable: "Funcionarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "FuncionarioTamanhosFixados",
                columns: table => new
                {
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FuncionarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProdutoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TamanhoId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    TamanhoSugeridoId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RegraBloqueio = table.Column<int>(type: "int", nullable: false),
                    AtualizadoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FuncionarioTamanhosFixados", x => new { x.EmpresaId, x.FuncionarioId, x.ProdutoId });
                    table.ForeignKey(
                        name: "FK_FuncionarioTamanhosFixados_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_FuncionarioTamanhosFixados_Funcionarios_FuncionarioId",
                        column: x => x.FuncionarioId,
                        principalTable: "Funcionarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Retiradas",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FuncionarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ArmazemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    TipoEntrega = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    StatusAprovacao = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Origem = table.Column<int>(type: "int", nullable: false),
                    MaquinaId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    DispositivoApelido = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    DispositivoNome = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    UnidadeMaquina = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    AcessoInicial = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    AcessoConfirmacao = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    CanalMaquina = table.Column<int>(type: "int", nullable: true),
                    ModoEntrega = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    StatusEntrega = table.Column<int>(type: "int", nullable: false),
                    DataEntrega = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Observacao = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    UsuarioRegistroId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CriadoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Retiradas", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Retiradas_Armazens_ArmazemId",
                        column: x => x.ArmazemId,
                        principalTable: "Armazens",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Retiradas_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Retiradas_Funcionarios_FuncionarioId",
                        column: x => x.FuncionarioId,
                        principalTable: "Funcionarios",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "TempoUsoEpiSnapshots",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FuncionarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProdutoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    DataVencimento = table.Column<DateOnly>(type: "date", nullable: false),
                    DiasRestantes = table.Column<int>(type: "int", nullable: false),
                    UltimaRetiradaProdutoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    UltimaRetiradaEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CalculadoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TempoUsoEpiSnapshots", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TempoUsoEpiSnapshots_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_TempoUsoEpiSnapshots_Funcionarios_FuncionarioId",
                        column: x => x.FuncionarioId,
                        principalTable: "Funcionarios",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_TempoUsoEpiSnapshots_Produtos_ProdutoId",
                        column: x => x.ProdutoId,
                        principalTable: "Produtos",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "TreinamentoRegistros",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TreinamentoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FuncionarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    Origem = table.Column<int>(type: "int", nullable: false),
                    DataHora = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    DuracaoSegundos = table.Column<int>(type: "int", nullable: false),
                    CriadoPorUsuarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CriadoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TreinamentoRegistros", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TreinamentoRegistros_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_TreinamentoRegistros_Funcionarios_FuncionarioId",
                        column: x => x.FuncionarioId,
                        principalTable: "Funcionarios",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_TreinamentoRegistros_Treinamentos_TreinamentoId",
                        column: x => x.TreinamentoId,
                        principalTable: "Treinamentos",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "Trocas",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FuncionarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ArmazemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    DataHora = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Observacao = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    UsuarioId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CriadoEmUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Trocas", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Trocas_Armazens_ArmazemId",
                        column: x => x.ArmazemId,
                        principalTable: "Armazens",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Trocas_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Trocas_Funcionarios_FuncionarioId",
                        column: x => x.FuncionarioId,
                        principalTable: "Funcionarios",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "DevolucaoItens",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DevolucaoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RetiradaItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ProdutoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TamanhoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CertificadoId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Quantidade = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    TotalUnidades = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DevolucaoItens", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DevolucaoItens_Devolucoes_DevolucaoId",
                        column: x => x.DevolucaoId,
                        principalTable: "Devolucoes",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_DevolucaoItens_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_DevolucaoItens_ProdutoTamanhos_TamanhoId",
                        column: x => x.TamanhoId,
                        principalTable: "ProdutoTamanhos",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_DevolucaoItens_Produtos_ProdutoId",
                        column: x => x.ProdutoId,
                        principalTable: "Produtos",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "RetiradaItens",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RetiradaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProdutoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TamanhoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CertificadoId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Quantidade = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    TotalUnidades = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    TempoMaxUsoDias = table.Column<int>(type: "int", nullable: false),
                    CodigoTamanho = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    CaNumero = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    TamanhoAutorizado = table.Column<bool>(type: "bit", nullable: false),
                    AutorizadoPor = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    MotivoAutorizacao = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RetiradaItens", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RetiradaItens_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_RetiradaItens_ProdutoCertificados_CertificadoId",
                        column: x => x.CertificadoId,
                        principalTable: "ProdutoCertificados",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_RetiradaItens_ProdutoTamanhos_TamanhoId",
                        column: x => x.TamanhoId,
                        principalTable: "ProdutoTamanhos",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_RetiradaItens_Produtos_ProdutoId",
                        column: x => x.ProdutoId,
                        principalTable: "Produtos",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_RetiradaItens_Retiradas_RetiradaId",
                        column: x => x.RetiradaId,
                        principalTable: "Retiradas",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "TrocaItens",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmpresaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TrocaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProdutoDevolvidoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TamanhoDevolvidoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CertificadoDevolvidoId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ProdutoNovoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TamanhoNovoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CertificadoNovoId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Quantidade = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    TotalUnidades = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TrocaItens", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TrocaItens_Empresas_EmpresaId",
                        column: x => x.EmpresaId,
                        principalTable: "Empresas",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_TrocaItens_Produtos_ProdutoDevolvidoId",
                        column: x => x.ProdutoDevolvidoId,
                        principalTable: "Produtos",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_TrocaItens_Produtos_ProdutoNovoId",
                        column: x => x.ProdutoNovoId,
                        principalTable: "Produtos",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_TrocaItens_Trocas_TrocaId",
                        column: x => x.TrocaId,
                        principalTable: "Trocas",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_AlertaNotificacaoDestinatarios_AlertaId",
                table: "AlertaNotificacaoDestinatarios",
                column: "AlertaId");

            migrationBuilder.CreateIndex(
                name: "IX_AlertaNotificacaoProdutos_AlertaId",
                table: "AlertaNotificacaoProdutos",
                column: "AlertaId");

            migrationBuilder.CreateIndex(
                name: "IX_AlertaNotificacaoProdutos_ProdutoId",
                table: "AlertaNotificacaoProdutos",
                column: "ProdutoId");

            migrationBuilder.CreateIndex(
                name: "IX_AlertasNotificacao_EmpresaId",
                table: "AlertasNotificacao",
                column: "EmpresaId");

            migrationBuilder.CreateIndex(
                name: "UX_ApiChaves_Hash",
                table: "ApiChaves",
                columns: new[] { "EmpresaId", "ChaveHash" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_Armazens_Empresa_Nome",
                table: "Armazens",
                columns: new[] { "EmpresaId", "Nome" },
                unique: true,
                filter: "[ExcluidoEmUtc] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AspNetRoleClaims_RoleId",
                table: "AspNetRoleClaims",
                column: "RoleId");

            migrationBuilder.CreateIndex(
                name: "RoleNameIndex",
                table: "AspNetRoles",
                column: "NormalizedName",
                unique: true,
                filter: "[NormalizedName] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUserClaims_UserId",
                table: "AspNetUserClaims",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUserLogins_UserId",
                table: "AspNetUserLogins",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUserRoles_RoleId",
                table: "AspNetUserRoles",
                column: "RoleId");

            migrationBuilder.CreateIndex(
                name: "EmailIndex",
                table: "AspNetUsers",
                column: "NormalizedEmail");

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUsers_EmpresaId",
                table: "AspNetUsers",
                column: "EmpresaId");

            migrationBuilder.CreateIndex(
                name: "UserNameIndex",
                table: "AspNetUsers",
                column: "NormalizedUserName",
                unique: true,
                filter: "[NormalizedUserName] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_AspNetUsers_Empresa_Email",
                table: "AspNetUsers",
                columns: new[] { "EmpresaId", "NormalizedEmail" },
                unique: true,
                filter: "[EmpresaId] IS NOT NULL AND [NormalizedEmail] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AuditLogs_Empresa_Data",
                table: "AuditLogs",
                columns: new[] { "EmpresaId", "CriadoEmUtc" });

            migrationBuilder.CreateIndex(
                name: "UX_CentrosCusto_Empresa_Codigo",
                table: "CentrosCusto",
                columns: new[] { "EmpresaId", "Codigo" },
                unique: true,
                filter: "[Codigo] IS NOT NULL AND [ExcluidoEmUtc] IS NULL");

            migrationBuilder.CreateIndex(
                name: "UX_CentrosCusto_Empresa_Nome",
                table: "CentrosCusto",
                columns: new[] { "EmpresaId", "Nome" },
                unique: true,
                filter: "[ExcluidoEmUtc] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_DevolucaoItens_DevolucaoId",
                table: "DevolucaoItens",
                column: "DevolucaoId");

            migrationBuilder.CreateIndex(
                name: "IX_DevolucaoItens_EmpresaId",
                table: "DevolucaoItens",
                column: "EmpresaId");

            migrationBuilder.CreateIndex(
                name: "IX_DevolucaoItens_ProdutoId",
                table: "DevolucaoItens",
                column: "ProdutoId");

            migrationBuilder.CreateIndex(
                name: "IX_DevolucaoItens_TamanhoId",
                table: "DevolucaoItens",
                column: "TamanhoId");

            migrationBuilder.CreateIndex(
                name: "IX_Devolucoes_ArmazemId",
                table: "Devolucoes",
                column: "ArmazemId");

            migrationBuilder.CreateIndex(
                name: "IX_Devolucoes_Empresa_Data",
                table: "Devolucoes",
                columns: new[] { "EmpresaId", "DataHora" });

            migrationBuilder.CreateIndex(
                name: "IX_Devolucoes_FuncionarioId",
                table: "Devolucoes",
                column: "FuncionarioId");

            migrationBuilder.CreateIndex(
                name: "UX_Empresas_Cnpj",
                table: "Empresas",
                column: "Cnpj",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_Empresas_Slug",
                table: "Empresas",
                column: "Slug",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Exportacoes_Empresa_Data",
                table: "Exportacoes",
                columns: new[] { "EmpresaId", "CriadoEmUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_FichasEmitidas_FuncionarioId",
                table: "FichasEmitidas",
                column: "FuncionarioId");

            migrationBuilder.CreateIndex(
                name: "UX_FichasEmitidas_Codigo",
                table: "FichasEmitidas",
                columns: new[] { "EmpresaId", "CodigoVerificacao" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FuncionarioProdutosBloqueados_FuncionarioId",
                table: "FuncionarioProdutosBloqueados",
                column: "FuncionarioId");

            migrationBuilder.CreateIndex(
                name: "IX_Funcionarios_CentroCusto2Id",
                table: "Funcionarios",
                column: "CentroCusto2Id");

            migrationBuilder.CreateIndex(
                name: "IX_Funcionarios_CentroCustoId",
                table: "Funcionarios",
                column: "CentroCustoId");

            migrationBuilder.CreateIndex(
                name: "IX_Funcionarios_Empresa_Grupo",
                table: "Funcionarios",
                columns: new[] { "EmpresaId", "GrupoId" });

            migrationBuilder.CreateIndex(
                name: "IX_Funcionarios_Empresa_Setor",
                table: "Funcionarios",
                columns: new[] { "EmpresaId", "SetorId" });

            migrationBuilder.CreateIndex(
                name: "IX_Funcionarios_FuncaoId",
                table: "Funcionarios",
                column: "FuncaoId");

            migrationBuilder.CreateIndex(
                name: "IX_Funcionarios_GrupoId",
                table: "Funcionarios",
                column: "GrupoId");

            migrationBuilder.CreateIndex(
                name: "IX_Funcionarios_SetorId",
                table: "Funcionarios",
                column: "SetorId");

            migrationBuilder.CreateIndex(
                name: "UX_Funcionarios_Empresa_Matricula",
                table: "Funcionarios",
                columns: new[] { "EmpresaId", "Matricula" },
                unique: true,
                filter: "[ExcluidoEmUtc] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FuncionarioTamanhosFixados_FuncionarioId",
                table: "FuncionarioTamanhosFixados",
                column: "FuncionarioId");

            migrationBuilder.CreateIndex(
                name: "UX_Funcoes_Empresa_Nome",
                table: "Funcoes",
                columns: new[] { "EmpresaId", "Nome" },
                unique: true,
                filter: "[ExcluidoEmUtc] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_GrupoProdutos_GrupoId",
                table: "GrupoProdutos",
                column: "GrupoId");

            migrationBuilder.CreateIndex(
                name: "IX_GrupoProdutos_ProdutoId",
                table: "GrupoProdutos",
                column: "ProdutoId");

            migrationBuilder.CreateIndex(
                name: "UX_Grupos_Empresa_Nome",
                table: "Grupos",
                columns: new[] { "EmpresaId", "Nome" },
                unique: true,
                filter: "[ExcluidoEmUtc] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_GrupoTreinamentos_GrupoId",
                table: "GrupoTreinamentos",
                column: "GrupoId");

            migrationBuilder.CreateIndex(
                name: "IX_GrupoTreinamentos_TreinamentoId",
                table: "GrupoTreinamentos",
                column: "TreinamentoId");

            migrationBuilder.CreateIndex(
                name: "IX_LogsOperacionais_Empresa_Data",
                table: "LogsOperacionais",
                columns: new[] { "EmpresaId", "CriadoEmUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_MaquinaCanais_MaquinaId",
                table: "MaquinaCanais",
                column: "MaquinaId");

            migrationBuilder.CreateIndex(
                name: "IX_MaquinaCanais_ProdutoId",
                table: "MaquinaCanais",
                column: "ProdutoId");

            migrationBuilder.CreateIndex(
                name: "IX_MaquinaCanais_TamanhoId",
                table: "MaquinaCanais",
                column: "TamanhoId");

            migrationBuilder.CreateIndex(
                name: "UX_MaquinaCanais_Canal",
                table: "MaquinaCanais",
                columns: new[] { "EmpresaId", "MaquinaId", "NumeroCanal" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_Maquinas_Empresa_Codigo",
                table: "Maquinas",
                columns: new[] { "EmpresaId", "Codigo" },
                unique: true,
                filter: "[ExcluidoEmUtc] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ModeloFichaSecoes_ModeloId",
                table: "ModeloFichaSecoes",
                column: "ModeloId");

            migrationBuilder.CreateIndex(
                name: "UX_ModeloFichaSecoes_Ordem",
                table: "ModeloFichaSecoes",
                columns: new[] { "EmpresaId", "ModeloId", "Ordem" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_ModelosFicha_Empresa_Nome",
                table: "ModelosFicha",
                columns: new[] { "EmpresaId", "Nome" },
                unique: true,
                filter: "[ExcluidoEmUtc] IS NULL");

            migrationBuilder.CreateIndex(
                name: "UX_ModelosFicha_Empresa_Padrao",
                table: "ModelosFicha",
                columns: new[] { "EmpresaId", "Padrao" },
                unique: true,
                filter: "[Padrao] = 1 AND [ExcluidoEmUtc] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_MovimentacoesEstoque_Chave",
                table: "MovimentacoesEstoque",
                columns: new[] { "EmpresaId", "ArmazemId", "ProdutoId" });

            migrationBuilder.CreateIndex(
                name: "IX_MovimentacoesEstoque_Empresa_Data",
                table: "MovimentacoesEstoque",
                columns: new[] { "EmpresaId", "CriadoEmUtc" });

            migrationBuilder.CreateIndex(
                name: "UX_NiveisAcesso_Empresa_Nome",
                table: "NiveisAcesso",
                columns: new[] { "EmpresaId", "Nome" },
                unique: true,
                filter: "[ExcluidoEmUtc] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_NiveisAcessoPermissoes_NivelAcessoId",
                table: "NiveisAcessoPermissoes",
                column: "NivelAcessoId");

            migrationBuilder.CreateIndex(
                name: "IX_NiveisAcessoSetores_NivelAcessoId",
                table: "NiveisAcessoSetores",
                column: "NivelAcessoId");

            migrationBuilder.CreateIndex(
                name: "IX_NotificacaoEnvios_EmpresaId",
                table: "NotificacaoEnvios",
                column: "EmpresaId");

            migrationBuilder.CreateIndex(
                name: "IX_ProdutoCertificados_ProdutoId",
                table: "ProdutoCertificados",
                column: "ProdutoId");

            migrationBuilder.CreateIndex(
                name: "UX_ProdutoCertificados_Numero",
                table: "ProdutoCertificados",
                columns: new[] { "EmpresaId", "ProdutoId", "Numero" },
                unique: true,
                filter: "[ExcluidoEmUtc] IS NULL");

            migrationBuilder.CreateIndex(
                name: "UX_Produtos_Empresa_Nome",
                table: "Produtos",
                columns: new[] { "EmpresaId", "Nome" },
                unique: true,
                filter: "[ExcluidoEmUtc] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ProdutoTamanhos_ProdutoId",
                table: "ProdutoTamanhos",
                column: "ProdutoId");

            migrationBuilder.CreateIndex(
                name: "UX_ProdutoTamanhos_Codigo",
                table: "ProdutoTamanhos",
                columns: new[] { "EmpresaId", "ProdutoId", "Codigo" },
                unique: true,
                filter: "[ExcluidoEmUtc] IS NULL");

            migrationBuilder.CreateIndex(
                name: "UX_ProdutoTamanhos_Nome",
                table: "ProdutoTamanhos",
                columns: new[] { "EmpresaId", "ProdutoId", "Nome" },
                unique: true,
                filter: "[ExcluidoEmUtc] IS NULL");

            migrationBuilder.CreateIndex(
                name: "UX_RegrasNegocio_Empresa",
                table: "RegrasNegocio",
                column: "EmpresaId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RetiradaItens_CertificadoId",
                table: "RetiradaItens",
                column: "CertificadoId");

            migrationBuilder.CreateIndex(
                name: "IX_RetiradaItens_EmpresaId",
                table: "RetiradaItens",
                column: "EmpresaId");

            migrationBuilder.CreateIndex(
                name: "IX_RetiradaItens_ProdutoId",
                table: "RetiradaItens",
                column: "ProdutoId");

            migrationBuilder.CreateIndex(
                name: "IX_RetiradaItens_RetiradaId",
                table: "RetiradaItens",
                column: "RetiradaId");

            migrationBuilder.CreateIndex(
                name: "IX_RetiradaItens_TamanhoId",
                table: "RetiradaItens",
                column: "TamanhoId");

            migrationBuilder.CreateIndex(
                name: "IX_Retiradas_ArmazemId",
                table: "Retiradas",
                column: "ArmazemId");

            migrationBuilder.CreateIndex(
                name: "IX_Retiradas_Empresa_Data",
                table: "Retiradas",
                columns: new[] { "EmpresaId", "DataEntrega" });

            migrationBuilder.CreateIndex(
                name: "IX_Retiradas_FuncionarioId",
                table: "Retiradas",
                column: "FuncionarioId");

            migrationBuilder.CreateIndex(
                name: "IX_SaldosEstoque_ArmazemId",
                table: "SaldosEstoque",
                column: "ArmazemId");

            migrationBuilder.CreateIndex(
                name: "IX_SaldosEstoque_CertificadoId",
                table: "SaldosEstoque",
                column: "CertificadoId");

            migrationBuilder.CreateIndex(
                name: "IX_SaldosEstoque_ProdutoId",
                table: "SaldosEstoque",
                column: "ProdutoId");

            migrationBuilder.CreateIndex(
                name: "IX_SaldosEstoque_TamanhoId",
                table: "SaldosEstoque",
                column: "TamanhoId");

            migrationBuilder.CreateIndex(
                name: "UX_SaldosEstoque_Chave",
                table: "SaldosEstoque",
                columns: new[] { "EmpresaId", "ArmazemId", "ProdutoId", "TamanhoId", "CertificadoId" },
                unique: true,
                filter: "[CertificadoId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_Setores_Empresa_Nome",
                table: "Setores",
                columns: new[] { "EmpresaId", "Nome" },
                unique: true,
                filter: "[ExcluidoEmUtc] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_TempoUsoEpiSnapshots_FuncionarioId",
                table: "TempoUsoEpiSnapshots",
                column: "FuncionarioId");

            migrationBuilder.CreateIndex(
                name: "IX_TempoUsoEpiSnapshots_ProdutoId",
                table: "TempoUsoEpiSnapshots",
                column: "ProdutoId");

            migrationBuilder.CreateIndex(
                name: "UX_TempoUsoEpiSnapshots_Chave",
                table: "TempoUsoEpiSnapshots",
                columns: new[] { "EmpresaId", "FuncionarioId", "ProdutoId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TokensUsuario_EmpresaId",
                table: "TokensUsuario",
                column: "EmpresaId");

            migrationBuilder.CreateIndex(
                name: "UX_TokensUsuario_TokenHash",
                table: "TokensUsuario",
                column: "TokenHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TreinamentoArquivos_EmpresaId",
                table: "TreinamentoArquivos",
                column: "EmpresaId");

            migrationBuilder.CreateIndex(
                name: "IX_TreinamentoArquivos_TreinamentoId",
                table: "TreinamentoArquivos",
                column: "TreinamentoId");

            migrationBuilder.CreateIndex(
                name: "IX_TreinamentoRegistros_Empresa_Data",
                table: "TreinamentoRegistros",
                columns: new[] { "EmpresaId", "DataHora" });

            migrationBuilder.CreateIndex(
                name: "IX_TreinamentoRegistros_FuncionarioId",
                table: "TreinamentoRegistros",
                column: "FuncionarioId");

            migrationBuilder.CreateIndex(
                name: "IX_TreinamentoRegistros_TreinamentoId",
                table: "TreinamentoRegistros",
                column: "TreinamentoId");

            migrationBuilder.CreateIndex(
                name: "IX_Treinamentos_EmpresaId",
                table: "Treinamentos",
                column: "EmpresaId");

            migrationBuilder.CreateIndex(
                name: "IX_TreinamentoVideos_EmpresaId",
                table: "TreinamentoVideos",
                column: "EmpresaId");

            migrationBuilder.CreateIndex(
                name: "IX_TreinamentoVideos_TreinamentoId",
                table: "TreinamentoVideos",
                column: "TreinamentoId");

            migrationBuilder.CreateIndex(
                name: "IX_TrocaItens_EmpresaId",
                table: "TrocaItens",
                column: "EmpresaId");

            migrationBuilder.CreateIndex(
                name: "IX_TrocaItens_ProdutoDevolvidoId",
                table: "TrocaItens",
                column: "ProdutoDevolvidoId");

            migrationBuilder.CreateIndex(
                name: "IX_TrocaItens_ProdutoNovoId",
                table: "TrocaItens",
                column: "ProdutoNovoId");

            migrationBuilder.CreateIndex(
                name: "IX_TrocaItens_TrocaId",
                table: "TrocaItens",
                column: "TrocaId");

            migrationBuilder.CreateIndex(
                name: "IX_Trocas_ArmazemId",
                table: "Trocas",
                column: "ArmazemId");

            migrationBuilder.CreateIndex(
                name: "IX_Trocas_Empresa_Data",
                table: "Trocas",
                columns: new[] { "EmpresaId", "DataHora" });

            migrationBuilder.CreateIndex(
                name: "IX_Trocas_FuncionarioId",
                table: "Trocas",
                column: "FuncionarioId");

            migrationBuilder.CreateIndex(
                name: "IX_WebhookEntregas_EmpresaId",
                table: "WebhookEntregas",
                column: "EmpresaId");

            migrationBuilder.CreateIndex(
                name: "IX_Webhooks_EmpresaId",
                table: "Webhooks",
                column: "EmpresaId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AlertaNotificacaoDestinatarios");

            migrationBuilder.DropTable(
                name: "AlertaNotificacaoProdutos");

            migrationBuilder.DropTable(
                name: "ApiChaves");

            migrationBuilder.DropTable(
                name: "AspNetRoleClaims");

            migrationBuilder.DropTable(
                name: "AspNetUserClaims");

            migrationBuilder.DropTable(
                name: "AspNetUserLogins");

            migrationBuilder.DropTable(
                name: "AspNetUserRoles");

            migrationBuilder.DropTable(
                name: "AspNetUserTokens");

            migrationBuilder.DropTable(
                name: "AuditLogs");

            migrationBuilder.DropTable(
                name: "DevolucaoItens");

            migrationBuilder.DropTable(
                name: "Exportacoes");

            migrationBuilder.DropTable(
                name: "FichasEmitidas");

            migrationBuilder.DropTable(
                name: "FuncionarioProdutosBloqueados");

            migrationBuilder.DropTable(
                name: "FuncionarioTamanhosFixados");

            migrationBuilder.DropTable(
                name: "GrupoProdutos");

            migrationBuilder.DropTable(
                name: "GrupoTreinamentos");

            migrationBuilder.DropTable(
                name: "LogsOperacionais");

            migrationBuilder.DropTable(
                name: "MaquinaCanais");

            migrationBuilder.DropTable(
                name: "ModeloFichaSecoes");

            migrationBuilder.DropTable(
                name: "MovimentacoesEstoque");

            migrationBuilder.DropTable(
                name: "NiveisAcessoPermissoes");

            migrationBuilder.DropTable(
                name: "NiveisAcessoSetores");

            migrationBuilder.DropTable(
                name: "NotificacaoEnvios");

            migrationBuilder.DropTable(
                name: "RegrasNegocio");

            migrationBuilder.DropTable(
                name: "RetiradaItens");

            migrationBuilder.DropTable(
                name: "SaldosEstoque");

            migrationBuilder.DropTable(
                name: "TempoUsoEpiSnapshots");

            migrationBuilder.DropTable(
                name: "TokensUsuario");

            migrationBuilder.DropTable(
                name: "TreinamentoArquivos");

            migrationBuilder.DropTable(
                name: "TreinamentoRegistros");

            migrationBuilder.DropTable(
                name: "TreinamentoVideos");

            migrationBuilder.DropTable(
                name: "TrocaItens");

            migrationBuilder.DropTable(
                name: "WebhookEntregas");

            migrationBuilder.DropTable(
                name: "Webhooks");

            migrationBuilder.DropTable(
                name: "AlertasNotificacao");

            migrationBuilder.DropTable(
                name: "AspNetRoles");

            migrationBuilder.DropTable(
                name: "AspNetUsers");

            migrationBuilder.DropTable(
                name: "Devolucoes");

            migrationBuilder.DropTable(
                name: "Maquinas");

            migrationBuilder.DropTable(
                name: "ModelosFicha");

            migrationBuilder.DropTable(
                name: "NiveisAcesso");

            migrationBuilder.DropTable(
                name: "Retiradas");

            migrationBuilder.DropTable(
                name: "ProdutoCertificados");

            migrationBuilder.DropTable(
                name: "ProdutoTamanhos");

            migrationBuilder.DropTable(
                name: "Treinamentos");

            migrationBuilder.DropTable(
                name: "Trocas");

            migrationBuilder.DropTable(
                name: "Produtos");

            migrationBuilder.DropTable(
                name: "Armazens");

            migrationBuilder.DropTable(
                name: "Funcionarios");

            migrationBuilder.DropTable(
                name: "CentrosCusto");

            migrationBuilder.DropTable(
                name: "Funcoes");

            migrationBuilder.DropTable(
                name: "Grupos");

            migrationBuilder.DropTable(
                name: "Setores");

            migrationBuilder.DropTable(
                name: "Empresas");
        }
    }
}
