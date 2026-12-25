using System.Linq.Expressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using NewWebEpi.Application;
using NewWebEpi.Domain;
using NewWebEpi.Infrastructure.Identity;

namespace NewWebEpi.Infrastructure.Persistence;

public class AppDbContext : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>
{
    private readonly ITenantContext _tenant;
    public AppDbContext(DbContextOptions<AppDbContext> options, ITenantContext tenant) : base(options) { _tenant = tenant; }

    /// <summary>
    /// Empresa usada no filtro global. Nulo apenas em modo bypass explícito (seed/jobs/AdminRC);
    /// sem empresa e sem bypass, cai em Guid.Empty (fail-closed: não retorna nenhuma linha — BUG-100/Sonnet #7).
    /// </summary>
    public Guid? FiltroEmpresaId => _tenant.Bypass ? null : _tenant.EmpresaId ?? Guid.Empty;

    public DbSet<Empresa> Empresas => Set<Empresa>();
    public DbSet<RegraNegocio> RegrasNegocio => Set<RegraNegocio>();
    public DbSet<NivelAcesso> NiveisAcesso => Set<NivelAcesso>();
    public DbSet<NivelAcessoSetor> NiveisAcessoSetores => Set<NivelAcessoSetor>();
    public DbSet<NivelAcessoPermissao> NiveisAcessoPermissoes => Set<NivelAcessoPermissao>();
    public DbSet<TokenUsuario> TokensUsuario => Set<TokenUsuario>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<Exportacao> Exportacoes => Set<Exportacao>();

    public DbSet<Setor> Setores => Set<Setor>();
    public DbSet<Funcao> Funcoes => Set<Funcao>();
    public DbSet<CentroCusto> CentrosCusto => Set<CentroCusto>();
    public DbSet<Funcionario> Funcionarios => Set<Funcionario>();
    public DbSet<FuncionarioTamanhoFixado> FuncionarioTamanhosFixados => Set<FuncionarioTamanhoFixado>();
    public DbSet<FuncionarioProdutoBloqueado> FuncionarioProdutosBloqueados => Set<FuncionarioProdutoBloqueado>();

    public DbSet<Produto> Produtos => Set<Produto>();
    public DbSet<ProdutoTamanho> ProdutoTamanhos => Set<ProdutoTamanho>();
    public DbSet<ProdutoCertificado> ProdutoCertificados => Set<ProdutoCertificado>();
    public DbSet<Armazem> Armazens => Set<Armazem>();
    public DbSet<SaldoEstoque> SaldosEstoque => Set<SaldoEstoque>();
    public DbSet<MovimentacaoEstoque> MovimentacoesEstoque => Set<MovimentacaoEstoque>();

    public DbSet<Grupo> Grupos => Set<Grupo>();
    public DbSet<GrupoProduto> GrupoProdutos => Set<GrupoProduto>();
    public DbSet<Treinamento> Treinamentos => Set<Treinamento>();
    public DbSet<TreinamentoArquivo> TreinamentoArquivos => Set<TreinamentoArquivo>();
    public DbSet<TreinamentoVideo> TreinamentoVideos => Set<TreinamentoVideo>();
    public DbSet<GrupoTreinamento> GrupoTreinamentos => Set<GrupoTreinamento>();
    public DbSet<TreinamentoRegistro> TreinamentoRegistros => Set<TreinamentoRegistro>();
    public DbSet<Maquina> Maquinas => Set<Maquina>();
    public DbSet<MaquinaCanal> MaquinaCanais => Set<MaquinaCanal>();
    public DbSet<LogOperacional> LogsOperacionais => Set<LogOperacional>();

    public DbSet<Retirada> Retiradas => Set<Retirada>();
    public DbSet<RetiradaItem> RetiradaItens => Set<RetiradaItem>();
    public DbSet<Devolucao> Devolucoes => Set<Devolucao>();
    public DbSet<DevolucaoItem> DevolucaoItens => Set<DevolucaoItem>();
    public DbSet<Troca> Trocas => Set<Troca>();
    public DbSet<TrocaItem> TrocaItens => Set<TrocaItem>();
    public DbSet<TempoUsoEpiSnapshot> TempoUsoEpiSnapshots => Set<TempoUsoEpiSnapshot>();

    public DbSet<ModeloFicha> ModelosFicha => Set<ModeloFicha>();
    public DbSet<ModeloFichaSecao> ModeloFichaSecoes => Set<ModeloFichaSecao>();
    public DbSet<FichaEmitida> FichasEmitidas => Set<FichaEmitida>();

