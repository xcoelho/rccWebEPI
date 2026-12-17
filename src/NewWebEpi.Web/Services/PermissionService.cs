using Microsoft.EntityFrameworkCore;
using NewWebEpi.Application;
using NewWebEpi.Infrastructure.Persistence;

namespace NewWebEpi.Web.Services;

/// <summary>Resolve as permissões do usuário logado por entidade (Visualizar/Editar), com cache por requisição.</summary>
public sealed class PermissionService
{
    private readonly AppDbContext _db;
    private readonly ICurrentUser _user;
    private readonly IHttpContextAccessor _http;
    private Dictionary<string, (bool Ver, bool Editar)>? _cache;

    public PermissionService(AppDbContext db, ICurrentUser user, IHttpContextAccessor http)
    { _db = db; _user = user; _http = http; }

    private async Task<Dictionary<string, (bool Ver, bool Editar)>> CarregarAsync()
    {
        if (_cache != null) return _cache;
        var cache = new Dictionary<string, (bool, bool)>();
        if (_user.IsAuthenticated && !_user.IsAdminRC && _user.NivelAcessoId.HasValue)
        {
            var nivel = await _db.NiveisAcesso.Include(n => n.Permissoes).AsNoTracking()
                .FirstOrDefaultAsync(n => n.Id == _user.NivelAcessoId.Value);
            if (nivel != null)
                foreach (var p in nivel.Permissoes)
                    cache[p.Entidade] = (p.Visualizar, p.Editar);
        }
        _cache = cache;
        return cache;
    }

    public async Task<bool> PodeVerAsync(string entidade)
    {
        var c = await CarregarAsync();
        return c.TryGetValue(entidade, out var p) && p.Ver;
    }

    public async Task<bool> PodeEditarAsync(string entidade)
    {
        var c = await CarregarAsync();
        return c.TryGetValue(entidade, out var p) && p.Editar;
    }

    public async Task<bool> PodeVerAlgumAsync(params string[] entidades)
    {
        var c = await CarregarAsync();
        return entidades.Any(e => c.TryGetValue(e, out var p) && p.Ver);
    }

    public void LimparCache() => _cache = null;
}
