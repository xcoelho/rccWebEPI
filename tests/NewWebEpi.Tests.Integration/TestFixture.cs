using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Identity;
using Xunit;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NewWebEpi.Application;
using NewWebEpi.Domain;
using NewWebEpi.Infrastructure.Identity;
using NewWebEpi.Infrastructure.Persistence;
using NewWebEpi.Infrastructure.Services;
using Testcontainers.MsSql;

namespace NewWebEpi.Tests.Integration;

public sealed class TesteTenantContext : ITenantContext
{
    public Guid? EmpresaId { get; private set; }
    public string? Slug { get; private set; }
    public string? NomeEmpresa { get; private set; }
    public string? LogoStorageKey { get; private set; }
    public bool Bypass { get; private set; }
    public IReadOnlyCollection<Guid>? SetoresPermitidos { get; private set; }
    public void DefinirEmpresa(Guid id, string slug, string nome, string? logoKey)
    {
        EmpresaId = id; Slug = slug; NomeEmpresa = nome; LogoStorageKey = logoKey;
    }
    public void DefinirSetoresPermitidos(IReadOnlyCollection<Guid>? setores) => SetoresPermitidos = setores;
    public void DefinirBypass(bool bypass) => Bypass = bypass;
}

public sealed class TesteCurrentUser : ICurrentUser
{
    public Guid? Id { get; set; }
    public string? Nome { get; set; } = "Teste Integração";
    public string? Email { get; set; } = "teste@local";
    public bool IsAdminRC { get; set; }
    public bool IsAuthenticated => Id.HasValue;
    public Guid? FuncionarioId { get; set; }
    public Guid? NivelAcessoId { get; set; }
    public string? Ip { get; set; } = "127.0.0.1";
    public string? UserAgent { get; set; } = "xUnit";
}

public sealed class TesteNotificacaoService : INotificacaoService
{
    public Task<int> DispararAsync(Guid empresaId, TipoAlerta tipo, string? contexto = null, CancellationToken ct = default, Guid? alertaId = null, bool ignorarDedup = false)
        => Task.FromResult(0);
}

public sealed class TesteJobScheduler : IJobScheduler
{
    public void AgendarExportacao(Guid exportacaoId) { }
    public void AgendarLoteFichas(Guid exportacaoId) { }
    public void AgendarCalculoUso(Guid empresaId) { }
    public void AgendarNotificacoes(Guid empresaId, TipoAlerta tipo) { }
    public void AgendarWebhook(Guid entregaId) { }
}

/// <summary>Protetor de segredo de teste (identidade): webhook de teste usa segredo vazio.</summary>
public sealed class TesteSecretProtector : ISecretProtector
{
    public string Protect(string segredo) => segredo;
    public string Unprotect(string protegido) => protegido;
}

/// <summary>Stub mínimo: só satisfaz o grafo do ExportacaoJobs nos testes de jobs (sem exportar).</summary>
public sealed class TesteExportService : IExportService
{
    public byte[] Gerar(ExportTable tabela, TipoExportacao formato) => Array.Empty<byte>();
    public string ContentType(TipoExportacao formato) => "text/csv";
    public string Extensao(TipoExportacao formato) => ".csv";
}

public sealed class TesteTemplateProtector : IBiometriaTemplateProtector
{
    public string Protect(string template) => "test:" + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(template));
    public string Unprotect(string protegido)
    {
        if (string.IsNullOrWhiteSpace(protegido) || !protegido.StartsWith("test:", StringComparison.Ordinal))
            throw new System.Security.Cryptography.CryptographicException("Template inválido.");
        return System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(protegido["test:".Length..]));
    }
}

/// <summary>
/// Fixture compartilhada: SQL Server real via Testcontainers, migrations aplicadas,
/// RLS/triggers aplicados e seed completo (empresas A e B).
/// Uso de conexão: se a variável NEWWEBEPI_TEST_CONNSTR estiver definida, ela é usada
/// (ex.: container newwebepi-mssql já rodando em 127.0.0.1:14330).
/// </summary>
public sealed class SqlServerFixture : IAsyncLifetime
{
    private MsSqlContainer? _container;
    public string ConnectionString { get; private set; } = "";
    public ServiceProvider Provider { get; private set; } = null!;
    public string StorageRoot { get; private set; } = "";