    public DbSet<AlertaNotificacao> AlertasNotificacao => Set<AlertaNotificacao>();
    public DbSet<AlertaNotificacaoProduto> AlertaNotificacaoProdutos => Set<AlertaNotificacaoProduto>();
    public DbSet<AlertaNotificacaoDestinatario> AlertaNotificacaoDestinatarios => Set<AlertaNotificacaoDestinatario>();
    public DbSet<NotificacaoEnvio> NotificacaoEnvios => Set<NotificacaoEnvio>();
    public DbSet<ApiChave> ApiChaves => Set<ApiChave>();
    public DbSet<Webhook> Webhooks => Set<Webhook>();
    public DbSet<WebhookEntrega> WebhookEntregas => Set<WebhookEntrega>();

    public DbSet<FuncionarioBiometria> FuncionarioBiometrias => Set<FuncionarioBiometria>();
    public DbSet<ConfiguracaoBiometria> ConfiguracoesBiometria => Set<ConfiguracaoBiometria>();
    public DbSet<PontoEntrega> PontosEntrega => Set<PontoEntrega>();
    public DbSet<EntregaPendente> EntregasPendentes => Set<EntregaPendente>();
    public DbSet<EntregaPendenteItem> EntregaPendenteItens => Set<EntregaPendenteItem>();
    public DbSet<VerificacaoFacial> VerificacoesFaciais => Set<VerificacaoFacial>();
    public DbSet<ConfirmacaoEntrega> ConfirmacoesEntrega => Set<ConfirmacaoEntrega>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<decimal>().HavePrecision(18, 4);
        configurationBuilder.Properties<decimal?>().HavePrecision(18, 4);
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        b.Entity<Empresa>(e =>
        {
            e.ToTable("Empresas");
            e.HasIndex(x => x.Slug).IsUnique().HasDatabaseName("UX_Empresas_Slug");
            e.HasIndex(x => x.Cnpj).IsUnique().HasDatabaseName("UX_Empresas_Cnpj");
            e.Property(x => x.Slug).HasMaxLength(40).IsUnicode(false);
            e.Property(x => x.Cnpj).HasMaxLength(14).IsFixedLength().IsUnicode(false);
            e.Property(x => x.Cep).HasMaxLength(8).IsFixedLength().IsUnicode(false);
            e.Property(x => x.Estado).HasMaxLength(2).IsFixedLength().IsUnicode(false);
            e.Property(x => x.NomeFantasia).HasMaxLength(150);
            e.Property(x => x.RazaoSocial).HasMaxLength(200);
            e.Property(x => x.Cidade).HasMaxLength(100);
            e.Property(x => x.Bairro).HasMaxLength(100);
            e.Property(x => x.Logradouro).HasMaxLength(150);
        });

        b.Entity<ApplicationUser>(e =>
        {
            e.ToTable("AspNetUsers");
            e.Property(x => x.NomeExibicao).HasMaxLength(150);
            e.HasIndex(x => new { x.EmpresaId, x.NormalizedEmail })
                .IsUnique()
                .HasFilter("[EmpresaId] IS NOT NULL AND [NormalizedEmail] IS NOT NULL")
                .HasDatabaseName("UX_AspNetUsers_Empresa_Email");
            e.HasIndex(x => x.EmpresaId).HasDatabaseName("IX_AspNetUsers_EmpresaId");
        });

        b.Entity<RegraNegocio>(e =>
        {
            e.HasIndex(x => x.EmpresaId).IsUnique().HasDatabaseName("UX_RegrasNegocio_Empresa");
        });

