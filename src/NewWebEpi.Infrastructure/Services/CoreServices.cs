using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using NewWebEpi.Application;
using NewWebEpi.Domain;
using NewWebEpi.Infrastructure.Persistence;

namespace NewWebEpi.Infrastructure.Services;

public sealed class TenantContext : ITenantContext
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

public sealed class DateTimeProvider : IDateTimeProvider
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
    public TimeZoneInfo TimeZone { get; }
    public DateTimeProvider()
    {
        try { TimeZone = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo"); }
        catch { TimeZone = TimeZoneInfo.CreateCustomTimeZone("BRT", TimeSpan.FromHours(-3), "BRT", "BRT"); }
    }
    public DateTimeOffset ParaLocal(DateTimeOffset utc) => TimeZoneInfo.ConvertTime(utc, TimeZone);
    public DateOnly Hoje => DateOnly.FromDateTime(ParaLocal(UtcNow).DateTime);
}

public sealed class LocalFileStorageService : IFileStorageService
{
    private readonly string _root;
    public LocalFileStorageService(IConfiguration cfg)
    {
        var configurado = cfg["Storage:Root"];
        _root = Path.GetFullPath(string.IsNullOrWhiteSpace(configurado) ? Path.Combine(AppContext.BaseDirectory, "App_Data", "storage") : configurado);
        Directory.CreateDirectory(_root);
    }

    public string Raiz => _root;

    public async Task<string> SalvarAsync(Guid? empresaId, string tipo, Stream conteudo, string extensao, CancellationToken ct = default)
    {
        var ext = (extensao ?? "").Trim().ToLowerInvariant();
        if (ext.Length > 0 && !ext.StartsWith('.')) ext = "." + ext;
        if (ext.Length > 10 || ext.Any(c => !(char.IsLetterOrDigit(c) || c == '.'))) ext = ".bin";
        var agora = DateTime.UtcNow;
        var pasta = empresaId.HasValue ? $"{empresaId.Value:N}/{agora:yyyy}/{agora:MM}/{tipo}" : $"global/{agora:yyyy}/{agora:MM}/{tipo}";
        var chave = $"{pasta}/{Guid.NewGuid():N}{ext}";
        var caminho = Caminho(chave);
        Directory.CreateDirectory(Path.GetDirectoryName(caminho)!);
        await using (var fs = new FileStream(caminho, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            await conteudo.CopyToAsync(fs, ct);
        return chave;
    }

    public async Task<byte[]> LerAsync(string chave, CancellationToken ct = default)
    {
        var caminho = Caminho(chave);
        if (!File.Exists(caminho)) throw new FileNotFoundException("Arquivo não encontrado no storage.", chave);
        return await File.ReadAllBytesAsync(caminho, ct);
    }

    public Task<Stream> AbrirLeituraAsync(string chave, CancellationToken ct = default)
    {
        var caminho = Caminho(chave);
        if (!File.Exists(caminho)) throw new FileNotFoundException("Arquivo não encontrado no storage.", chave);
        Stream s = new FileStream(caminho, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Task.FromResult(s);
    }

    public Task<bool> ExisteAsync(string chave, CancellationToken ct = default) => Task.FromResult(File.Exists(Caminho(chave)));

    public Task ExcluirAsync(string chave, CancellationToken ct = default)
    {
        var caminho = Caminho(chave);
        if (File.Exists(caminho)) File.Delete(caminho);
        return Task.CompletedTask;
    }

    public async Task<bool> TestarEscritaAsync(CancellationToken ct = default)
    {
        try
        {
            var chave = await SalvarAsync(null, "health", new MemoryStream(Encoding.UTF8.GetBytes("ok")), ".tmp", ct);
            var ok = await ExisteAsync(chave, ct);
            await ExcluirAsync(chave, ct);
            return ok;
        }
        catch { return false; }
    }

    private string Caminho(string chave)
    {
        if (string.IsNullOrWhiteSpace(chave) || chave.Contains("..") || Path.IsPathRooted(chave)) throw new InvalidOperationException("Chave de storage inválida.");
        var caminho = Path.GetFullPath(Path.Combine(_root, chave.Replace('/', Path.DirectorySeparatorChar)));
        // BUG-062: exige separador final (prefixo de diretório irmão não passa).
        var raiz = _root.EndsWith(Path.DirectorySeparatorChar) ? _root : _root + Path.DirectorySeparatorChar;
        if (!caminho.StartsWith(raiz, StringComparison.OrdinalIgnoreCase) && !string.Equals(caminho, _root, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Chave de storage inválida.");
        return caminho;
    }
}

public sealed class AuditService : IAuditService
{
    private readonly AppDbContext _db;
    private readonly ICurrentUser _user;
    private readonly IDateTimeProvider _dt;
    public AuditService(AppDbContext db, ICurrentUser user, IDateTimeProvider dt) { _db = db; _user = user; _dt = dt; }

    public async Task RegistrarAsync(string acao, string entidade, string? entidadeId = null, string? descricao = null, object? antes = null, object? depois = null, Guid? empresaId = null, string? origem = null, CancellationToken ct = default)
    {
        var opts = new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        var log = new AuditLog
        {
            EmpresaId = empresaId ?? Guid.Empty,
            UsuarioId = _user.Id,
            UsuarioNome = _user.Nome ?? "Sistema",
            UsuarioEmail = _user.Email,
            Origem = origem ?? (_user.IsAdminRC ? "AdminRC" : _user.Id.HasValue ? "Web" : "Sistema"),
            Acao = acao,
            Entidade = entidade,
            EntidadeId = entidadeId,
            Descricao = descricao,
            DadosAntes = antes != null ? JsonSerializer.Serialize(antes, opts) : null,
            DadosDepois = depois != null ? JsonSerializer.Serialize(depois, opts) : null,
            Ip = _user.Ip,
            UserAgent = _user.UserAgent,
            CriadoEmUtc = _dt.UtcNow
        };
        _db.AuditLogs.Add(log);
        await _db.SaveChangesAsync(ct);
    }
}

public static class HashUtil
{
    public static string Sha256Hex(string valor) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(valor))).ToLowerInvariant();
    public static string Sha256Hex(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    public static byte[] Sha256(byte[] bytes) => SHA256.HashData(bytes);
    public static string Token(int bytes = 32) => Convert.ToBase64String(RandomNumberGenerator.GetBytes(bytes)).Replace("+", "-").Replace("/", "_").TrimEnd('=');
}