    public async Task InitializeAsync()
    {
        var externa = Environment.GetEnvironmentVariable("NEWWEBEPI_TEST_CONNSTR");
        if (!string.IsNullOrWhiteSpace(externa))
        {
            ConnectionString = externa;
        }
        else
        {
            _container = new Testcontainers.MsSql.MsSqlBuilder()
                .WithImage("mcr.microsoft.com/mssql/server:2022-latest")
                .WithEnvironment("MSSQL_PID", "Express")
                .WithEnvironment("MSSQL_MEMORY_LIMIT_MB", "1800")
                .Build();
            await _container.StartAsync();
            ConnectionString = _container.GetConnectionString();
        }

        StorageRoot = Path.Combine(Path.GetTempPath(), "newwebepi-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(StorageRoot);

        var cfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Default"] = ConnectionString,
            ["Storage:Root"] = StorageRoot,
            ["Seed:Enabled"] = "false"
        }).Build();

        var tenant = new TesteTenantContext();
        var user = new TesteCurrentUser();
        var dt = new DateTimeProvider();

        var services = new ServiceCollection();
        services.AddLogging(b => b.AddConsole().SetMinimumLevel(LogLevel.Warning));
        services.AddHttpContextAccessor();
        services.AddSingleton<IConfiguration>(cfg);
        services.AddScoped<ITenantContext>(_ => new TesteTenantContext());
        services.AddScoped<ICurrentUser>(_ => new TesteCurrentUser());
        services.AddSingleton<IDateTimeProvider>(dt);
        services.AddSingleton<INotificacaoService, TesteNotificacaoService>();
        services.AddSingleton<IJobScheduler, TesteJobScheduler>();
        services.AddSingleton<IFileStorageService>(new LocalFileStorageService(cfg));
        services.AddSingleton<IPdfFichaGenerator, NewWebEpi.Infrastructure.Pdf.FichaPdfGenerator>();
        services.AddScoped<TenantSessionInterceptor>();
        services.AddScoped<AuditSaveChangesInterceptor>();
        services.AddScoped<EstoqueMotor>();
        services.AddScoped<WebhookDispatcher>();
        services.AddScoped<IEstoqueService, EstoqueService>();
        services.AddScoped<ITransacaoService, TransacaoService>();
        services.AddScoped<IAuditService, AuditService>();
        services.AddSingleton<IFaceBiometriaService, DevFaceBiometriaService>();
        services.AddSingleton<IBiometriaTemplateProtector, TesteTemplateProtector>();
        services.AddScoped<IBiometriaService, BiometriaService>();
        services.AddScoped<RetiradaPreparoService>();
        services.AddScoped<FichaService>();
        services.AddScoped<SeedService>();
        services.AddScoped<TokenService>();
        // BUG-100: jobs instanciáveis em escopo novo (como o ativator do Hangfire).
        services.AddScoped<NewWebEpi.Infrastructure.Jobs.ExportacaoJobs>();
        services.AddScoped<NewWebEpi.Infrastructure.Jobs.ManutencaoJobs>();
        services.AddScoped<NewWebEpi.Infrastructure.Services.WebhookService>();
        services.AddScoped<NewWebEpi.Infrastructure.Services.ExportacaoDadosService>();
        services.AddScoped<IExportService, TesteExportService>();
        services.AddScoped<ISecretProtector, TesteSecretProtector>();

