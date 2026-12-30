using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using NewWebEpi.Application;
using NewWebEpi.Domain;
using NewWebEpi.Infrastructure.Persistence;
using QRCoder;

namespace NewWebEpi.Infrastructure.Services;

public sealed class FichaGerada
{
    public byte[] Pdf { get; init; } = Array.Empty<byte>();
    public string NomeArquivo { get; init; } = "";
    public string CodigoVerificacao { get; init; } = "";
    public string Hash { get; init; } = "";
    public Guid Id { get; init; }
}

public sealed class FichaService
{
    private readonly AppDbContext _db;
    private readonly IPdfFichaGenerator _pdf;
    private readonly IFileStorageService _storage;
    private readonly IDateTimeProvider _dt;
    private readonly IConfiguration _cfg;
    public FichaService(AppDbContext db, IPdfFichaGenerator pdf, IFileStorageService storage, IDateTimeProvider dt, IConfiguration cfg)
    { _db = db; _pdf = pdf; _storage = storage; _dt = dt; _cfg = cfg; }

    public async Task<FichaModeloSnapshot> ObterSnapshotAsync(Guid empresaId, Guid? modeloId, CancellationToken ct = default)
    {
        ModeloFicha? modelo = null;
        if (modeloId.HasValue)
            modelo = await _db.ModelosFicha.Include(m => m.Secoes).FirstOrDefaultAsync(m => m.Id == modeloId && m.EmpresaId == empresaId, ct);
        modelo ??= await _db.ModelosFicha.Include(m => m.Secoes).FirstOrDefaultAsync(m => m.EmpresaId == empresaId && m.Padrao, ct);
        modelo ??= await _db.ModelosFicha.Include(m => m.Secoes).FirstOrDefaultAsync(m => m.EmpresaId == empresaId, ct);
        if (modelo == null) throw new InvalidOperationException("Nenhum modelo de ficha configurado para a empresa.");
        return Snapshot(modelo);
    }

    public static FichaModeloSnapshot Snapshot(ModeloFicha m)
    {
        var snap = new FichaModeloSnapshot
        {
            Nome = m.Nome, Titulo = m.Titulo, Pagina = m.Pagina, Orientacao = m.Orientacao,
            MargemSuperior = m.MargemSuperior, MargemInferior = m.MargemInferior, MargemLateral = m.MargemLateral,
            LogoStorageKey = m.LogoStorageKey, CorPrimaria = m.CorPrimaria, CorSecundaria = m.CorSecundaria, Fonte = m.Fonte
        };
        foreach (var s in m.Secoes.OrderBy(x => x.Ordem))
        {
            Dictionary<string, JsonElement> opcoes;
            try
            {
                opcoes = string.IsNullOrWhiteSpace(s.OpcoesJson)
                    ? new()
                    : JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(s.OpcoesJson) ?? new();
            }
            catch { opcoes = new(); }
            snap.Secoes.Add(new FichaSecaoSnapshot { Ordem = s.Ordem, Tipo = s.Tipo, Opcoes = opcoes });
        }
        return snap;
    }

