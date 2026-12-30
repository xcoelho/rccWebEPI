using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using NewWebEpi.Application;
using NewWebEpi.Domain;
using NewWebEpi.Infrastructure.Persistence;

namespace NewWebEpi.Infrastructure.Services;

public sealed record ArquivoExportado(byte[] Bytes, string ContentType, string NomeArquivo);

public sealed class ExportacaoDadosService
{
    private readonly AppDbContext _db;
    private readonly IExportService _export;
    private readonly IFileStorageService _storage;
    private readonly IDateTimeProvider _dt;
    private readonly FichaService _fichas;
    private readonly ITenantContext _tenant;
    private readonly ICurrentUser _user;
    private readonly WebhookDispatcher _webhooks;
    private readonly ILogger<ExportacaoDadosService> _log;
    private readonly IConfiguration _cfg;

    public ExportacaoDadosService(AppDbContext db, IExportService export, IFileStorageService storage, IDateTimeProvider dt, FichaService fichas, ITenantContext tenant, ICurrentUser user, WebhookDispatcher webhooks, ILogger<ExportacaoDadosService> log, IConfiguration cfg)
    { _db = db; _export = export; _storage = storage; _dt = dt; _fichas = fichas; _tenant = tenant; _user = user; _webhooks = webhooks; _log = log; _cfg = cfg; }

    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    private string DataLocal(DateTimeOffset utc) => TimeZoneInfo.ConvertTime(utc, _dt.TimeZone).ToString("dd/MM/yyyy HH:mm", PtBr);

    private static bool NoPeriodo(DateOnly d, RelatorioFiltro f) => (!f.Inicio.HasValue || d >= f.Inicio.Value) && (!f.Fim.HasValue || d <= f.Fim.Value);