        services.AddDbContext<AppDbContext>((sp, opt) =>
        {
            if (Environment.GetEnvironmentVariable("NEWWEBEPI_TEST_EFLOG") == "1")
            {
                var logPath = Path.Combine(Path.GetTempPath(), "newwebepi-ef.log");
                opt.EnableSensitiveDataLogging().LogTo(m => File.AppendAllText(logPath, m + Environment.NewLine), Microsoft.Extensions.Logging.LogLevel.Information);
            }
            opt.UseSqlServer(ConnectionString, sql =>
                sql.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName));
            opt.AddInterceptors(sp.GetRequiredService<TenantSessionInterceptor>(), sp.GetRequiredService<AuditSaveChangesInterceptor>());
        });

        services.AddIdentity<ApplicationUser, IdentityRole<Guid>>(o =>
        {
            o.Password.RequiredLength = 10;
            o.Password.RequireUppercase = true;
            o.Password.RequireLowercase = true;
            o.Password.RequireDigit = true;
            o.Password.RequireNonAlphanumeric = true;
            o.User.AllowedUserNameCharacters = null!;
        }).AddEntityFrameworkStores<AppDbContext>().AddDefaultTokenProviders();

        Provider = services.BuildServiceProvider();

        using var scope = Provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.MigrateAsync();
        await SqlSeguranca.AplicarAsync(db);
        var seed = scope.ServiceProvider.GetRequiredService<SeedService>();
        await seed.SeedAsync();
    }

    public async Task DisposeAsync()
    {
        if (Provider != null) await Provider.DisposeAsync();
        if (_container != null) await _container.DisposeAsync();
        try { if (Directory.Exists(StorageRoot)) Directory.Delete(StorageRoot, true); } catch { }
    }

    public IServiceScope CriarEscopo() => Provider.CreateScope();

    public AppDbContext CriarDb(Guid? empresaId, bool bypass = false)
    {
        var scope = CriarEscopo();
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>() as TesteTenantContext;
        if (tenant != null)
        {
            if (empresaId.HasValue) tenant.DefinirEmpresa(empresaId.Value, "teste", "Teste", null);
            if (bypass) tenant.DefinirBypass(true);
        }
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.AddScope(scope);
        return db;
    }

    public Guid EmpresaIdPorSlug(string slug)
    {
        using var scope = CriarEscopo();
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantContext>() as TesteTenantContext;
        tenant?.DefinirBypass(true);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return db.Empresas.AsNoTracking().Where(e => e.Slug == slug).Select(e => e.Id).First();
    }

    public async Task<int> ExecutarSqlAsync(string sql, params SqlParameter[] parametros)
    {
        using var conn = new SqlConnection(ConnectionString);
        await conn.OpenAsync();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        foreach (var p in parametros) cmd.Parameters.Add(p);
        return await cmd.ExecuteNonQueryAsync();
    }

    public async Task<object?> EscalarSqlAsync(string sql, params SqlParameter[] parametros)
    {
        using var conn = new SqlConnection(ConnectionString);
        await conn.OpenAsync();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        foreach (var p in parametros) cmd.Parameters.Add(p);
        return await cmd.ExecuteScalarAsync();
    }
}

// Extensão para registrar escopos e descartá-los junto com o contexto nos testes.
public static class AppDbContextExtensions
{
    private static readonly ConditionalWeakTable<AppDbContext, List<IServiceScope>> Scopes = new();

    public static void AddScope(this AppDbContext db, IServiceScope scope)
    {
        var lista = Scopes.GetOrCreateValue(db);
        lista.Add(scope);
    }

    public static IEnumerable<IServiceScope> GetScopes(this AppDbContext db)
        => Scopes.TryGetValue(db, out var lista) ? lista : Array.Empty<IServiceScope>();

    public static EstoqueMotor ObterEstoqueMotor(this AppDbContext db)
    {
        var scope = GetScopes(db).FirstOrDefault()
            ?? throw new InvalidOperationException("Escopo DI não registrado para este AppDbContext.");
        return scope.ServiceProvider.GetRequiredService<EstoqueMotor>();
    }
}

[CollectionDefinition("SqlServer")]
public sealed class SqlServerCollection : ICollectionFixture<SqlServerFixture>
{
}
