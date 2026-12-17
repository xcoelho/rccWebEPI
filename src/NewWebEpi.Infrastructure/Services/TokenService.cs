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
        var token = HashUtil.Token();
        _db.TokensUsuario.Add(new TokenUsuario
        {
            EmpresaId = empresaId, UsuarioId = usuarioId, Tipo = tipo,
            TokenHash = HashUtil.Sha256Hex(token),
            ExpiraEmUtc = _dt.UtcNow.Add(validade ?? TimeSpan.FromHours(24))
        });
        await _db.SaveChangesAsync(ct);
        return token;
    }

    public async Task<TokenUsuario?> ValidarAsync(Guid empresaId, string token, TipoTokenUsuario tipo, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(token)) return null;
        var hash = HashUtil.Sha256Hex(token);
        var registro = await _db.TokensUsuario.IgnoreQueryFilters()
            .FirstOrDefaultAsync(t => t.EmpresaId == empresaId && t.TokenHash == hash && t.Tipo == tipo, ct);
        if (registro == null || registro.UsadoEmUtc != null || registro.ExpiraEmUtc < _dt.UtcNow) return null;
        return registro;
    }

    public async Task MarcarUsadoAsync(TokenUsuario registro, CancellationToken ct = default)
    {
        registro.UsadoEmUtc = _dt.UtcNow;
        await _db.SaveChangesAsync(ct);
    }
}