        b.Entity<NivelAcesso>(e =>
        {
            e.Property(x => x.Nome).HasMaxLength(100);
            e.HasIndex(x => new { x.EmpresaId, x.Nome }).IsUnique().HasFilter("[ExcluidoEmUtc] IS NULL").HasDatabaseName("UX_NiveisAcesso_Empresa_Nome");
            e.HasMany(x => x.Setores).WithOne().HasForeignKey(x => x.NivelAcessoId).OnDelete(DeleteBehavior.ClientNoAction);
            e.HasMany(x => x.Permissoes).WithOne().HasForeignKey(x => x.NivelAcessoId).OnDelete(DeleteBehavior.ClientNoAction);
            e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.NoAction);
        });
        b.Entity<NivelAcessoSetor>(e => { e.HasKey(x => new { x.EmpresaId, x.NivelAcessoId, x.SetorId }); e.ToTable("NiveisAcessoSetores"); e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.NoAction); });
        b.Entity<NivelAcessoPermissao>(e => { e.HasKey(x => new { x.EmpresaId, x.NivelAcessoId, x.Entidade }); e.ToTable("NiveisAcessoPermissoes"); e.Property(x => x.Entidade).HasMaxLength(60); e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.NoAction); });

        b.Entity<TokenUsuario>(e =>
        {
            e.Property(x => x.TokenHash).HasMaxLength(128).IsUnicode(false);
            e.HasIndex(x => x.TokenHash).IsUnique().HasDatabaseName("UX_TokensUsuario_TokenHash");
            e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.NoAction);
        });

        b.Entity<AuditLog>(e =>
        {
            e.Property(x => x.Acao).HasMaxLength(40);
            e.Property(x => x.Entidade).HasMaxLength(80);
            e.Property(x => x.Origem).HasMaxLength(30);
            e.HasIndex(x => new { x.EmpresaId, x.CriadoEmUtc }).HasDatabaseName("IX_AuditLogs_Empresa_Data");
            // AdminRC audita com EmpresaId = Guid.Empty (escopo plataforma), sem empresa correspondente.
        });

        b.Entity<Exportacao>(e =>
        {
            e.Property(x => x.Tipo).HasMaxLength(80);
            e.HasIndex(x => new { x.EmpresaId, x.CriadoEmUtc }).HasDatabaseName("IX_Exportacoes_Empresa_Data");
            e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.NoAction);
        });

        b.Entity<Setor>(e =>
        {
            e.Property(x => x.Nome).HasMaxLength(100);
            e.HasIndex(x => new { x.EmpresaId, x.Nome }).IsUnique().HasFilter("[ExcluidoEmUtc] IS NULL").HasDatabaseName("UX_Setores_Empresa_Nome");
            e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.NoAction);
        });
        b.Entity<Funcao>(e =>
        {
            e.Property(x => x.Nome).HasMaxLength(120);
            e.HasIndex(x => new { x.EmpresaId, x.Nome }).IsUnique().HasFilter("[ExcluidoEmUtc] IS NULL").HasDatabaseName("UX_Funcoes_Empresa_Nome");
            e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.NoAction);
        });
        b.Entity<CentroCusto>(e =>
        {
            e.Property(x => x.Nome).HasMaxLength(100);
            e.Property(x => x.Codigo).HasMaxLength(50);
            e.HasIndex(x => new { x.EmpresaId, x.Nome }).IsUnique().HasFilter("[ExcluidoEmUtc] IS NULL").HasDatabaseName("UX_CentrosCusto_Empresa_Nome");
            e.HasIndex(x => new { x.EmpresaId, x.Codigo }).IsUnique().HasFilter("[Codigo] IS NOT NULL AND [ExcluidoEmUtc] IS NULL").HasDatabaseName("UX_CentrosCusto_Empresa_Codigo");
            e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.NoAction);
        });
        b.Entity<Funcionario>(e =>
        {
            e.Property(x => x.Nome).HasMaxLength(150);
            e.Property(x => x.Matricula).HasMaxLength(40);
            e.Property(x => x.Email).HasMaxLength(150);
            e.HasIndex(x => new { x.EmpresaId, x.Matricula }).IsUnique().HasFilter("[ExcluidoEmUtc] IS NULL").HasDatabaseName("UX_Funcionarios_Empresa_Matricula");
            e.HasIndex(x => new { x.EmpresaId, x.SetorId }).HasDatabaseName("IX_Funcionarios_Empresa_Setor");
            e.HasIndex(x => new { x.EmpresaId, x.GrupoId }).HasDatabaseName("IX_Funcionarios_Empresa_Grupo");
            e.HasOne(x => x.Setor).WithMany().HasForeignKey(x => x.SetorId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne(x => x.Funcao).WithMany().HasForeignKey(x => x.FuncaoId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne(x => x.CentroCusto).WithMany().HasForeignKey(x => x.CentroCustoId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne(x => x.CentroCusto2).WithMany().HasForeignKey(x => x.CentroCusto2Id).OnDelete(DeleteBehavior.NoAction);
            e.HasOne(x => x.Grupo).WithMany().HasForeignKey(x => x.GrupoId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.NoAction);
        });
        b.Entity<FuncionarioTamanhoFixado>(e =>
        {
            e.ToTable("FuncionarioTamanhosFixados");
            e.HasKey(x => new { x.EmpresaId, x.FuncionarioId, x.ProdutoId });
            e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.NoAction);
        });
        b.Entity<FuncionarioProdutoBloqueado>(e =>
        {
            e.ToTable("FuncionarioProdutosBloqueados");
            e.HasKey(x => new { x.EmpresaId, x.FuncionarioId, x.ProdutoId });
            e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.NoAction);
        });

        b.Entity<Produto>(e =>
        {
            e.Property(x => x.Nome).HasMaxLength(150);
            e.Property(x => x.UnidadeMedida).HasMaxLength(20);
            e.Property(x => x.ImagemStorageKey).HasMaxLength(300);
            e.Property(x => x.ImagemContentType).HasMaxLength(60);
            e.Property(x => x.ImagemSha256).HasMaxLength(64).IsUnicode(false);
            e.HasIndex(x => new { x.EmpresaId, x.Nome }).IsUnique().HasFilter("[ExcluidoEmUtc] IS NULL").HasDatabaseName("UX_Produtos_Empresa_Nome");
            e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.NoAction);
        });
        b.Entity<ProdutoTamanho>(e =>
        {
            e.Property(x => x.Nome).HasMaxLength(40);
            e.Property(x => x.Codigo).HasMaxLength(40);
            e.HasIndex(x => new { x.EmpresaId, x.ProdutoId, x.Nome }).IsUnique().HasFilter("[ExcluidoEmUtc] IS NULL").HasDatabaseName("UX_ProdutoTamanhos_Nome");
            e.HasIndex(x => new { x.EmpresaId, x.ProdutoId, x.Codigo }).IsUnique().HasFilter("[ExcluidoEmUtc] IS NULL").HasDatabaseName("UX_ProdutoTamanhos_Codigo");
            e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne<Produto>().WithMany(p => p.Tamanhos).HasForeignKey(x => x.ProdutoId).OnDelete(DeleteBehavior.NoAction);
        });
        b.Entity<ProdutoCertificado>(e =>
        {
            e.Property(x => x.Nome).HasMaxLength(100);
            e.Property(x => x.Numero).HasMaxLength(60);
            e.HasIndex(x => new { x.EmpresaId, x.ProdutoId, x.Numero }).IsUnique().HasFilter("[ExcluidoEmUtc] IS NULL").HasDatabaseName("UX_ProdutoCertificados_Numero");
            e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne<Produto>().WithMany(p => p.Certificados).HasForeignKey(x => x.ProdutoId).OnDelete(DeleteBehavior.NoAction);
        });
        b.Entity<Armazem>(e =>
        {
            e.Property(x => x.Nome).HasMaxLength(120);
            e.HasIndex(x => new { x.EmpresaId, x.Nome }).IsUnique().HasFilter("[ExcluidoEmUtc] IS NULL").HasDatabaseName("UX_Armazens_Empresa_Nome");
            e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.NoAction);
        });
        b.Entity<SaldoEstoque>(e =>
        {
            e.Property(x => x.RowVersion).IsRowVersion();
            e.ToTable("SaldosEstoque", t => t.HasCheckConstraint("CK_SaldosEstoque_Quantidade", "[Quantidade] >= 0"));
            // BUG-108: sem filtro — no SQL Server o índice único sem filtro já permite no máximo
            // 1 linha NULL; o filtro antigo excluía saldos sem CA da garantia de unicidade.
            e.HasIndex(x => new { x.EmpresaId, x.ArmazemId, x.ProdutoId, x.TamanhoId, x.CertificadoId }).IsUnique().HasDatabaseName("UX_SaldosEstoque_Chave");
            e.HasOne(x => x.Armazem).WithMany().HasForeignKey(x => x.ArmazemId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne(x => x.Produto).WithMany().HasForeignKey(x => x.ProdutoId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne(x => x.Tamanho).WithMany().HasForeignKey(x => x.TamanhoId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne(x => x.Certificado).WithMany().HasForeignKey(x => x.CertificadoId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.NoAction);
        });
        b.Entity<MovimentacaoEstoque>(e =>
        {
            e.HasIndex(x => new { x.EmpresaId, x.CriadoEmUtc }).HasDatabaseName("IX_MovimentacoesEstoque_Empresa_Data");
            e.HasIndex(x => new { x.EmpresaId, x.ArmazemId, x.ProdutoId }).HasDatabaseName("IX_MovimentacoesEstoque_Chave");
            e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.NoAction);
        });

        b.Entity<Grupo>(e =>
        {
            e.Property(x => x.Nome).HasMaxLength(100);
            e.HasIndex(x => new { x.EmpresaId, x.Nome }).IsUnique().HasFilter("[ExcluidoEmUtc] IS NULL").HasDatabaseName("UX_Grupos_Empresa_Nome");
            e.HasMany(x => x.Produtos).WithOne().HasForeignKey(x => x.GrupoId).OnDelete(DeleteBehavior.ClientNoAction);
            e.HasMany(x => x.Treinamentos).WithOne().HasForeignKey(x => x.GrupoId).OnDelete(DeleteBehavior.ClientNoAction);
            e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.NoAction);
        });
        b.Entity<GrupoProduto>(e =>
        {
            e.ToTable("GrupoProdutos");
            e.HasKey(x => new { x.EmpresaId, x.GrupoId, x.ProdutoId });
            e.ToTable("GrupoProdutos", t => { t.HasCheckConstraint("CK_GrupoProdutos_Quantidade", "[Quantidade] >= 1"); t.HasCheckConstraint("CK_GrupoProdutos_Periodo", "[PeriodoDias] >= 1"); });
            e.HasOne(x => x.Produto).WithMany().HasForeignKey(x => x.ProdutoId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.NoAction);
        });
        b.Entity<Treinamento>(e =>
        {
            e.Property(x => x.Nome).HasMaxLength(150);
            e.Property(x => x.Descricao).HasMaxLength(1000);
            e.HasMany(x => x.Arquivos).WithOne().HasForeignKey(x => x.TreinamentoId).OnDelete(DeleteBehavior.ClientNoAction);
            e.HasMany(x => x.Videos).WithOne().HasForeignKey(x => x.TreinamentoId).OnDelete(DeleteBehavior.ClientNoAction);
            e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.NoAction);
        });
        b.Entity<TreinamentoArquivo>(e =>
        {
            e.Property(x => x.NomeOriginal).HasMaxLength(200);
            e.Property(x => x.StorageKey).HasMaxLength(300);
            e.Property(x => x.ContentType).HasMaxLength(80);
            e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.NoAction);
        });
        b.Entity<TreinamentoVideo>(e =>
        {
            e.Property(x => x.NomeOriginal).HasMaxLength(200);
            e.Property(x => x.StorageKey).HasMaxLength(300);
            e.Property(x => x.ContentType).HasMaxLength(80);
            e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.NoAction);
        });
        b.Entity<GrupoTreinamento>(e =>
        {
            e.ToTable("GrupoTreinamentos");
            e.HasKey(x => new { x.EmpresaId, x.GrupoId, x.TreinamentoId });
            e.HasOne(x => x.Treinamento).WithMany().HasForeignKey(x => x.TreinamentoId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.NoAction);
        });
        b.Entity<TreinamentoRegistro>(e =>
        {
            e.HasIndex(x => new { x.EmpresaId, x.DataHora }).HasDatabaseName("IX_TreinamentoRegistros_Empresa_Data");
            e.HasOne(x => x.Treinamento).WithMany().HasForeignKey(x => x.TreinamentoId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne(x => x.Funcionario).WithMany().HasForeignKey(x => x.FuncionarioId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.NoAction);
        });
        b.Entity<Maquina>(e =>
        {
            e.Property(x => x.Nome).HasMaxLength(120);
            e.Property(x => x.Codigo).HasMaxLength(4).IsUnicode(false);
            e.Property(x => x.VersaoApp).HasMaxLength(30);
            e.HasIndex(x => new { x.EmpresaId, x.Codigo }).IsUnique().HasFilter("[ExcluidoEmUtc] IS NULL").HasDatabaseName("UX_Maquinas_Empresa_Codigo");
            e.HasMany(x => x.Canais).WithOne().HasForeignKey(x => x.MaquinaId).OnDelete(DeleteBehavior.ClientNoAction);
            e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.NoAction);
        });
        b.Entity<MaquinaCanal>(e =>
        {
            e.HasIndex(x => new { x.EmpresaId, x.MaquinaId, x.NumeroCanal }).IsUnique().HasDatabaseName("UX_MaquinaCanais_Canal");
            e.HasOne(x => x.Produto).WithMany().HasForeignKey(x => x.ProdutoId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne(x => x.Tamanho).WithMany().HasForeignKey(x => x.TamanhoId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.NoAction);
        });
        b.Entity<LogOperacional>(e =>
        {
            e.Property(x => x.Categoria).HasMaxLength(60);
            e.Property(x => x.Acao).HasMaxLength(80);
            e.Property(x => x.Titulo).HasMaxLength(150);
            e.HasIndex(x => new { x.EmpresaId, x.CriadoEmUtc }).HasDatabaseName("IX_LogsOperacionais_Empresa_Data");
            e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.NoAction);
        });

        b.Entity<Retirada>(e =>
        {
            e.Property(x => x.TipoEntrega).HasMaxLength(40);
            e.Property(x => x.StatusAprovacao).HasMaxLength(40);
            e.Property(x => x.RowVersion).IsRowVersion();
            e.HasIndex(x => new { x.EmpresaId, x.DataEntrega }).HasDatabaseName("IX_Retiradas_Empresa_Data");
            e.HasIndex(x => new { x.EmpresaId, x.ChaveIdempotencia }).IsUnique().HasFilter("[ChaveIdempotencia] IS NOT NULL").HasDatabaseName("UX_Retiradas_Idempotencia");
            e.HasMany(x => x.Itens).WithOne().HasForeignKey(x => x.RetiradaId).OnDelete(DeleteBehavior.ClientNoAction);
            e.HasOne(x => x.Funcionario).WithMany().HasForeignKey(x => x.FuncionarioId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne(x => x.Armazem).WithMany().HasForeignKey(x => x.ArmazemId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.NoAction);
        });
        b.Entity<RetiradaItem>(e =>
        {
            e.HasOne(x => x.Produto).WithMany().HasForeignKey(x => x.ProdutoId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne(x => x.Tamanho).WithMany().HasForeignKey(x => x.TamanhoId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne(x => x.Certificado).WithMany().HasForeignKey(x => x.CertificadoId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.NoAction);
        });
        b.Entity<Devolucao>(e =>
        {
            e.Property(x => x.RowVersion).IsRowVersion();
            e.HasIndex(x => new { x.EmpresaId, x.DataHora }).HasDatabaseName("IX_Devolucoes_Empresa_Data");
            e.HasIndex(x => new { x.EmpresaId, x.ChaveIdempotencia }).IsUnique().HasFilter("[ChaveIdempotencia] IS NOT NULL").HasDatabaseName("UX_Devolucoes_Idempotencia");
            e.HasMany(x => x.Itens).WithOne().HasForeignKey(x => x.DevolucaoId).OnDelete(DeleteBehavior.ClientNoAction);
            e.HasOne(x => x.Funcionario).WithMany().HasForeignKey(x => x.FuncionarioId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne(x => x.Armazem).WithMany().HasForeignKey(x => x.ArmazemId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.NoAction);
        });
        b.Entity<DevolucaoItem>(e =>
        {
            e.HasOne(x => x.Produto).WithMany().HasForeignKey(x => x.ProdutoId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne(x => x.Tamanho).WithMany().HasForeignKey(x => x.TamanhoId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.NoAction);
        });
        b.Entity<Troca>(e =>
        {
            e.Property(x => x.RowVersion).IsRowVersion();
            e.HasIndex(x => new { x.EmpresaId, x.DataHora }).HasDatabaseName("IX_Trocas_Empresa_Data");
            e.HasIndex(x => new { x.EmpresaId, x.ChaveIdempotencia }).IsUnique().HasFilter("[ChaveIdempotencia] IS NOT NULL").HasDatabaseName("UX_Trocas_Idempotencia");
            e.HasMany(x => x.Itens).WithOne().HasForeignKey(x => x.TrocaId).OnDelete(DeleteBehavior.ClientNoAction);
            e.HasOne(x => x.Funcionario).WithMany().HasForeignKey(x => x.FuncionarioId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne(x => x.Armazem).WithMany().HasForeignKey(x => x.ArmazemId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.NoAction);
        });
        b.Entity<TrocaItem>(e =>
        {
            e.HasOne(x => x.ProdutoDevolvido).WithMany().HasForeignKey(x => x.ProdutoDevolvidoId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne(x => x.ProdutoNovo).WithMany().HasForeignKey(x => x.ProdutoNovoId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.NoAction);
        });
        b.Entity<TempoUsoEpiSnapshot>(e =>
        {
            e.HasIndex(x => new { x.EmpresaId, x.FuncionarioId, x.ProdutoId }).IsUnique().HasDatabaseName("UX_TempoUsoEpiSnapshots_Chave");
            e.HasOne(x => x.Funcionario).WithMany().HasForeignKey(x => x.FuncionarioId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne(x => x.Produto).WithMany().HasForeignKey(x => x.ProdutoId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.NoAction);
        });

        b.Entity<ModeloFicha>(e =>
        {
            e.Property(x => x.Nome).HasMaxLength(120);
            e.Property(x => x.Titulo).HasMaxLength(150);
            e.Property(x => x.Pagina).HasMaxLength(10);
            e.Property(x => x.Orientacao).HasMaxLength(20);
            e.Property(x => x.CorPrimaria).HasMaxLength(20);
            e.Property(x => x.CorSecundaria).HasMaxLength(20);
            e.Property(x => x.Fonte).HasMaxLength(60);
            e.HasIndex(x => new { x.EmpresaId, x.Nome }).IsUnique().HasFilter("[ExcluidoEmUtc] IS NULL").HasDatabaseName("UX_ModelosFicha_Empresa_Nome");
            e.HasIndex(x => new { x.EmpresaId, x.Padrao }).IsUnique().HasFilter("[Padrao] = 1 AND [ExcluidoEmUtc] IS NULL").HasDatabaseName("UX_ModelosFicha_Empresa_Padrao");
            e.HasMany(x => x.Secoes).WithOne().HasForeignKey(x => x.ModeloId).OnDelete(DeleteBehavior.ClientNoAction);
            e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.NoAction);
        });
        b.Entity<ModeloFichaSecao>(e =>
        {
            e.HasIndex(x => new { x.EmpresaId, x.ModeloId, x.Ordem }).IsUnique().HasDatabaseName("UX_ModeloFichaSecoes_Ordem");
            e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.NoAction);
        });
        b.Entity<FichaEmitida>(e =>
        {
            e.Property(x => x.CodigoVerificacao).HasMaxLength(24).IsUnicode(false);
            e.Property(x => x.HashSha256).HasMaxLength(64).IsUnicode(false);
            e.Property(x => x.StorageKey).HasMaxLength(300);
            e.HasIndex(x => new { x.EmpresaId, x.CodigoVerificacao }).IsUnique().HasDatabaseName("UX_FichasEmitidas_Codigo");
            e.HasOne(x => x.Funcionario).WithMany().HasForeignKey(x => x.FuncionarioId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.NoAction);
        });

        b.Entity<AlertaNotificacao>(e =>
        {
            e.Property(x => x.Nome).HasMaxLength(120);
            e.HasMany(x => x.Produtos).WithOne().HasForeignKey(x => x.AlertaId).OnDelete(DeleteBehavior.ClientNoAction);
            e.HasMany(x => x.Destinatarios).WithOne().HasForeignKey(x => x.AlertaId).OnDelete(DeleteBehavior.ClientNoAction);
            e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.NoAction);
        });
        b.Entity<AlertaNotificacaoProduto>(e =>
        {
            e.ToTable("AlertaNotificacaoProdutos");
            e.HasKey(x => new { x.EmpresaId, x.AlertaId, x.ProdutoId });
            e.HasOne(x => x.Produto).WithMany().HasForeignKey(x => x.ProdutoId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.NoAction);
        });
        b.Entity<AlertaNotificacaoDestinatario>(e =>
        {
            e.ToTable("AlertaNotificacaoDestinatarios");
            e.HasKey(x => new { x.EmpresaId, x.AlertaId, x.Email });
            e.Property(x => x.Email).HasMaxLength(150);
            e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.NoAction);
        });
        b.Entity<NotificacaoEnvio>(e =>
        {
            e.Property(x => x.Assunto).HasMaxLength(200);
            e.Property(x => x.Tipo).HasMaxLength(40);
            e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.NoAction);
        });
        b.Entity<ApiChave>(e =>
        {
            e.Property(x => x.Nome).HasMaxLength(100);
            e.Property(x => x.Prefixo).HasMaxLength(20).IsUnicode(false);
            e.Property(x => x.ChaveHash).HasMaxLength(64).IsUnicode(false);
            e.HasIndex(x => new { x.EmpresaId, x.ChaveHash }).IsUnique().HasDatabaseName("UX_ApiChaves_Hash");
            e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.NoAction);
        });
        b.Entity<Webhook>(e =>
        {
            e.Property(x => x.Nome).HasMaxLength(100);
            e.Property(x => x.Url).HasMaxLength(500);
            e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.NoAction);
        });
        b.Entity<WebhookEntrega>(e =>
        {
            e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.NoAction);
        });

        b.Entity<FuncionarioBiometria>(e =>
        {
            e.ToTable("FuncionarioBiometrias");
            e.Property(x => x.Engine).HasMaxLength(80);
            e.Property(x => x.ModeloVersao).HasMaxLength(60);
            e.Property(x => x.ConsentimentoVersao).HasMaxLength(30);
            e.Property(x => x.RevogadoMotivo).HasMaxLength(300);
            e.HasIndex(x => new { x.EmpresaId, x.FuncionarioId }).IsUnique().HasFilter("[Status] = 1").HasDatabaseName("UX_FuncionarioBiometrias_Ativa");
            e.HasIndex(x => new { x.EmpresaId, x.FuncionarioId, x.Status }).HasDatabaseName("IX_FuncionarioBiometrias_Funcionario");
            e.HasOne<Funcionario>().WithMany().HasForeignKey(x => x.FuncionarioId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.NoAction);
        });
        b.Entity<ConfiguracaoBiometria>(e =>
        {
            e.ToTable("ConfiguracoesBiometria");
            e.HasIndex(x => x.EmpresaId).IsUnique().HasDatabaseName("UX_ConfiguracoesBiometria_Empresa");
            e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.NoAction);
        });
        b.Entity<PontoEntrega>(e =>
        {
            e.ToTable("PontosEntrega");
            e.Property(x => x.Nome).HasMaxLength(120);
            e.Property(x => x.TokenHash).HasMaxLength(64).IsUnicode(false);
            e.Property(x => x.CodigoPareamentoHash).HasMaxLength(64).IsUnicode(false);
            e.HasIndex(x => new { x.EmpresaId, x.Nome }).IsUnique().HasFilter("[RevogadoEmUtc] IS NULL").HasDatabaseName("UX_PontosEntrega_Empresa_Nome");
            e.HasIndex(x => x.TokenHash).HasFilter("[TokenHash] IS NOT NULL").HasDatabaseName("IX_PontosEntrega_TokenHash");
            e.HasIndex(x => x.CodigoPareamentoHash).HasFilter("[CodigoPareamentoHash] IS NOT NULL").HasDatabaseName("IX_PontosEntrega_CodigoPareamento");
            e.HasOne<Armazem>().WithMany().HasForeignKey(x => x.ArmazemId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.NoAction);
        });
        b.Entity<EntregaPendente>(e =>
        {
            e.ToTable("EntregasPendentes");
            e.Property(x => x.Observacao).HasMaxLength(500);
            e.Property(x => x.TentativasFallback).HasDefaultValue(0);
            e.Property(x => x.RowVersion).IsRowVersion();
            e.HasIndex(x => new { x.EmpresaId, x.PontoEntregaId, x.Status }).HasDatabaseName("IX_EntregasPendentes_Posto_Status");
            e.HasIndex(x => new { x.EmpresaId, x.Status, x.ExpiraEmUtc }).HasDatabaseName("IX_EntregasPendentes_Empresa_Expira");
            e.HasMany(x => x.Itens).WithOne().HasForeignKey(x => x.EntregaId).OnDelete(DeleteBehavior.ClientNoAction);
            e.HasOne(x => x.Funcionario).WithMany().HasForeignKey(x => x.FuncionarioId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne(x => x.Armazem).WithMany().HasForeignKey(x => x.ArmazemId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne(x => x.PontoEntrega).WithMany().HasForeignKey(x => x.PontoEntregaId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.NoAction);
        });
        b.Entity<EntregaPendenteItem>(e =>
        {
            e.ToTable("EntregaPendenteItens");
            e.HasIndex(x => new { x.EmpresaId, x.EntregaId }).HasDatabaseName("IX_EntregaPendenteItens_Entrega");
            e.HasOne(x => x.Produto).WithMany().HasForeignKey(x => x.ProdutoId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne(x => x.Tamanho).WithMany().HasForeignKey(x => x.TamanhoId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne(x => x.Certificado).WithMany().HasForeignKey(x => x.CertificadoId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.NoAction);
        });
        b.Entity<VerificacaoFacial>(e =>
        {
            e.ToTable("VerificacoesFaciais");
            e.Property(x => x.Motivo).HasMaxLength(200);
            e.Property(x => x.Engine).HasMaxLength(80);
            e.Property(x => x.ModeloVersao).HasMaxLength(60);
            e.HasIndex(x => x.DesafioId).IsUnique().HasDatabaseName("UX_VerificacoesFaciais_Desafio");
            e.HasIndex(x => new { x.EmpresaId, x.EntregaId }).HasDatabaseName("IX_VerificacoesFaciais_Entrega");
            e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.NoAction);
        });
        b.Entity<ConfirmacaoEntrega>(e =>
        {
            e.ToTable("ConfirmacoesEntrega");
            e.Property(x => x.CodigoVerificacao).HasMaxLength(24).IsUnicode(false);
            e.Property(x => x.SupervisorNome).HasMaxLength(150);
            e.Property(x => x.MotivoFallback).HasMaxLength(500);
            e.Property(x => x.Ip).HasMaxLength(64);
            e.Property(x => x.UserAgent).HasMaxLength(250);
            e.HasIndex(x => new { x.EmpresaId, x.EntregaId }).IsUnique().HasDatabaseName("UX_ConfirmacoesEntrega_Entrega");
            e.HasIndex(x => new { x.EmpresaId, x.RetiradaId }).IsUnique().HasDatabaseName("UX_ConfirmacoesEntrega_Retirada");
            e.HasIndex(x => new { x.EmpresaId, x.CodigoVerificacao }).IsUnique().HasDatabaseName("UX_ConfirmacoesEntrega_Codigo");
            e.HasIndex(x => new { x.EmpresaId, x.ConfirmadoEmUtc }).HasDatabaseName("IX_ConfirmacoesEntrega_Empresa_Data");
            e.HasOne<Empresa>().WithMany().HasForeignKey(x => x.EmpresaId).OnDelete(DeleteBehavior.NoAction);
        });

        // Filtros globais: tenant + soft delete.
        foreach (var entityType in b.Model.GetEntityTypes())
        {
            if (entityType.BaseType != null) continue;
            var clr = entityType.ClrType;
            var isTenant = typeof(ITenantEntity).IsAssignableFrom(clr);
            var isSoft = typeof(ISoftDeletable).IsAssignableFrom(clr);
            if (!isTenant && !isSoft) continue;

            var p = Expression.Parameter(clr, "e");
            Expression? body = null;
            if (isTenant)
            {
                var prop = Expression.Property(p, nameof(ITenantEntity.EmpresaId));
                var tenantProp = Expression.Property(Expression.Constant(this), nameof(FiltroEmpresaId));
                var cond = Expression.OrElse(
                    Expression.Equal(tenantProp, Expression.Constant(null, typeof(Guid?))),
                    Expression.Equal(Expression.Convert(prop, typeof(Guid?)), tenantProp));
                body = cond;
            }
            if (isSoft)
            {
                var softProp = Expression.Property(p, nameof(ISoftDeletable.ExcluidoEmUtc));
                var cond2 = Expression.Equal(softProp, Expression.Constant(null, typeof(DateTimeOffset?)));
                body = body == null ? cond2 : Expression.AndAlso(body, cond2);
            }
            b.Entity(clr).HasQueryFilter(Expression.Lambda(body!, p));
        }
    }
}
