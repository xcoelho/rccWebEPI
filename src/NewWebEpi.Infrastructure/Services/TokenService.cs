using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using NewWebEpi.Application;
using NewWebEpi.Domain;
using NewWebEpi.Infrastructure.Persistence;

namespace NewWebEpi.Infrastructure.Services;

public sealed class TokenService
{
    private readonly AppDbContext _db;
    private readonly IDateTimeProvider _dt;
    public TokenService(AppDbContext db, IDateTimeProvider dt) { _db = db; _dt = dt; }

    public async Task<string> CriarAsync(Guid empresaId, Guid usuarioId, TipoTokenUsuario tipo, TimeSpan? validade = null, CancellationToken ct = default)
    {
        // BUG-082: revoga tokens anteriores do mesmo usuário/tipo (só o mais recente vale).
        var agora = _dt.UtcNow;
        await _db.TokensUsuario
            .Where(t => t.EmpresaId == empresaId && t.UsuarioId == usuarioId && t.Tipo == tipo && t.UsadoEmUtc == null)
            .ExecuteUpdateAsync(u => u.SetProperty(t => t.UsadoEmUtc, agora), ct);
        var token = HashUtil.Token();
        _db.TokensUsuario.Add(new TokenUsuario
        {
            EmpresaId = empresaId, UsuarioId = usuarioId, Tipo = tipo,
            TokenHash = HashUtil.Sha256Hex(token),
            ExpiraEmUtc = agora.Add(validade ?? TimeSpan.FromHours(24))
        });
        await _db.SaveChangesAsync(ct);
        return token;
    }

    public async Task<TokenUsuario?> ValidarAsync(Guid empresaId, string token, TipoTokenUsuario tipo, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(token)) return null;
        var hash = HashUtil.Sha256Hex(token);
        var registro = await _db.TokensUsuario.AsNoTracking().IgnoreQueryFilters()
            .FirstOrDefaultAsync(t => t.EmpresaId == empresaId && t.TokenHash == hash && t.Tipo == tipo, ct);
        if (registro == null || registro.UsadoEmUtc != null || registro.ExpiraEmUtc < _dt.UtcNow) return null;
        return registro;
    }

    public async Task MarcarUsadoAsync(TokenUsuario registro, CancellationToken ct = default)
    {
        registro.UsadoEmUtc = _dt.UtcNow;
        await _db.SaveChangesAsync(ct);
    }

    /// <summary>BUG-082: consumo atômico — só um chamador vence (UPDATE ... WHERE UsadoEmUtc IS NULL).</summary>
    public async Task<bool> ConsumirAsync(Guid empresaId, string token, TipoTokenUsuario tipo, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(token)) return false;
        var hash = HashUtil.Sha256Hex(token);
        var agora = _dt.UtcNow;
        var afetados = await _db.TokensUsuario.IgnoreQueryFilters()
            .Where(t => t.EmpresaId == empresaId && t.TokenHash == hash && t.Tipo == tipo && t.UsadoEmUtc == null && t.ExpiraEmUtc >= agora)
            .ExecuteUpdateAsync(u => u.SetProperty(t => t.UsadoEmUtc, agora), ct);
        return afetados == 1;
    }
}