    private DateOnly DataDe(DateTimeOffset utc) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utc, _dt.TimeZone).DateTime);

    // BUG-064: período em UTC (espelha InicioDiaUtc da tela) para filtrar no SQL ANTES do Take.
    private DateTimeOffset InicioDiaUtc(DateOnly d)
    {
        var local = d.ToDateTime(TimeOnly.MinValue);
        var offset = _dt.TimeZone.GetUtcOffset(local);
        return new DateTimeOffset(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), offset).ToUniversalTime();
    }

    private (DateTimeOffset? Desde, DateTimeOffset? AteExclusivo) PeriodoUtc(RelatorioFiltro f) =>
        (f.Inicio.HasValue ? InicioDiaUtc(f.Inicio.Value) : null,
         f.Fim.HasValue ? InicioDiaUtc(f.Fim.Value.AddDays(1)) : null);

    private const int TetoExportacao = 50000;
    private const int TetoLogs = 10000;

    private static bool Truncou(int totalFiltrado, int teto) => totalFiltrado > teto;

    // Sinal de truncamento da última query (QueryRetiradas é chamado por TabelaRetiradas na mesma operação).
    private bool _ultimaTruncado;

    private IQueryable<Funcionario> QueryFuncionarios(Guid empresaId, RelatorioFiltro f)
    {
        var q = _db.Funcionarios.IgnoreQueryFilters().Where(x => x.EmpresaId == empresaId && x.ExcluidoEmUtc == null);
        if (f.FuncionarioId.HasValue) q = q.Where(x => x.Id == f.FuncionarioId.Value);
        if (f.FuncionarioIds is { Count: > 0 }) q = q.Where(x => f.FuncionarioIds.Contains(x.Id));
        if (f.SetorId.HasValue) q = q.Where(x => x.SetorId == f.SetorId.Value);
        if (f.FuncaoId.HasValue) q = q.Where(x => x.FuncaoId == f.FuncaoId.Value);
        if (f.SetoresPermitidos is not null) { var ids = f.SetoresPermitidos; q = q.Where(x => x.SetorId != null && ids.Contains(x.SetorId.Value)); }
        if (f.GrupoId.HasValue) q = q.Where(x => x.GrupoId == f.GrupoId.Value);
        if (!string.IsNullOrWhiteSpace(f.Texto))
        {
            var t = f.Texto.Trim();
            q = q.Where(x => x.Nome.Contains(t) || x.Matricula.Contains(t));
        }
        return q;
    }

    public async Task<ArquivoExportado> ExportarAsync(Guid empresaId, string tipo, RelatorioFiltro f, CancellationToken ct = default)
    {
        var formato = (TipoExportacao)f.Formato;
        ExportTable tabela = tipo switch
        {
            "setores" => await TabelaSetores(empresaId, f, ct),
            "funcoes" => await TabelaFuncoes(empresaId, f, ct),
            "centros_custo" => await TabelaCentrosCusto(empresaId, f, ct),
            "funcionarios" => await TabelaFuncionarios(empresaId, f, ct),
            "produtos" => await TabelaProdutos(empresaId, f, ct),
            "armazens" => await TabelaArmazens(empresaId, f, ct),
            "estoque" => await TabelaEstoque(empresaId, f, ct),
            "movimentacoes" => await TabelaMovimentacoes(empresaId, f, ct),
            "grupos" => await TabelaGrupos(empresaId, f, ct),
            "maquinas" => await TabelaMaquinas(empresaId, f, ct),
            "retiradas" => await TabelaRetiradas(empresaId, f, ct),
            "devolucoes" => await TabelaDevolucoes(empresaId, f, ct),
            "trocas" => await TabelaTrocas(empresaId, f, ct),
            "treinamentos" => await TabelaTreinamentos(empresaId, f, ct),
            "tempo_uso" => await TabelaTempoUso(empresaId, f, ct),
            "logs_auditoria" => await TabelaLogsAuditoria(empresaId, f, ct),
            "logs_operacionais" => await TabelaLogsOperacionais(empresaId, f, ct),
            _ => throw new InvalidOperationException($"Tipo de exportação desconhecido: {tipo}")
        };
        var bytes = _export.Gerar(tabela, formato);
        var ext = _export.Extensao(formato);
        var sufixo = formato == TipoExportacao.CsvLegado ? "-legado" : "";
        var trunc = tabela.Truncado ? "-truncado" : "";
        return new ArquivoExportado(bytes, _export.ContentType(formato), $"{tipo}{sufixo}{trunc}-{_dt.Hoje:yyyyMMdd}.{ext.TrimStart('.')}");
    }

    private async Task<ExportTable> TabelaSetores(Guid empresaId, RelatorioFiltro f, CancellationToken ct)
    {
        var q = _db.Setores.Where(x => x.EmpresaId == empresaId);
        if (!string.IsNullOrWhiteSpace(f.Texto)) q = q.Where(x => x.Nome.Contains(f.Texto.Trim()));
        var dados = await q.OrderBy(x => x.Nome).ToListAsync(ct);
        return new ExportTable(new[] { "Nome", "Ativo" }, dados.Select(x => new object?[] { x.Nome, x.Ativo ? "Sim" : "Não" }).ToList());
    }

    private async Task<ExportTable> TabelaFuncoes(Guid empresaId, RelatorioFiltro f, CancellationToken ct)
    {
        var q = _db.Funcoes.Where(x => x.EmpresaId == empresaId);
        if (!string.IsNullOrWhiteSpace(f.Texto)) q = q.Where(x => x.Nome.Contains(f.Texto.Trim()));
        var dados = await q.OrderBy(x => x.Nome).ToListAsync(ct);
        return new ExportTable(new[] { "Nome" }, dados.Select(x => new object?[] { x.Nome }).ToList());
    }

    private async Task<ExportTable> TabelaCentrosCusto(Guid empresaId, RelatorioFiltro f, CancellationToken ct)
    {
        var q = _db.CentrosCusto.Where(x => x.EmpresaId == empresaId);
        if (!string.IsNullOrWhiteSpace(f.Texto)) q = q.Where(x => x.Nome.Contains(f.Texto.Trim()) || (x.Codigo != null && x.Codigo.Contains(f.Texto.Trim())));
        var dados = await q.OrderBy(x => x.Nome).ToListAsync(ct);
        return new ExportTable(new[] { "Nome", "Código" }, dados.Select(x => new object?[] { x.Nome, x.Codigo }).ToList());
    }

    private async Task<ExportTable> TabelaFuncionarios(Guid empresaId, RelatorioFiltro f, CancellationToken ct)
    {
        IQueryable<Funcionario> q = QueryFuncionarios(empresaId, f)
            .Include(x => x.Setor).Include(x => x.Funcao).Include(x => x.CentroCusto).Include(x => x.CentroCusto2).Include(x => x.Grupo);
        if (f.Status.HasValue) q = q.Where(x => (int)x.Situacao == f.Status.Value);
        var dados = await q.OrderBy(x => x.Nome).ToListAsync(ct);
        return new ExportTable(
            new[] { "Nome", "Matrícula", "E-mail", "Situação", "Setor", "Função", "Centro de Custo", "Centro de Custo 2", "Grupo", "Tipo de Acesso", "Acesso Web", "Admissão" },
            dados.Select(x => new object?[]
            {
                x.Nome, x.Matricula, x.Email, x.Situacao.ToString(), x.Setor?.Nome, x.Funcao?.Nome,
                x.CentroCusto?.Nome, x.CentroCusto2?.Nome, x.Grupo?.Nome, x.TipoAcesso.ToString(), x.AcessoWeb ? "Sim" : "Não",
                x.DataAdmissao
            }).ToList());
    }

    private async Task<ExportTable> TabelaProdutos(Guid empresaId, RelatorioFiltro f, CancellationToken ct)
    {
        IQueryable<Produto> q = _db.Produtos.IgnoreQueryFilters().Where(x => x.EmpresaId == empresaId && x.ExcluidoEmUtc == null)
            .Include(x => x.Tamanhos).Include(x => x.Certificados);
        if (!string.IsNullOrWhiteSpace(f.Texto)) q = q.Where(x => x.Nome.Contains(f.Texto.Trim()));
        var dados = await q.OrderBy(x => x.Nome).ToListAsync(ct);
        return new ExportTable(
            new[] { "Nome", "Tempo máximo de uso (dias)", "Retirada obrigatória", "Unidades por embalagem", "Unidade de medida", "Permite devolução", "Estoque mínimo", "Tamanhos", "Certificados", "Ativo" },
            dados.Where(x => x.ExcluidoEmUtc == null).Select(x => new object?[]
            {
                x.Nome, x.TempoMaximoUsoDias, x.RetiradaObrigatoria == 0 ? "Herdar" : x.RetiradaObrigatoria == 1 ? "Habilitada" : "Desabilitada",
                x.UnidadesPorEmbalagem, x.UnidadeMedida, x.PermiteDevolucao ? "Sim" : "Não", x.EstoqueMinimo,
                string.Join(", ", x.Tamanhos.Where(t => t.ExcluidoEmUtc == null).Select(t => t.Nome)),
                string.Join(", ", x.Certificados.Where(c => c.ExcluidoEmUtc == null).Select(c => c.Numero)),
                x.Ativo ? "Sim" : "Não"
            }).ToList());
    }

    private async Task<ExportTable> TabelaArmazens(Guid empresaId, RelatorioFiltro f, CancellationToken ct)
    {
        var dados = await _db.Armazens.Where(x => x.EmpresaId == empresaId).OrderBy(x => x.Nome).ToListAsync(ct);
        return new ExportTable(new[] { "Nome", "Tipo", "Ativo" },
            dados.Select(x => new object?[] { x.Nome, x.Tipo == TipoArmazem.PontoEntrega ? "Ponto de Entrega" : "Estoque", x.Ativo ? "Sim" : "Não" }).ToList());
    }

    private async Task<ExportTable> TabelaEstoque(Guid empresaId, RelatorioFiltro f, CancellationToken ct)
    {
        var regras = await _db.RegrasNegocio.AsNoTracking().FirstOrDefaultAsync(r => r.EmpresaId == empresaId, ct) ?? new RegraNegocio();
        var q = _db.SaldosEstoque.AsNoTracking().Include(s => s.Armazem).Include(s => s.Produto).Include(s => s.Tamanho).Include(s => s.Certificado)
            .Where(s => s.EmpresaId == empresaId);
        if (f.ArmazemId.HasValue) q = q.Where(s => s.ArmazemId == f.ArmazemId.Value);
        if (f.ProdutoId.HasValue) q = q.Where(s => s.ProdutoId == f.ProdutoId.Value);
        if (!string.IsNullOrWhiteSpace(f.Texto)) q = q.Where(s => s.Produto!.Nome.Contains(f.Texto.Trim()));
        var dados = await q.OrderBy(s => s.Produto!.Nome).ThenBy(s => s.Tamanho!.Nome).ToListAsync(ct);
        return new ExportTable(
            new[] { "Armazém", "Produto", "Tamanho", "Certificado", "Quantidade", "Estoque mínimo", "Situação" },
            dados.Select(s =>
            {
                // BUG-063: mínimo unificado saldo > produto > padrão.
                var min = s.EstoqueMinimo ?? s.Produto!.EstoqueMinimo ?? regras.EstoqueBaixoPadrao;
                var sit = s.Quantidade <= 0 ? "Sem estoque" : s.Quantidade <= min ? "Estoque baixo" : "Normal";
                return new object?[] { s.Armazem?.Nome, s.Produto?.Nome, s.Tamanho?.Nome, s.Certificado?.Numero, s.Quantidade, min, sit };
            }).ToList());
    }

    private async Task<ExportTable> TabelaMovimentacoes(Guid empresaId, RelatorioFiltro f, CancellationToken ct)
    {
        var q = _db.MovimentacoesEstoque.AsNoTracking().Where(m => m.EmpresaId == empresaId);
        if (f.ArmazemId.HasValue) q = q.Where(m => m.ArmazemId == f.ArmazemId.Value);
        if (f.ProdutoId.HasValue) q = q.Where(m => m.ProdutoId == f.ProdutoId.Value);
        var (desdeMov, ateMov) = PeriodoUtc(f);
        if (desdeMov.HasValue) q = q.Where(m => m.CriadoEmUtc >= desdeMov.Value);
        if (ateMov.HasValue) q = q.Where(m => m.CriadoEmUtc < ateMov.Value);
        var totalMov = await q.CountAsync(ct);
        var filtradas = await q.OrderByDescending(m => m.CriadoEmUtc).Take(TetoExportacao).ToListAsync(ct);
        var armazens = await _db.Armazens.IgnoreQueryFilters().Where(a => a.EmpresaId == empresaId).ToDictionaryAsync(a => a.Id, a => a.Nome, ct);
        var produtos = await _db.Produtos.IgnoreQueryFilters().Where(p => p.EmpresaId == empresaId).ToDictionaryAsync(p => p.Id, p => p.Nome, ct);
        var tamanhos = await _db.ProdutoTamanhos.IgnoreQueryFilters().Where(t => t.EmpresaId == empresaId).ToDictionaryAsync(t => t.Id, t => t.Nome, ct);
        return new ExportTable
        {
            Truncado = Truncou(totalMov, TetoExportacao),
            Cabecalhos = new[] { "Data/Hora", "Tipo", "Armazém", "Produto", "Tamanho", "Quantidade", "Anterior", "Posterior", "Origem", "Motivo" },
            Linhas = filtradas.Select(m => new object?[]
            {
                DataLocal(m.CriadoEmUtc), m.Tipo.ToString(), armazens.GetValueOrDefault(m.ArmazemId), produtos.GetValueOrDefault(m.ProdutoId),
                tamanhos.GetValueOrDefault(m.TamanhoId), m.Quantidade, m.QuantidadeAnterior, m.QuantidadePosterior, m.Origem.ToString(), m.Motivo
            }).ToList()
        };
    }

    private async Task<ExportTable> TabelaGrupos(Guid empresaId, RelatorioFiltro f, CancellationToken ct)
    {
        var grupos = await _db.Grupos.Include(g => g.Produtos).ThenInclude(p => p.Produto).Include(g => g.Treinamentos)
            .Where(g => g.EmpresaId == empresaId).OrderBy(g => g.Nome).ToListAsync(ct);
        var linhas = new List<object?[]>();
        foreach (var g in grupos)
        {
            if (g.Produtos.Count == 0)
                linhas.Add(new object?[] { g.Nome, "", "", "", "" });
            foreach (var p in g.Produtos)
                linhas.Add(new object?[] { g.Nome, p.Produto?.Nome, p.Quantidade, p.PeriodoDias, "" });
        }
        return new ExportTable(new[] { "Grupo", "Produto", "Quantidade", "Período (dias)", "Observação" }, linhas);
    }

    private async Task<ExportTable> TabelaMaquinas(Guid empresaId, RelatorioFiltro f, CancellationToken ct)
    {
        var dados = await _db.Maquinas.Include(m => m.Canais).Where(m => m.EmpresaId == empresaId).OrderBy(m => m.Nome).ToListAsync(ct);
        return new ExportTable(new[] { "Código", "Nome", "Versão", "Status", "Última sincronização", "Envios pendentes", "Saúde", "Canais" },
            dados.Select(m => new object?[] { m.Codigo, m.Nome, m.VersaoApp, m.Status.ToString(), m.UltimaSincronizacaoEmUtc.HasValue ? DataLocal(m.UltimaSincronizacaoEmUtc.Value) : "", m.EnviosPendentes, m.Saude, m.Canais.Count }).ToList());
    }

    private async Task<List<Retirada>> QueryRetiradas(Guid empresaId, RelatorioFiltro f, CancellationToken ct)
    {
        var q = _db.Retiradas.AsNoTracking().Include(r => r.Funcionario).ThenInclude(x => x!.Setor)
            .Include(r => r.Funcionario).ThenInclude(x => x!.CentroCusto).Include(r => r.Funcionario).ThenInclude(x => x!.CentroCusto2)
            .Include(r => r.Armazem).Include(r => r.Itens).ThenInclude(i => i.Produto).Include(r => r.Itens).ThenInclude(i => i.Tamanho)
            .Include(r => r.Itens).ThenInclude(i => i.Certificado)
            .Where(r => r.EmpresaId == empresaId);
        if (f.FuncionarioId.HasValue) q = q.Where(r => r.FuncionarioId == f.FuncionarioId.Value);
        if (f.SetorId.HasValue) q = q.Where(r => r.Funcionario!.SetorId == f.SetorId.Value);
        if (f.CentroCustoId.HasValue) q = q.Where(r => r.Funcionario!.CentroCustoId == f.CentroCustoId.Value);
        if (f.CentroCusto2Id.HasValue) q = q.Where(r => r.Funcionario!.CentroCusto2Id == f.CentroCusto2Id.Value);
        if (f.ArmazemId.HasValue) q = q.Where(r => r.ArmazemId == f.ArmazemId.Value);
        if (f.ProdutoId.HasValue) q = q.Where(r => r.Itens.Any(i => i.ProdutoId == f.ProdutoId.Value));
        if (f.Status.HasValue) q = q.Where(r => (int)r.Status == f.Status.Value);
        if (f.ComConfirmacao.HasValue)
            q = f.ComConfirmacao.Value
                ? q.Where(r => _db.ConfirmacoesEntrega.Any(c => c.EmpresaId == empresaId && c.RetiradaId == r.Id))
                : q.Where(r => !_db.ConfirmacoesEntrega.Any(c => c.EmpresaId == empresaId && c.RetiradaId == r.Id));
        if (!string.IsNullOrWhiteSpace(f.StatusAprovacao)) q = q.Where(r => r.StatusAprovacao == f.StatusAprovacao);
        if (!string.IsNullOrWhiteSpace(f.TipoEntrega)) q = q.Where(r => r.TipoEntrega == f.TipoEntrega);
        if (f.SetoresPermitidos is not null) { var ids = f.SetoresPermitidos; q = q.Where(r => r.Funcionario!.SetorId != null && ids.Contains(r.Funcionario.SetorId.Value)); }
        if (!string.IsNullOrWhiteSpace(f.Texto)) { var t = f.Texto.Trim(); q = q.Where(r => r.Funcionario!.Nome.Contains(t) || r.Funcionario.Matricula.Contains(t)); }
        var (desdeRet, ateRet) = PeriodoUtc(f);
        if (desdeRet.HasValue) q = q.Where(r => r.DataEntrega >= desdeRet.Value);
        if (ateRet.HasValue) q = q.Where(r => r.DataEntrega < ateRet.Value);
        var totalRet = await q.CountAsync(ct);
        var dados = await q.OrderByDescending(r => r.DataEntrega).Take(TetoExportacao).ToListAsync(ct);
        _ultimaTruncado = Truncou(totalRet, TetoExportacao);
        return dados;
    }

    private async Task<ExportTable> TabelaRetiradas(Guid empresaId, RelatorioFiltro f, CancellationToken ct)
    {
        _ultimaTruncado = false;
        var dados = await QueryRetiradas(empresaId, f, ct);
        var ids = dados.Select(r => r.Id).ToList();
        var confirmacoes = ids.Count == 0
            ? new Dictionary<Guid, ConfirmacaoEntrega>()
            : (await _db.ConfirmacoesEntrega.AsNoTracking().Where(c => c.EmpresaId == empresaId && ids.Contains(c.RetiradaId)).ToListAsync(ct))
                .GroupBy(c => c.RetiradaId).ToDictionary(g => g.Key, g => g.First());
        static string RotuloConfirmacao(ConfirmacaoEntrega? c) => c == null ? "" : c.Metodo switch
        {
            MetodoConfirmacaoEntrega.BiometriaFacial => $"Biometria facial ({c.CodigoVerificacao})",
            MetodoConfirmacaoEntrega.SenhaDispositivo => $"Senha do dispositivo ({c.CodigoVerificacao})",
            _ => $"Autorização do supervisor ({c.CodigoVerificacao})"
        };
        if ((TipoExportacao)f.Formato == TipoExportacao.CsvLegado)
        {
            var linhasLegado = new List<object?[]>();
            foreach (var r in dados)
                foreach (var i in r.Itens)
                    linhasLegado.Add(new object?[]
                    {
                        r.Funcionario?.Nome, r.Funcionario?.Matricula, i.Produto?.Nome, i.Tamanho?.Nome, i.CodigoTamanho,
                        i.CaNumero ?? i.Certificado?.Numero, r.Armazem?.Nome, i.Quantidade, i.TotalUnidades, r.Status.ToString(),
                        DataLocal(r.DataEntrega), r.TipoEntrega, r.Observacao, RotuloConfirmacao(confirmacoes.GetValueOrDefault(r.Id))
                    });
            return new ExportTable(new[] { "Funcionario", "Matricula", "Produto", "Tamanho", "Codigo", "Certificado", "Ponto de Entrega", "Quantidade", "Total de Unidades", "Status", "Data Entrega", "Tipo Entrega", "Observacao", "Confirmacao" }, linhasLegado) { Truncado = _ultimaTruncado };
        }
        var linhas = new List<object?[]>();
        foreach (var r in dados)
        {
            if (r.Itens.Count == 0)
            {
                linhas.Add(new object?[] { r.Funcionario?.Nome, r.Funcionario?.Matricula, "", "", "", r.Armazem?.Nome, 0, 0, r.Status.ToString(), r.TipoEntrega, DataLocal(r.DataEntrega), r.Observacao, RotuloConfirmacao(confirmacoes.GetValueOrDefault(r.Id)) });
                continue;
            }
            foreach (var i in r.Itens)
                linhas.Add(new object?[]
                {
                    r.Funcionario?.Nome, r.Funcionario?.Matricula, i.Produto?.Nome, $"{i.Tamanho?.Nome} ({i.CodigoTamanho ?? i.Tamanho?.Codigo})",
                    i.CaNumero ?? i.Certificado?.Numero ?? "", r.Armazem?.Nome, i.Quantidade, i.TotalUnidades, r.Status.ToString(),
                    r.TipoEntrega, DataLocal(r.DataEntrega), r.Observacao, RotuloConfirmacao(confirmacoes.GetValueOrDefault(r.Id))
                });
        }
        return new ExportTable(new[] { "Funcionário", "Matrícula", "Produto", "Tamanho", "Certificado", "Ponto de Entrega", "Qtd", "Total de Unidades", "Status", "Tipo de Entrega", "Data/Hora", "Observação", "Confirmação" }, linhas) { Truncado = _ultimaTruncado };
    }

    private async Task<ExportTable> TabelaDevolucoes(Guid empresaId, RelatorioFiltro f, CancellationToken ct)
    {
        var q = _db.Devolucoes.AsNoTracking().Include(d => d.Funcionario).Include(d => d.Armazem).Include(d => d.Itens).ThenInclude(i => i.Produto)
            .Include(d => d.Itens).ThenInclude(i => i.Tamanho).Where(d => d.EmpresaId == empresaId);
        if (f.FuncionarioId.HasValue) q = q.Where(d => d.FuncionarioId == f.FuncionarioId.Value);
        if (f.SetorId.HasValue) q = q.Where(d => d.Funcionario!.SetorId == f.SetorId.Value);
        if (f.ArmazemId.HasValue) q = q.Where(d => d.ArmazemId == f.ArmazemId.Value);
        if (f.ProdutoId.HasValue) q = q.Where(d => d.Itens.Any(i => i.ProdutoId == f.ProdutoId.Value));
        if (f.Status.HasValue) q = q.Where(d => (int)d.Status == f.Status.Value);
        if (!string.IsNullOrWhiteSpace(f.Texto))
        {
            var t = f.Texto.Trim();
            q = q.Where(d => d.Funcionario!.Nome.Contains(t) || d.Funcionario.Matricula.Contains(t));
        }
        if (f.SetoresPermitidos is not null) { var ids = f.SetoresPermitidos; q = q.Where(d => d.Funcionario!.SetorId != null && ids.Contains(d.Funcionario.SetorId.Value)); }
        var (desdeDev, ateDev) = PeriodoUtc(f);
        if (desdeDev.HasValue) q = q.Where(d => d.DataHora >= desdeDev.Value);
        if (ateDev.HasValue) q = q.Where(d => d.DataHora < ateDev.Value);
        var totalDev = await q.CountAsync(ct);
        var dados = await q.OrderByDescending(d => d.DataHora).Take(TetoExportacao).ToListAsync(ct);
        var linhas = new List<object?[]>();
        foreach (var d in dados)
            foreach (var i in d.Itens)
                linhas.Add(new object?[] { d.Funcionario?.Nome, d.Funcionario?.Matricula, i.Produto?.Nome, i.Tamanho?.Nome, d.Armazem?.Nome, i.Quantidade, i.TotalUnidades, d.Status.ToString(), DataLocal(d.DataHora), d.Observacao });
        return new ExportTable(new[] { "Funcionário", "Matrícula", "Produto", "Tamanho", "Ponto de Devolução", "Qtd", "Total de Unidades", "Status", "Data/Hora", "Observação" }, linhas) { Truncado = Truncou(totalDev, TetoExportacao) };
    }

    private async Task<ExportTable> TabelaTrocas(Guid empresaId, RelatorioFiltro f, CancellationToken ct)
    {
        var q = _db.Trocas.AsNoTracking().Include(t => t.Funcionario).Include(t => t.Armazem).Include(t => t.Itens).ThenInclude(i => i.ProdutoDevolvido)
            .Include(t => t.Itens).ThenInclude(i => i.ProdutoNovo)
            .Where(t => t.EmpresaId == empresaId);
        if (f.FuncionarioId.HasValue) q = q.Where(t => t.FuncionarioId == f.FuncionarioId.Value);
        if (f.SetorId.HasValue) q = q.Where(t => t.Funcionario!.SetorId == f.SetorId.Value);
        if (f.ArmazemId.HasValue) q = q.Where(t => t.ArmazemId == f.ArmazemId.Value);
        if (f.ProdutoId.HasValue) q = q.Where(t => t.Itens.Any(i => i.ProdutoDevolvidoId == f.ProdutoId.Value || i.ProdutoNovoId == f.ProdutoId.Value));
        if (!string.IsNullOrWhiteSpace(f.Texto))
        {
            var t = f.Texto.Trim();
            q = q.Where(x => x.Funcionario!.Nome.Contains(t) || x.Funcionario.Matricula.Contains(t));
        }
        if (f.SetoresPermitidos is not null) { var ids = f.SetoresPermitidos; q = q.Where(t => t.Funcionario!.SetorId != null && ids.Contains(t.Funcionario.SetorId.Value)); }
        var (desdeTro, ateTro) = PeriodoUtc(f);
        if (desdeTro.HasValue) q = q.Where(t => t.DataHora >= desdeTro.Value);
        if (ateTro.HasValue) q = q.Where(t => t.DataHora < ateTro.Value);
        var totalTro = await q.CountAsync(ct);
        var dados = await q.OrderByDescending(t => t.DataHora).Take(TetoExportacao).ToListAsync(ct);
        var tamanhos = await _db.ProdutoTamanhos.IgnoreQueryFilters().Where(x => x.EmpresaId == empresaId).ToDictionaryAsync(t => t.Id, t => t.Nome, ct);
        var linhas = new List<object?[]>();
        foreach (var t in dados)
            foreach (var i in t.Itens)
                // BUG-148: inclui a autorização R03 da troca (mesma informação da retirada).
                linhas.Add(new object?[] { t.Funcionario?.Nome, t.Funcionario?.Matricula, i.ProdutoDevolvido?.Nome, tamanhos.GetValueOrDefault(i.TamanhoDevolvidoId), i.ProdutoNovo?.Nome, tamanhos.GetValueOrDefault(i.TamanhoNovoId), i.Quantidade, i.TotalUnidades, t.Armazem?.Nome, t.Status.ToString(), DataLocal(t.DataHora), i.TamanhoAutorizado ? "Sim" : "Não", i.AutorizadoPor, i.MotivoAutorizacao, t.Observacao });
        return new ExportTable(new[] { "Funcionário", "Matrícula", "Produto Devolvido", "Tamanho Devolvido", "Novo Produto", "Tamanho Novo", "Qtd", "Total de Unidades", "Ponto de Troca", "Status", "Data/Hora", "Tamanho Autorizado", "Autorizado Por", "Motivo Autorização", "Observação" }, linhas) { Truncado = Truncou(totalTro, TetoExportacao) };
    }

    private async Task<ExportTable> TabelaTreinamentos(Guid empresaId, RelatorioFiltro f, CancellationToken ct)
    {
        var q = _db.TreinamentoRegistros.AsNoTracking().Include(r => r.Treinamento).Include(r => r.Funcionario).Where(r => r.EmpresaId == empresaId);
        if (f.TreinamentoId.HasValue) q = q.Where(r => r.TreinamentoId == f.TreinamentoId.Value);
        if (f.FuncionarioId.HasValue) q = q.Where(r => r.FuncionarioId == f.FuncionarioId.Value);
        if (f.GrupoId.HasValue) q = q.Where(r => r.Funcionario!.GrupoId == f.GrupoId.Value);
        if (f.SetorId.HasValue) q = q.Where(r => r.Funcionario!.SetorId == f.SetorId.Value);
        if (f.Status.HasValue) q = q.Where(r => (int)r.Status == f.Status.Value);
        if (!string.IsNullOrWhiteSpace(f.Texto))
        {
            var t = f.Texto.Trim();
            q = q.Where(r => r.Funcionario!.Nome.Contains(t) || r.Funcionario.Matricula.Contains(t));
        }
        if (f.SetoresPermitidos is not null) { var ids = f.SetoresPermitidos; q = q.Where(r => r.Funcionario!.SetorId != null && ids.Contains(r.Funcionario.SetorId.Value)); }
        var (desdeTrn, ateTrn) = PeriodoUtc(f);
        if (desdeTrn.HasValue) q = q.Where(r => r.DataHora >= desdeTrn.Value);
        if (ateTrn.HasValue) q = q.Where(r => r.DataHora < ateTrn.Value);
        var totalTrn = await q.CountAsync(ct);
        var dados = await q.OrderByDescending(r => r.DataHora).Take(TetoExportacao).ToListAsync(ct);
        return new ExportTable(new[] { "Treinamento", "Funcionário", "Matrícula", "Status", "Origem", "Data/Hora", "Duração (s)" },
            dados.Select(r => new object?[] { r.Treinamento?.Nome, r.Funcionario?.Nome, r.Funcionario?.Matricula, r.Status.ToString(), r.Origem.ToString(), DataLocal(r.DataHora), r.DuracaoSegundos }).ToList())
            { Truncado = Truncou(totalTrn, TetoExportacao) };
    }

    private async Task<ExportTable> TabelaTempoUso(Guid empresaId, RelatorioFiltro f, CancellationToken ct)
    {
        var q = _db.TempoUsoEpiSnapshots.AsNoTracking().Include(s => s.Funcionario).ThenInclude(x => x!.Setor).Include(s => s.Produto)
            .Where(s => s.EmpresaId == empresaId);
        if (f.FuncionarioId.HasValue) q = q.Where(s => s.FuncionarioId == f.FuncionarioId.Value);
        if (f.Status.HasValue) q = q.Where(s => (int)s.Status == f.Status.Value);
        if (f.SetorId.HasValue) q = q.Where(s => s.Funcionario!.SetorId == f.SetorId.Value);
        if (f.ProdutoId.HasValue) q = q.Where(s => s.ProdutoId == f.ProdutoId.Value);
        if (!string.IsNullOrWhiteSpace(f.Texto))
        {
            var t = f.Texto.Trim();
            q = q.Where(s => s.Funcionario!.Nome.Contains(t) || s.Funcionario.Matricula.Contains(t));
        }
        if (f.SetoresPermitidos is not null) { var ids = f.SetoresPermitidos; q = q.Where(s => s.Funcionario!.SetorId != null && ids.Contains(s.Funcionario.SetorId.Value)); }
        var dados = await q.OrderBy(s => s.DiasRestantes).ToListAsync(ct);
        return new ExportTable(
            new[] { "Funcionário", "Matrícula", "Setor", "Produto", "Status", "Dias restantes", "Vencimento", "Última retirada deste EPI", "Última retirada (qualquer EPI)" },
            dados.Select(s => new object?[]
            {
                s.Funcionario?.Nome, s.Funcionario?.Matricula, s.Funcionario?.Setor?.Nome, s.Produto?.Nome,
                Regras.DescreverStatusUso(s.Status, s.DiasRestantes), s.DiasRestantes, s.DataVencimento,
                s.UltimaRetiradaProdutoEmUtc.HasValue ? DataLocal(s.UltimaRetiradaProdutoEmUtc.Value) : "",
                s.UltimaRetiradaEmUtc.HasValue ? DataLocal(s.UltimaRetiradaEmUtc.Value) : ""
            }).ToList());
    }

    private async Task<ExportTable> TabelaLogsAuditoria(Guid empresaId, RelatorioFiltro f, CancellationToken ct)
    {
        var q = _db.AuditLogs.AsNoTracking().Where(a => a.EmpresaId == empresaId);
        if (!string.IsNullOrWhiteSpace(f.Acao)) q = q.Where(a => a.Acao == f.Acao);
        if (!string.IsNullOrWhiteSpace(f.Texto))
        {
            var t = f.Texto.Trim();
            q = q.Where(a => a.Entidade.Contains(t) || (a.Descricao != null && a.Descricao.Contains(t)) || (a.UsuarioNome != null && a.UsuarioNome.Contains(t)) || (a.UsuarioEmail != null && a.UsuarioEmail.Contains(t)));
        }
        var (desdeAud, ateAud) = PeriodoUtc(f);
        if (desdeAud.HasValue) q = q.Where(a => a.CriadoEmUtc >= desdeAud.Value);
        if (ateAud.HasValue) q = q.Where(a => a.CriadoEmUtc < ateAud.Value);
        var totalAud = await q.CountAsync(ct);
        var dados = await q.OrderByDescending(a => a.CriadoEmUtc).Take(TetoLogs).ToListAsync(ct);
        return new ExportTable(new[] { "Data/Hora", "Ação", "Entidade", "EntidadeId", "Usuário", "E-mail", "Origem", "Descrição", "IP" },
            dados.Select(a => new object?[] { DataLocal(a.CriadoEmUtc), a.Acao, a.Entidade, a.EntidadeId, a.UsuarioNome, a.UsuarioEmail, a.Origem, a.Descricao, a.Ip }).ToList())
            { Truncado = Truncou(totalAud, TetoLogs) };
    }

    private async Task<ExportTable> TabelaLogsOperacionais(Guid empresaId, RelatorioFiltro f, CancellationToken ct)
    {
        var q = _db.LogsOperacionais.AsNoTracking().Where(l => l.EmpresaId == empresaId);
        if (f.Origem.HasValue) q = q.Where(l => (int)l.Origem == f.Origem.Value);
        if (f.MaquinaId.HasValue) q = q.Where(l => l.MaquinaId == f.MaquinaId.Value);
        if (!string.IsNullOrWhiteSpace(f.Categoria)) q = q.Where(l => l.Categoria == f.Categoria);
        if (!string.IsNullOrWhiteSpace(f.Acao)) q = q.Where(l => l.Acao == f.Acao);
        var (desdeLog, ateLog) = PeriodoUtc(f);
        if (desdeLog.HasValue) q = q.Where(l => l.CriadoEmUtc >= desdeLog.Value);
        if (ateLog.HasValue) q = q.Where(l => l.CriadoEmUtc < ateLog.Value);
        var totalLog = await q.CountAsync(ct);
        var dados = await q.OrderByDescending(l => l.CriadoEmUtc).Take(TetoLogs).ToListAsync(ct);
        return new ExportTable(new[] { "Data/Hora", "Categoria", "Ação", "Título", "Descrição", "Origem" },
            dados.Select(l => new object?[] { DataLocal(l.CriadoEmUtc), l.Categoria, l.Acao, l.Titulo, l.Descricao, l.Origem.ToString() }).ToList())
            { Truncado = Truncou(totalLog, TetoLogs) };
    }

    public async Task ExecutarExportacaoJobAsync(Guid exportacaoId, CancellationToken ct = default)
    {
        // Job roda sem tenant: sem bypass, a RLS fail-closed (Onda 2) bloqueia SELECT/UPDATE.
        _tenant.DefinirBypass(true);
        var exp = await _db.Exportacoes.FirstOrDefaultAsync(e => e.Id == exportacaoId, ct);
        if (exp == null) return;
        exp.Status = StatusExportacao.Processando;
        exp.IniciadoEmUtc = _dt.UtcNow;
        await _db.SaveChangesAsync(ct);
        try
        {
            if (exp.Tipo == "fichas_zip")
            {
                await ExecutarLoteFichasAsync(exp, ct);
                return;
            }
            var filtro = JsonSerializer.Deserialize<RelatorioFiltro>(exp.ParametrosJson) ?? new();
            var arquivo = await ExportarAsync(exp.EmpresaId, exp.Tipo, filtro, ct);
            exp.Total = arquivo.Bytes.Length;
            exp.StorageKey = await _storage.SalvarAsync(exp.EmpresaId, "exportacoes", new MemoryStream(arquivo.Bytes), Path.GetExtension(arquivo.NomeArquivo), ct);
            exp.NomeArquivo = arquivo.NomeArquivo;
            exp.Status = StatusExportacao.Concluida;
            exp.Progresso = 100;
            exp.ConcluidoEmUtc = _dt.UtcNow;
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Falha ao gerar exportação {ExportacaoId} do tipo {Tipo}.", exp.Id, exp.Tipo);
            exp.Status = StatusExportacao.Falha;
            exp.MensagemErro = "Não foi possível gerar a exportação. Tente novamente ou fale com o administrador.";
            exp.ConcluidoEmUtc = _dt.UtcNow;
        }
        await _db.SaveChangesAsync(ct);
    }

    private async Task<string> UrlBaseFichasAsync(Guid empresaId, CancellationToken ct)
    {
        var configurada = (_cfg["App:BaseUrl"] ?? "").Trim();
        if (!string.IsNullOrWhiteSpace(configurada)) return configurada.TrimEnd('/');
        var dominioBase = (_cfg["Tenant:BaseDomain"] ?? "").Trim().Trim('.');
        if (string.IsNullOrWhiteSpace(dominioBase)) return "";
        var slug = await _db.Empresas.AsNoTracking().Where(e => e.Id == empresaId).Select(e => e.Slug).FirstOrDefaultAsync(ct);
        if (string.IsNullOrWhiteSpace(slug)) return "";
        var esquema = string.Equals(dominioBase, "localhost", StringComparison.OrdinalIgnoreCase) ? "http" : "https";
        return $"{esquema}://{slug}.{dominioBase}";
    }

    private async Task ExecutarLoteFichasAsync(Exportacao exp, CancellationToken ct)
    {
        var f = JsonSerializer.Deserialize<RelatorioFiltro>(exp.ParametrosJson) ?? new();
        var q = _db.Funcionarios.IgnoreQueryFilters().Where(x => x.EmpresaId == exp.EmpresaId && x.ExcluidoEmUtc == null);
        if (f.FuncionarioIds is { Count: > 0 }) q = q.Where(x => f.FuncionarioIds.Contains(x.Id));
        else if (!f.IncluirInativos) q = q.Where(x => x.Situacao == SituacaoFuncionario.Ativo);
        if (f.SetorId.HasValue) q = q.Where(x => x.SetorId == f.SetorId.Value);
        if (f.SetoresPermitidos is not null) { var ids = f.SetoresPermitidos; q = q.Where(x => x.SetorId != null && ids.Contains(x.SetorId.Value)); }
        var funcs = await q.OrderBy(x => x.Nome).ToListAsync(ct);
        exp.Total = funcs.Count;
        exp.Status = StatusExportacao.Processando;
        await _db.SaveChangesAsync(ct);

        var motivos = new List<string>();
        var pdfs = 0;
        var processados = 0;
        // BUG-072: ZIP em arquivo temporário em disco (streaming), sem ToArray()/MemoryStream integral.
        var caminhoTemp = Path.Combine(Path.GetTempPath(), $"fichas-{exp.Id:N}.zip");
        try
        {
            using var ms = new FileStream(caminhoTemp, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 81920, FileOptions.SequentialScan);
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            {
                foreach (var fn in funcs)
                {
                    try
                    {
                        var temMov = await _db.Retiradas.AnyAsync(r => r.EmpresaId == exp.EmpresaId && r.FuncionarioId == fn.Id, ct)
                            || await _db.Devolucoes.AnyAsync(r => r.EmpresaId == exp.EmpresaId && r.FuncionarioId == fn.Id, ct)
                            || await _db.Trocas.AnyAsync(r => r.EmpresaId == exp.EmpresaId && r.FuncionarioId == fn.Id, ct);
                        if (!temMov && !f.GerarSemMovimentacoes)
                        {
                            motivos.Add($"{fn.Matricula} - {fn.Nome}: sem movimentações registradas.");
                        }
                        else
                        {
                            var gerada = await _fichas.GerarAsync(exp.EmpresaId, fn.Id, f.ModeloId, f.Inicio, f.Fim, exp.UsuarioId, await UrlBaseFichasAsync(exp.EmpresaId, ct), true, ct);
                            try
                            {
                                await _webhooks.EnviarAsync(exp.EmpresaId, "ficha.emitida", new { fichaId = gerada.Id, codigo = gerada.CodigoVerificacao, funcionarioId = fn.Id, matricula = fn.Matricula }, ct);
                            }
                            catch { }
                            var entry = zip.CreateEntry($"{FichaService.Sanitizar(fn.Matricula)}-{FichaService.Sanitizar(fn.Nome)}.pdf");
                            using var es = entry.Open();
                            await es.WriteAsync(gerada.Pdf, ct);
                            pdfs++;
                        }
                    }
                    catch (Exception ex)
                    {
                        _log.LogError(ex, "Falha ao gerar ficha do funcionário {Matricula} na exportação {ExportacaoId}.", fn.Matricula, exp.Id);
                        motivos.Add($"{fn.Matricula} - {fn.Nome}: falha ao gerar ficha (consulte os logs).");
                    }
                    processados++;
                    exp.Progresso = (int)(processados * 100.0 / Math.Max(1, funcs.Count));
                    if (processados % 5 == 0 || processados == funcs.Count) await _db.SaveChangesAsync(ct);
                }
                if (motivos.Count > 0)
                {
                    var entry = zip.CreateEntry("relatorio-motivos.txt");
                    await using var sw = new StreamWriter(entry.Open(), new UTF8Encoding(true));
                    await sw.WriteLineAsync("Relatório de motivos — Fichas de EPI em lote");
                    await sw.WriteLineAsync($"Gerado em {_dt.ParaLocal(_dt.UtcNow):dd/MM/yyyy HH:mm} · PDFs gerados: {pdfs} · Sem ficha: {motivos.Count}");
                    await sw.WriteLineAsync(new string('-', 60));
                    foreach (var m in motivos) await sw.WriteLineAsync(m);
                }
            }
            ms.Position = 0;
            exp.StorageKey = await _storage.SalvarAsync(exp.EmpresaId, "exportacoes", ms, ".zip", ct);
        }
        finally
        {
            // BUG-147: remove o temporário sempre (inclusive em exceção); o `using var ms` acima já
            // foi descartado ao fim do bloco try, então o delete funciona também no Windows.
            try { if (File.Exists(caminhoTemp)) File.Delete(caminhoTemp); } catch { }
        }
        exp.NomeArquivo = $"fichas-epi-{_dt.ParaLocal(_dt.UtcNow):yyyyMMdd-HHmm}.zip";
        exp.Status = StatusExportacao.Concluida;
        exp.Progresso = 100;
        exp.ConcluidoEmUtc = _dt.UtcNow;
        exp.MensagemErro = motivos.Count > 0 ? $"{pdfs} PDF(s) gerado(s); {motivos.Count} funcionário(s) sem ficha." : $"{pdfs} PDF(s) gerado(s).";
    }
}
