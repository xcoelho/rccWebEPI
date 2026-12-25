using Microsoft.EntityFrameworkCore;
using NewWebEpi.Application;
using NewWebEpi.Domain;
using NewWebEpi.Infrastructure.Persistence;

namespace NewWebEpi.Infrastructure.Services;

public sealed class BiometriaService : IBiometriaService
{
    private readonly AppDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly ICurrentUser _user;
    private readonly IDateTimeProvider _dt;
    private readonly IFaceBiometriaService _face;
    private readonly IBiometriaTemplateProtector _protector;
    private readonly IAuditService _audit;

    public BiometriaService(AppDbContext db, ITenantContext tenant, ICurrentUser user, IDateTimeProvider dt,
        IFaceBiometriaService face, IBiometriaTemplateProtector protector, IAuditService audit)
    {
        _db = db; _tenant = tenant; _user = user; _dt = dt; _face = face; _protector = protector; _audit = audit;
    }

    private Guid? EmpresaId => _tenant.EmpresaId;

    public async Task<ConfiguracaoBiometria> ObterConfigAsync(Guid empresaId, CancellationToken ct = default)
    {
        var cfg = await _db.ConfiguracoesBiometria.FirstOrDefaultAsync(c => c.EmpresaId == empresaId, ct);
        if (cfg != null) return cfg;
        cfg = new ConfiguracaoBiometria { EmpresaId = empresaId, LimiarSimilaridade = RegrasBiometria.LimiarPadrao, ExigirVivacidade = true, AtualizadoEmUtc = _dt.UtcNow };
        _db.ConfiguracoesBiometria.Add(cfg);
        try { await _db.SaveChangesAsync(ct); }
        catch (DbUpdateException)
        {
            _db.ChangeTracker.Clear();
            cfg = await _db.ConfiguracoesBiometria.FirstOrDefaultAsync(c => c.EmpresaId == empresaId, ct);
            if (cfg == null) throw;
        }
        return cfg;
    }

    public Task<ConfiguracaoBiometria> GarantirConfigAsync(Guid empresaId, CancellationToken ct = default) => ObterConfigAsync(empresaId, ct);

    public async Task<OperacaoResultado> SalvarConfigAsync(bool exigirConfirmacao, int limiarSimilaridade, bool exigirVivacidade,
        bool permitirFallbackSenha, bool permitirFallbackSupervisor, CancellationToken ct = default)
    {
        if (EmpresaId is not { } empresaId) return OperacaoResultado.Falha("Empresa não identificada.");
        var erroLimiar = RegrasBiometria.ValidarLimiar(limiarSimilaridade);
        if (erroLimiar != null) return OperacaoResultado.Falha(erroLimiar);
        var cfg = await ObterConfigAsync(empresaId, ct);
        cfg.ExigirConfirmacao = exigirConfirmacao;
        cfg.LimiarSimilaridade = limiarSimilaridade;
        cfg.ExigirVivacidade = exigirVivacidade;
        cfg.PermitirFallbackSenha = permitirFallbackSenha;
        cfg.PermitirFallbackSupervisor = permitirFallbackSupervisor;
        cfg.AtualizadoEmUtc = _dt.UtcNow;
        cfg.AtualizadoPorUsuarioId = _user.Id;
        await _db.SaveChangesAsync(ct);
        await _audit.RegistrarAsync("Atualizar", "ConfiguracaoBiometria", cfg.Id.ToString(),
            $"Parâmetros de biometria atualizados (exigir={exigirConfirmacao}, limiar={limiarSimilaridade}, vivacidade={exigirVivacidade}, fallbackSenha={permitirFallbackSenha}, fallbackSupervisor={permitirFallbackSupervisor}).",
            empresaId: empresaId, ct: ct);
        return OperacaoResultado.Sucesso(cfg.Id, "Parâmetros de biometria salvos.");
    }