    public async Task<FichaGerada> GerarAsync(Guid empresaId, Guid funcionarioId, Guid? modeloId, DateOnly? inicio, DateOnly? fim,
        Guid? usuarioId, string? urlBase = null, bool emitir = true, CancellationToken ct = default)
    {
        var empresa = await _db.Empresas.FirstOrDefaultAsync(e => e.Id == empresaId, ct) ?? throw new InvalidOperationException("Empresa não encontrada.");
        var func = await _db.Funcionarios.Include(f => f.Setor).Include(f => f.Funcao).Include(f => f.CentroCusto)
            .Include(f => f.CentroCusto2).Include(f => f.Grupo)
            .FirstOrDefaultAsync(f => f.Id == funcionarioId && f.EmpresaId == empresaId, ct) ?? throw new InvalidOperationException("Funcionário não encontrado.");

        ModeloFicha? modelo = null;
        if (modeloId.HasValue)
            modelo = await _db.ModelosFicha.Include(m => m.Secoes).FirstOrDefaultAsync(m => m.Id == modeloId && m.EmpresaId == empresaId, ct);
        modelo ??= await _db.ModelosFicha.Include(m => m.Secoes).FirstOrDefaultAsync(m => m.EmpresaId == empresaId && m.Padrao, ct);
        modelo ??= await _db.ModelosFicha.Include(m => m.Secoes).FirstOrDefaultAsync(m => m.EmpresaId == empresaId, ct);
        if (modelo == null) throw new InvalidOperationException("Nenhum modelo de ficha configurado para a empresa.");
        var snapshot = Snapshot(modelo);

        byte[]? logo = null;
        var logoKey = !string.IsNullOrWhiteSpace(modelo.LogoStorageKey) ? modelo.LogoStorageKey : empresa.LogoStorageKey;
        if (!string.IsNullOrWhiteSpace(logoKey) && await _storage.ExisteAsync(logoKey, ct))
        {
            try { logo = await _storage.LerAsync(logoKey, ct); } catch { logo = null; }
        }

        var local = _dt.TimeZone;
        DateOnly DataLocal(DateTimeOffset utc) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utc, local).DateTime);
        bool NoPeriodo(DateTimeOffset utc)
        {
            var d = DataLocal(utc);
            return (!inicio.HasValue || d >= inicio.Value) && (!fim.HasValue || d <= fim.Value);
        }

        var linhas = new List<FichaMovimentacaoLinha>();
        // BUG-117: a ficha é documento de comprovação (NR-6) — só retiradas efetivamente entregues;
        // tentativas recusadas no Ponto de Entrega (Status = Cancelada) não entram.
        var retiradas = await _db.Retiradas.Include(r => r.Armazem).Include(r => r.Itens).ThenInclude(i => i.Produto)
            .Include(r => r.Itens).ThenInclude(i => i.Tamanho).Include(r => r.Itens).ThenInclude(i => i.Certificado)
            .Where(r => r.FuncionarioId == funcionarioId && r.EmpresaId == empresaId && r.Status == StatusRetirada.Entregue)
            .OrderByDescending(r => r.DataEntrega).ToListAsync(ct);
        var confirmacoes = await _db.ConfirmacoesEntrega.AsNoTracking()
            .Where(c => c.EmpresaId == empresaId && c.FuncionarioId == funcionarioId)
            .Select(c => new { c.RetiradaId, c.Metodo, c.CodigoVerificacao, c.ConfirmadoEmUtc, c.SupervisorNome, c.OperadorUsuarioId })
            .ToListAsync(ct);
        var operadorIds = confirmacoes.Select(c => c.OperadorUsuarioId).Where(id => id != Guid.Empty).Distinct().ToList();
        var operadores = operadorIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await _db.Users.IgnoreQueryFilters().AsNoTracking()
                .Where(u => operadorIds.Contains(u.Id))
                .Select(u => new { u.Id, Nome = u.NomeExibicao ?? u.Email ?? u.UserName })
                .ToDictionaryAsync(u => u.Id, u => u.Nome, ct);
        string RotuloMetodo(MetodoConfirmacaoEntrega m) => m switch
        {
            MetodoConfirmacaoEntrega.BiometriaFacial => "biometria facial",
            MetodoConfirmacaoEntrega.SenhaDispositivo => "senha do dispositivo",
            _ => "autorização do supervisor"
        };
        string RotuloMetodoColuna(MetodoConfirmacaoEntrega m) => m switch
        {
            MetodoConfirmacaoEntrega.BiometriaFacial => "Biometria facial",
            MetodoConfirmacaoEntrega.SenhaDispositivo => "Senha do dispositivo",
            _ => "Supervisor"
        };
        var confirmacoesPorRetirada = confirmacoes.GroupBy(c => c.RetiradaId).ToDictionary(g => g.Key, g => g.First());
        foreach (var r in retiradas.Where(r => NoPeriodo(r.DataEntrega)))
        {
            foreach (var it in r.Itens)
            {
                var obs = r.Observacao ?? "";
                var confirmadoPor = "-";
                if (confirmacoesPorRetirada.TryGetValue(r.Id, out var conf))
                {
                    var metodo = RotuloMetodo(conf.Metodo);
                    var nota = $"Recebimento confirmado: {metodo} em {TimeZoneInfo.ConvertTime(conf.ConfirmadoEmUtc, local).ToString("dd/MM/yyyy HH:mm", CultureInfo.GetCultureInfo("pt-BR"))} ({conf.CodigoVerificacao}).";
                    obs = string.IsNullOrWhiteSpace(obs) ? nota : obs + " — " + nota;
                    var operador = conf.OperadorUsuarioId != Guid.Empty && operadores.TryGetValue(conf.OperadorUsuarioId, out var nomeOp) && !string.IsNullOrWhiteSpace(nomeOp)
                        ? nomeOp
                        : null;
                    confirmadoPor = conf.Metodo == MetodoConfirmacaoEntrega.AutorizacaoSupervisor && !string.IsNullOrWhiteSpace(conf.SupervisorNome)
                        ? $"{RotuloMetodoColuna(conf.Metodo)} ({conf.SupervisorNome})"
                        : operador != null
                            ? $"{RotuloMetodoColuna(conf.Metodo)} — {operador}"
                            : RotuloMetodoColuna(conf.Metodo);
                }
                linhas.Add(new FichaMovimentacaoLinha
                {
                    Quando = r.DataEntrega,
                    Tipo = "Retirada",
                    Produto = it.Produto?.Nome ?? "-",
                    Codigo = it.CodigoTamanho ?? it.Tamanho?.Codigo ?? "-",
                    Tamanho = it.Tamanho?.Nome ?? "-",
                    Certificado = it.CaNumero ?? it.Certificado?.Numero ?? "-",
                    DataEntrega = TimeZoneInfo.ConvertTime(r.DataEntrega, local).ToString("dd/MM/yyyy HH:mm", CultureInfo.GetCultureInfo("pt-BR")),
                    TempoMaxUso = $"{it.TempoMaxUsoDias} dias",
                    LocalSolicitacao = r.Armazem?.Nome ?? "-",
                    Autorizacao = it.TamanhoAutorizado ? $"{it.AutorizadoPor} — {it.MotivoAutorizacao}" : "-",
                    Quantidade = it.Quantidade.ToString("0.####", CultureInfo.GetCultureInfo("pt-BR")),
                    Total = it.TotalUnidades.ToString("0.####", CultureInfo.GetCultureInfo("pt-BR")),
                    TipoEntrega = r.TipoEntrega,
                    Status = r.Status.ToString(),
                    ConfirmadoPor = confirmadoPor,
                    Observacao = obs
                });
            }
        }

        // BUG-147: uma única consulta de certificados serve devoluções e trocas (antes eram duas).
        var certNumeros = await _db.ProdutoCertificados.IgnoreQueryFilters().Where(c => c.EmpresaId == empresaId)
            .Select(c => new { c.Id, c.Numero }).ToDictionaryAsync(c => c.Id, c => c.Numero, ct);
        // BUG-147: ficha é comprovante — defesa em profundidade filtrando transações entregues.
        var devolucoes = await _db.Devolucoes.Include(d => d.Armazem).Include(d => d.Itens).ThenInclude(i => i.Produto)
            .Include(d => d.Itens).ThenInclude(i => i.Tamanho)
            .Where(d => d.FuncionarioId == funcionarioId && d.EmpresaId == empresaId && d.Status == StatusRetirada.Entregue).ToListAsync(ct);
        foreach (var d in devolucoes.Where(d => NoPeriodo(d.DataHora)))
        {
            foreach (var it in d.Itens)
            {
                var certDevNumero = it.CertificadoId.HasValue && certNumeros.TryGetValue(it.CertificadoId.Value, out var cdn) ? cdn : "-";
                linhas.Add(new FichaMovimentacaoLinha
                {
                    Quando = d.DataHora, Tipo = "Devolucao", Produto = it.Produto?.Nome ?? "-",
                    Tamanho = it.Tamanho?.Nome ?? "-", Codigo = it.Tamanho?.Codigo ?? "-", Certificado = certDevNumero,
                    DataEntrega = TimeZoneInfo.ConvertTime(d.DataHora, local).ToString("dd/MM/yyyy HH:mm", CultureInfo.GetCultureInfo("pt-BR")),
                    TempoMaxUso = it.Produto != null ? $"{it.Produto.TempoMaximoUsoDias} dias" : "-", LocalSolicitacao = d.Armazem?.Nome ?? "-", Autorizacao = "-",
                    Quantidade = it.Quantidade.ToString("0.####", CultureInfo.GetCultureInfo("pt-BR")),
                    Total = it.TotalUnidades.ToString("0.####", CultureInfo.GetCultureInfo("pt-BR")),
                    TipoEntrega = "-", Status = d.Status.ToString(), ConfirmadoPor = "-", Observacao = d.Observacao ?? ""
                });
            }
        }

        var trocas = await _db.Trocas.Include(t => t.Armazem).Include(t => t.Itens).ThenInclude(i => i.ProdutoDevolvido)
            .Include(t => t.Itens).ThenInclude(i => i.ProdutoNovo)
            .Where(t => t.FuncionarioId == funcionarioId && t.EmpresaId == empresaId && t.Status == StatusRetirada.Entregue).ToListAsync(ct);
        var tamNomes = await _db.ProdutoTamanhos.IgnoreQueryFilters().Where(t => t.EmpresaId == empresaId).ToDictionaryAsync(t => t.Id, t => new { t.Nome, t.Codigo }, ct);
        foreach (var t in trocas.Where(t => NoPeriodo(t.DataHora)))
        {
            foreach (var it in t.Itens)
            {
                var tamNovoNome = tamNomes.GetValueOrDefault(it.TamanhoNovoId)?.Nome ?? "-";
                var tamNovoCodigo = tamNomes.GetValueOrDefault(it.TamanhoNovoId)?.Codigo ?? "-";
                var tamDevNome = tamNomes.GetValueOrDefault(it.TamanhoDevolvidoId)?.Nome ?? "-";
                var certNovoNumero = it.CertificadoNovoId.HasValue && certNumeros.TryGetValue(it.CertificadoNovoId.Value, out var cn) ? cn : "-";
                linhas.Add(new FichaMovimentacaoLinha
                {
                    Quando = t.DataHora, Tipo = "Troca", Produto = it.ProdutoNovo?.Nome ?? "-",
                    Tamanho = tamNovoNome, Codigo = tamNovoCodigo, Certificado = certNovoNumero,
                    DataEntrega = TimeZoneInfo.ConvertTime(t.DataHora, local).ToString("dd/MM/yyyy HH:mm", CultureInfo.GetCultureInfo("pt-BR")),
                    TempoMaxUso = it.ProdutoNovo != null ? $"{it.ProdutoNovo.TempoMaximoUsoDias} dias" : "-", LocalSolicitacao = t.Armazem?.Nome ?? "-",
                    // BUG-148: a autorização R03 da troca (BUG-118) aparece na ficha como na retirada.
                    Autorizacao = it.TamanhoAutorizado ? $"{it.AutorizadoPor} — {it.MotivoAutorizacao}" : "-",
                    Quantidade = it.Quantidade.ToString("0.####", CultureInfo.GetCultureInfo("pt-BR")),
                    Total = it.TotalUnidades.ToString("0.####", CultureInfo.GetCultureInfo("pt-BR")),
                    TipoEntrega = "-", Status = t.Status.ToString(), ConfirmadoPor = "-",
                    Observacao = $"Devolvido: {it.ProdutoDevolvido?.Nome} ({tamDevNome}){(string.IsNullOrWhiteSpace(t.Observacao) ? "" : " — " + t.Observacao)}"
                });
            }
        }

        string codigo;
        // BUG-092.3: 8 bytes aleatórios reais (64 bits), sem nibble de versão do Guid.
        do { codigo = "EPI-" + Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(8)).ToUpperInvariant(); }
        while (await _db.FichasEmitidas.IgnoreQueryFilters().AnyAsync(f => f.CodigoVerificacao == codigo, ct));

        var urlVerificacao = string.IsNullOrWhiteSpace(urlBase)
            ? null
            : $"{urlBase.TrimEnd('/')}/fichas/verificar/{codigo}";
        byte[] qr;
        using (var qrGen = new QRCodeGenerator())
        using (var qrData = qrGen.CreateQrCode(urlVerificacao ?? codigo, QRCodeGenerator.ECCLevel.Q))
        {
            qr = new PngByteQRCode(qrData).GetGraphic(8);
        }

        var emitidoEm = _dt.UtcNow;
        var model = new FichaPdfModel
        {
            NomeEmpresa = empresa.NomeFantasia,
            CnpjEmpresa = empresa.Cnpj,
            LogoBytes = logo,
            FuncionarioNome = func.Nome,
            FuncionarioMatricula = func.Matricula,
            FuncionarioFuncao = func.Funcao?.Nome,
            FuncionarioSetor = func.Setor?.Nome,
            FuncionarioCentroCusto = func.CentroCusto?.Nome,
            FuncionarioCentroCusto2 = func.CentroCusto2?.Nome,
            FuncionarioGrupo = func.Grupo?.Nome,
            FuncionarioDataAdmissao = func.DataAdmissao?.ToString("dd/MM/yyyy"),
            CodigoVerificacao = codigo,
            QrCodePng = qr,
            UrlVerificacao = urlVerificacao,
            EmitidoEmUtc = emitidoEm,
            EmitidoEmLocal = _dt.ParaLocal(emitidoEm).ToString("dd/MM/yyyy HH:mm", CultureInfo.GetCultureInfo("pt-BR")),
            Modelo = snapshot,
            Movimentacoes = linhas
        };

        var pdf = _pdf.Gerar(model);
        var hash = HashUtil.Sha256Hex(pdf);
        var nomeArquivo = $"ficha-{Sanitizar(func.Matricula)}-{Sanitizar(func.Nome)}.pdf";
        Guid id = Guid.Empty;
        if (emitir)
        {
            var storageKey = await _storage.SalvarAsync(empresaId, "fichas", new MemoryStream(pdf), ".pdf", ct);
            var ficha = new FichaEmitida
            {
                EmpresaId = empresaId, FuncionarioId = funcionarioId, ModeloId = modelo.Id,
                ModeloSnapshotJson = JsonSerializer.Serialize(snapshot), CodigoVerificacao = codigo,
                PeriodoInicio = inicio, PeriodoFim = fim, StorageKey = storageKey, HashSha256 = hash,
                EmitidoPorUsuarioId = usuarioId, EmitidoEmUtc = emitidoEm
            };
            _db.FichasEmitidas.Add(ficha);
            await _db.SaveChangesAsync(ct);
            id = ficha.Id;
        }
        return new FichaGerada { Pdf = pdf, NomeArquivo = nomeArquivo, CodigoVerificacao = codigo, Hash = hash, Id = id };
    }

    public static string Sanitizar(string valor)
    {
        var sb = new StringBuilder();
        foreach (var ch in (valor ?? "").Normalize(NormalizationForm.FormD))
        {
            var cat = CharUnicodeInfo.GetUnicodeCategory(ch);
            if (cat == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(ch)) sb.Append(ch);
            else if (ch is ' ' or '-' or '_') sb.Append('-');
        }
        var s = sb.ToString().Trim('-');
        return s.Length == 0 ? "arquivo" : s;
    }
}