    public async Task<OperacaoResultado> CapturarAsync(Guid funcionarioId, string consentimentoVersao, IReadOnlyList<string> framesJpegBase64, CancellationToken ct = default)
    {
        if (EmpresaId is not { } empresaId) return OperacaoResultado.Falha("Empresa não identificada.");
        if (string.IsNullOrWhiteSpace(consentimentoVersao)) return OperacaoResultado.Falha("O aceite do termo de consentimento é obrigatório para o cadastro biométrico.");
        if (framesJpegBase64 == null || framesJpegBase64.Count != 3) return OperacaoResultado.Falha("São necessários 3 frames da câmera para o cadastro facial.");
        if (framesJpegBase64.Any(f => string.IsNullOrWhiteSpace(f) || f.Length > 4_000_000)) return OperacaoResultado.Falha("Captura facial inválida ou muito grande.");
        var func = await _db.Funcionarios.FirstOrDefaultAsync(f => f.Id == funcionarioId && f.EmpresaId == empresaId, ct);
        if (func == null) return OperacaoResultado.Falha("Funcionário não encontrado.");
        if (_tenant.SetoresPermitidos is { } permitidos && (func.SetorId == null || !permitidos.Contains(func.SetorId.Value)))
            return OperacaoResultado.Falha("Funcionário fora dos setores permitidos para o seu nível de acesso.");

        var resultado = await _face.InscreverAsync(framesJpegBase64, ct);
        if (!resultado.Ok || string.IsNullOrWhiteSpace(resultado.Template))
            return OperacaoResultado.Falha(resultado.Erro ?? "Não foi possível processar a captura facial.");
        if (!RegrasBiometria.QualidadeSuficiente(resultado.Quality))
            return OperacaoResultado.Falha($"Qualidade da captura insuficiente ({resultado.Quality}/{RegrasBiometria.QualidadeMinimaCadastro} mínimo). Repita em local bem iluminado.");

        var protegido = _protector.Protect(resultado.Template!);
        var agora = _dt.UtcNow;
        var ativas = await _db.FuncionarioBiometrias.Where(b => b.EmpresaId == empresaId && b.FuncionarioId == funcionarioId && b.Status == StatusBiometria.Ativa).ToListAsync(ct);
        foreach (var antiga in ativas)
        {
            antiga.Status = StatusBiometria.Revogada;
            antiga.RevogadoEmUtc = agora;
            antiga.RevogadoPorUsuarioId = _user.Id;
            antiga.RevogadoMotivo = "Recadastro biométrico";
            antiga.TemplateProtegido = "";
        }
        var nova = new FuncionarioBiometria
        {
            EmpresaId = empresaId, FuncionarioId = funcionarioId, TemplateProtegido = protegido,
            Engine = resultado.Engine ?? "", ModeloVersao = resultado.ModelVersion ?? "", Qualidade = resultado.Quality,
            Status = StatusBiometria.Ativa, ConsentimentoVersao = consentimentoVersao.Trim(),
            ConsentimentoAceitoEmUtc = agora, CriadoPorUsuarioId = _user.Id, CriadoEmUtc = agora
        };
        _db.FuncionarioBiometrias.Add(nova);
        await _db.SaveChangesAsync(ct);
        await _audit.RegistrarAsync("CadastrarBiometria", "FuncionarioBiometria", nova.Id.ToString(),
            $"Biometria facial cadastrada para {func.Nome} (qualidade {nova.Qualidade}, consentimento v{nova.ConsentimentoVersao}, engine {nova.Engine}/{nova.ModeloVersao}).",
            depois: new { funcionarioId, engine = nova.Engine, modeloVersao = nova.ModeloVersao, qualidade = nova.Qualidade, consentimentoVersao = nova.ConsentimentoVersao },
            empresaId: empresaId, ct: ct);
        return OperacaoResultado.Sucesso(nova.Id, "Biometria facial cadastrada com sucesso.");
    }

    public async Task<OperacaoResultado> RevogarAsync(Guid funcionarioId, string? motivo, CancellationToken ct = default)
    {
        if (EmpresaId is not { } empresaId) return OperacaoResultado.Falha("Empresa não identificada.");
        var func = await _db.Funcionarios.FirstOrDefaultAsync(f => f.Id == funcionarioId && f.EmpresaId == empresaId, ct);
        if (func == null) return OperacaoResultado.Falha("Funcionário não encontrado.");
        if (_tenant.SetoresPermitidos is { } permitidos && (func.SetorId == null || !permitidos.Contains(func.SetorId.Value)))
            return OperacaoResultado.Falha("Funcionário fora dos setores permitidos para o seu nível de acesso.");
        var ativa = await _db.FuncionarioBiometrias.FirstOrDefaultAsync(b => b.EmpresaId == empresaId && b.FuncionarioId == funcionarioId && b.Status == StatusBiometria.Ativa, ct);
        if (ativa == null) return OperacaoResultado.Falha("Este funcionário não possui biometria ativa.");
        var agora = _dt.UtcNow;
        ativa.Status = StatusBiometria.Revogada;
        ativa.TemplateProtegido = "";
        ativa.RevogadoEmUtc = agora;
        ativa.RevogadoPorUsuarioId = _user.Id;
        ativa.RevogadoMotivo = string.IsNullOrWhiteSpace(motivo) ? "Revogação pelo administrador" : motivo.Trim();
        await _db.SaveChangesAsync(ct);
        await _audit.RegistrarAsync("RevogarBiometria", "FuncionarioBiometria", ativa.Id.ToString(),
            $"Biometria facial revogada e template removido para {func.Nome}. Motivo: {ativa.RevogadoMotivo}.",
            empresaId: empresaId, ct: ct);
        return OperacaoResultado.Sucesso(ativa.Id, "Biometria revogada e template removido.");
    }

    public async Task<OperacaoResultado> SalvarPontoAsync(Guid? id, string nome, Guid armazemId, CancellationToken ct = default)
    {
        if (EmpresaId is not { } empresaId) return OperacaoResultado.Falha("Empresa não identificada.");
        nome = (nome ?? "").Trim();
        if (nome.Length == 0 || nome.Length > 120) return OperacaoResultado.Falha("Informe um nome de 1 a 120 caracteres para o ponto de entrega.");
        if (!await _db.Armazens.AnyAsync(a => a.Id == armazemId && a.EmpresaId == empresaId, ct)) return OperacaoResultado.Falha("Armazém inválido.");
        if (await _db.PontosEntrega.AnyAsync(p => p.EmpresaId == empresaId && p.Id != id && p.RevogadoEmUtc == null && p.Nome.ToLower() == nome.ToLower(), ct))
            return OperacaoResultado.Falha("Já existe um ponto de entrega com este nome.");
        PontoEntrega ponto;
        if (id.HasValue)
        {
            var existente = await _db.PontosEntrega.FirstOrDefaultAsync(p => p.Id == id.Value && p.EmpresaId == empresaId && p.RevogadoEmUtc == null, ct);
            if (existente == null) return OperacaoResultado.Falha("Ponto de entrega não encontrado.");
            ponto = existente;
            ponto.Nome = nome;
            ponto.ArmazemId = armazemId;
        }
        else
        {
            ponto = new PontoEntrega
            {
                EmpresaId = empresaId, Nome = nome, ArmazemId = armazemId, Ativo = true,
                CriadoPorUsuarioId = _user.Id, CriadoEmUtc = _dt.UtcNow
            };
            _db.PontosEntrega.Add(ponto);
        }
        await _db.SaveChangesAsync(ct);
        await _audit.RegistrarAsync(id.HasValue ? "Atualizar" : "Criar", "PontoEntrega", ponto.Id.ToString(),
            $"Ponto de entrega \"{nome}\" {(id.HasValue ? "atualizado" : "criado")}.", empresaId: empresaId, ct: ct);
        return OperacaoResultado.Sucesso(ponto.Id, "Ponto de entrega salvo.");
    }

    public async Task<CodigoPareamentoResultado> GerarCodigoPareamentoAsync(Guid pontoId, CancellationToken ct = default)
    {
        if (EmpresaId is not { } empresaId) return CodigoPareamentoResultado.Falha("Empresa não identificada.");
        var ponto = await _db.PontosEntrega.FirstOrDefaultAsync(p => p.Id == pontoId && p.EmpresaId == empresaId && p.RevogadoEmUtc == null, ct);
        if (ponto == null) return CodigoPareamentoResultado.Falha("Ponto de entrega não encontrado.");
        if (!ponto.Ativo) return CodigoPareamentoResultado.Falha("Ponto de entrega inativo.");
        var codigo = CodigoEntrega.GerarCodigoPareamento();
        // BUG-092.2: grava o hash do código normalizado (sem `-`/espaços), igual à busca.
        ponto.CodigoPareamentoHash = HashUtil.Sha256Hex(CodigoEntrega.NormalizarCodigoPareamento(codigo));
        ponto.CodigoPareamentoExpiraEmUtc = _dt.UtcNow.AddMinutes(15);
        await _db.SaveChangesAsync(ct);
        await _audit.RegistrarAsync("GerarCodigoPareamento", "PontoEntrega", ponto.Id.ToString(),
            $"Código de pareamento gerado para o ponto \"{ponto.Nome}\" (válido por 15 minutos).", empresaId: empresaId, ct: ct);
        return CodigoPareamentoResultado.Sucesso(codigo);
    }

    public async Task<OperacaoResultado> RevogarPontoAsync(Guid pontoId, CancellationToken ct = default)
    {
        if (EmpresaId is not { } empresaId) return OperacaoResultado.Falha("Empresa não identificada.");
        var ponto = await _db.PontosEntrega.FirstOrDefaultAsync(p => p.Id == pontoId && p.EmpresaId == empresaId && p.RevogadoEmUtc == null, ct);
        if (ponto == null) return OperacaoResultado.Falha("Ponto de entrega não encontrado.");
        ponto.Ativo = false;
        ponto.RevogadoEmUtc = _dt.UtcNow;
        ponto.TokenHash = null;
        ponto.TokenEmitidoEmUtc = null;
        ponto.CodigoPareamentoHash = null;
        ponto.CodigoPareamentoExpiraEmUtc = null;
        await _db.SaveChangesAsync(ct);
        await _audit.RegistrarAsync("RevogarPontoEntrega", "PontoEntrega", ponto.Id.ToString(),
            $"Ponto de entrega \"{ponto.Nome}\" revogado; dispositivo desconectado.", empresaId: empresaId, ct: ct);
        return OperacaoResultado.Sucesso(ponto.Id, "Ponto de entrega revogado.");
    }

    public async Task<PareamentoResultado> ParearAsync(string codigo, CancellationToken ct = default)
    {
        if (EmpresaId is not { } empresaId) return PareamentoResultado.Falha("Empresa não identificada.");
        // BUG-092.2: aceita o código como exibido (com `-`/espaços).
        codigo = CodigoEntrega.NormalizarCodigoPareamento(codigo);
        if (codigo.Length < 8) return PareamentoResultado.Falha("Informe o código de pareamento exibido no sistema.");
        var hash = HashUtil.Sha256Hex(codigo);
        var agora = _dt.UtcNow;
        var ponto = await _db.PontosEntrega.FirstOrDefaultAsync(p => p.EmpresaId == empresaId
            && p.CodigoPareamentoHash == hash && p.CodigoPareamentoExpiraEmUtc != null && p.CodigoPareamentoExpiraEmUtc > agora
            && p.Ativo && p.RevogadoEmUtc == null, ct);
        if (ponto == null) return PareamentoResultado.Falha("Código inválido ou expirado. Gere um novo código no sistema.");
        var token = HashUtil.Token(32);
        ponto.TokenHash = HashUtil.Sha256Hex(token);
        ponto.TokenEmitidoEmUtc = agora;
        ponto.CodigoPareamentoHash = null;
        ponto.CodigoPareamentoExpiraEmUtc = null;
        await _db.SaveChangesAsync(ct);
        await _audit.RegistrarAsync("ParearPontoEntrega", "PontoEntrega", ponto.Id.ToString(),
            $"Dispositivo pareado no ponto \"{ponto.Nome}\".", empresaId: empresaId, ct: ct);
        return PareamentoResultado.Sucesso(token, ponto);
    }

    public async Task<PontoEntrega?> ValidarTokenDispositivoAsync(string token, CancellationToken ct = default)
    {
        if (EmpresaId is not { } empresaId || string.IsNullOrWhiteSpace(token)) return null;
        var hash = HashUtil.Sha256Hex(token);
        var ponto = await _db.PontosEntrega.AsNoTracking().FirstOrDefaultAsync(p => p.EmpresaId == empresaId
            && p.TokenHash == hash && p.Ativo && p.RevogadoEmUtc == null, ct);
        if (ponto == null) return null;
        // BUG-115: throttle — o polling do tablet valida o token a cada request; só grava o
        // último acesso se o anterior estiver a mais de 60s (evita write amplification).
        var agora = _dt.UtcNow;
        if (ponto.UltimoAcessoEmUtc == null || agora - ponto.UltimoAcessoEmUtc.Value > TimeSpan.FromSeconds(60))
        {
            await _db.PontosEntrega.Where(p => p.Id == ponto.Id && p.EmpresaId == empresaId)
                .ExecuteUpdateAsync(u => u.SetProperty(x => x.UltimoAcessoEmUtc, agora), ct);
            ponto.UltimoAcessoEmUtc = agora;
        }
        return ponto;
    }
}
