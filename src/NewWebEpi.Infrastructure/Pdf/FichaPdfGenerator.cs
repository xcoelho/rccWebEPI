using System.Globalization;
using System.Text.Json;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using NewWebEpi.Application;
using NewWebEpi.Domain;

namespace NewWebEpi.Infrastructure.Pdf;

public sealed class FichaPdfGenerator : IPdfFichaGenerator
{
    public FichaPdfGenerator()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public byte[] Gerar(FichaPdfModel modelo) => Construir(modelo).GeneratePdf();

    public byte[] RenderizarPng(FichaPdfModel modelo, int pagina = 1)
    {
        var doc = Construir(modelo);
        var dir = Path.Combine(Path.GetTempPath(), "newwebepi-png-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            doc.GenerateImages(i => Path.Combine(dir, $"pagina-{i + 1:000}.png"));
            var arquivos = Directory.GetFiles(dir, "pagina-*.png").OrderBy(f => f, StringComparer.Ordinal).ToList();
            if (arquivos.Count == 0) throw new InvalidOperationException("Nenhuma página gerada.");
            var idx = Math.Clamp(pagina - 1, 0, arquivos.Count - 1);
            return File.ReadAllBytes(arquivos[idx]);
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    private static Document Construir(FichaPdfModel m)
    {
        var modelo = m.Modelo;
        var paisagem = string.Equals(modelo.Orientacao, "Landscape", StringComparison.OrdinalIgnoreCase);
        var paginaBase = string.Equals(modelo.Pagina, "Letter", StringComparison.OrdinalIgnoreCase) ? PageSizes.Letter : PageSizes.A4;
        var pagina = paisagem ? paginaBase.Landscape() : paginaBase;
        var primaria = Cor(modelo.CorPrimaria, "#127a3c");
        var secundaria = Cor(modelo.CorSecundaria, "#10273d");
        var fonte = FontRegistry.Resolver(modelo.Fonte);
        var mSup = Math.Clamp(modelo.MargemSuperior, 0, 150);
        var mInf = Math.Clamp(modelo.MargemInferior, 0, 150);
        var mLat = Math.Clamp(modelo.MargemLateral, 0, 150);

        return Document.Create(container =>
        {
            container.Page(pageDesc =>
            {
                pageDesc.Size(pagina);
                pageDesc.MarginTop(mSup);
                pageDesc.MarginBottom(mInf);
                pageDesc.MarginHorizontal(mLat);
                pageDesc.DefaultTextStyle(x => x.FontFamily(fonte).FontSize(9).FontColor(secundaria));

                pageDesc.Footer().AlignRight().Text(t =>
                {
                    t.DefaultTextStyle(x => x.FontSize(7.5f).FontColor("#4c647e"));
                    t.Span("Página ");
                    t.CurrentPageNumber();
                    t.Span(" de ");
                    t.TotalPages();
                    if (!string.IsNullOrWhiteSpace(m.CodigoVerificacao))
                    {
                        t.Span("   ·   Código de verificação: ");
                        t.Span(m.CodigoVerificacao).Bold();
                    }
                });

                pageDesc.Content().Column(col =>
                {
                    col.Spacing(7);
                    foreach (var secao in modelo.Secoes.OrderBy(s => s.Ordem))
                        RenderSecao(col, secao, m, primaria, secundaria);
                });
            });
        });
    }

    private static string Cor(string? valor, string padrao)
    {
        if (string.IsNullOrWhiteSpace(valor)) return padrao;
        var v = valor.Trim();
        if (v.StartsWith('#') && (v.Length == 7 || v.Length == 4)) return v;
        return padrao;
    }

    private static void RenderSecao(ColumnDescriptor col, FichaSecaoSnapshot secao, FichaPdfModel m, string primaria, string secundaria)
    {
        var o = secao.Opcoes ?? new();
        switch (secao.Tipo)
        {
            case TipoSecaoFicha.Cabecalho:
                RenderCabecalho(col, o, m, primaria, secundaria);
                break;
            case TipoSecaoFicha.DadosFuncionario:
                RenderDadosFuncionario(col, o, m, primaria);
                break;
            case TipoSecaoFicha.QuebraPagina:
                col.Item().PageBreak();
                break;
            case TipoSecaoFicha.TextoLivre:
                RenderTextoLivre(col, o, m, primaria, secundaria);
                break;
            case TipoSecaoFicha.TabelaTransacoes:
                RenderTabela(col, o, m, primaria, secundaria);
                break;
            case TipoSecaoFicha.Assinatura:
                RenderAssinatura(col, o, m, primaria);
                break;
        }
    }

    private static void RenderCabecalho(ColumnDescriptor col, Dictionary<string, JsonElement> o, FichaPdfModel m, string primaria, string secundaria)
    {
        var titulo = Str(o, "titulo", m.Modelo.Titulo);
        var mostrarLogo = Bool(o, "mostrarLogo", true);
        var mostrarCodigo = Bool(o, "mostrarCodigo", true);

        col.Item().Row(row =>
        {
            if (mostrarLogo && m.LogoBytes is { Length: > 0 })
                row.ConstantItem(70).AlignMiddle().Image(m.LogoBytes);
            row.RelativeItem().PaddingLeft(mostrarLogo && m.LogoBytes is { Length: > 0 } ? 10 : 0).Column(c =>
            {
                c.Item().Text(string.IsNullOrWhiteSpace(titulo) ? m.Modelo.Titulo : titulo).Bold().FontSize(14).FontColor(primaria);
                c.Item().Text(m.NomeEmpresa).FontSize(9).FontColor(secundaria);
                if (!string.IsNullOrWhiteSpace(m.CnpjEmpresa)) c.Item().Text("CNPJ: " + m.CnpjEmpresa).FontSize(8).FontColor("#4c647e");
            });
            if (mostrarCodigo)
            {
                row.ConstantItem(96).Column(c =>
                {
                    if (m.QrCodePng is { Length: > 0 }) c.Item().AlignRight().Width(36).Image(m.QrCodePng);
                    c.Item().AlignRight().Text("Código: " + m.CodigoVerificacao).FontSize(7).FontColor("#4c647e");
                    if (!string.IsNullOrWhiteSpace(m.UrlVerificacao))
                        c.Item().AlignRight().Text(m.UrlVerificacao).FontSize(6).FontColor("#4c647e");
                });
            }
        });
        col.Item().LineHorizontal(1.2f).LineColor(primaria);
    }

    private static void RenderDadosFuncionario(ColumnDescriptor col, Dictionary<string, JsonElement> o, FichaPdfModel m, string primaria)
    {
        var campos = Lista(o, "campos");
        if (campos.Count == 0) campos = new() { "nome", "matricula", "funcao", "setor", "centro_custo", "data_admissao" };
        var valores = new Dictionary<string, (string Rotulo, string Valor)>
        {
            ["nome"] = ("Nome", m.FuncionarioNome),
            ["matricula"] = ("Matrícula", m.FuncionarioMatricula),
            ["funcao"] = ("Função", m.FuncionarioFuncao ?? "-"),
            ["setor"] = ("Setor", m.FuncionarioSetor ?? "-"),
            ["centro_custo"] = ("Centro de custo", m.FuncionarioCentroCusto ?? "-"),
            ["data_admissao"] = ("Admissão", m.FuncionarioDataAdmissao ?? "-"),
            ["centro_custo2"] = ("Centro de custo 2", m.FuncionarioCentroCusto2 ?? "-"),
            ["grupo"] = ("Grupo", m.FuncionarioGrupo ?? "-"),
        };
        var itens = campos.Where(c => valores.ContainsKey(c)).Select(c => valores[c]).ToList();
        if (itens.Count == 0) return;
        col.Item().PaddingTop(2).Text("Dados do funcionário").Bold().FontSize(10).FontColor(primaria);
        col.Item().Table(table =>
        {
            table.ColumnsDefinition(c =>
            {
                c.ConstantColumn(72);
                c.RelativeColumn();
                c.ConstantColumn(72);
                c.RelativeColumn();
            });
            for (var i = 0; i < itens.Count; i += 2)
            {
                var a = itens[i];
                table.Cell().Element(CelulaRotulo).Text(a.Rotulo).FontSize(7.5f).FontColor("#4c647e");
                table.Cell().Element(CelulaValor).Text(a.Valor).FontSize(8.5f);
                if (i + 1 < itens.Count)
                {
                    var b = itens[i + 1];
                    table.Cell().Element(CelulaRotulo).Text(b.Rotulo).FontSize(7.5f).FontColor("#4c647e");
                    table.Cell().Element(CelulaValor).Text(b.Valor).FontSize(8.5f);
                }
                else
                {
                    table.Cell().Element(CelulaRotulo).Text("");
                    table.Cell().Element(CelulaValor).Text("");
                }
            }
        });
    }

    private static void RenderTextoLivre(ColumnDescriptor col, Dictionary<string, JsonElement> o, FichaPdfModel m, string primaria, string secundaria)
    {
        var novaPagina = Bool(o, "novaPagina", false);
        if (novaPagina) col.Item().PageBreak();
        var titulo = Str(o, "titulo", "");
        var texto = Str(o, "texto", "");
        var alinhamento = Str(o, "alinhamento", "left");
        var tamanho = 10;
        if (o.TryGetValue("tamanhoFonte", out var tf) && tf.ValueKind == JsonValueKind.Number) tamanho = Math.Clamp(tf.GetInt32(), 6, 20);
        texto = AplicarPlaceholders(texto, m);
        if (!string.IsNullOrWhiteSpace(titulo))
            col.Item().Text(titulo).Bold().FontSize(10.5f).FontColor(primaria);
        if (string.IsNullOrWhiteSpace(texto)) return;
        col.Item().Text(t =>
        {
            t.DefaultTextStyle(x => x.FontSize(tamanho).FontColor(secundaria).LineHeight(1.3f));
            if (alinhamento == "center") t.AlignCenter();
            else if (alinhamento == "right") t.AlignRight();
            else t.AlignLeft();
            t.Span(texto);
        });
    }

    public static string AplicarPlaceholders(string texto, FichaPdfModel m)
    {
        var data = !string.IsNullOrWhiteSpace(m.EmitidoEmLocal)
            ? (m.EmitidoEmLocal.Length >= 10 ? m.EmitidoEmLocal[..10] : m.EmitidoEmLocal)
            : DateTimeOffset.UtcNow.ToString("dd/MM/yyyy", CultureInfo.GetCultureInfo("pt-BR"));
        return (texto ?? "")
            .Replace("{{nome}}", m.FuncionarioNome, StringComparison.OrdinalIgnoreCase)
            .Replace("{{matricula}}", m.FuncionarioMatricula, StringComparison.OrdinalIgnoreCase)
            .Replace("{{matrícula}}", m.FuncionarioMatricula, StringComparison.OrdinalIgnoreCase)
            .Replace("{{setor}}", m.FuncionarioSetor ?? "", StringComparison.OrdinalIgnoreCase)
            .Replace("{{funcao}}", m.FuncionarioFuncao ?? "", StringComparison.OrdinalIgnoreCase)
            .Replace("{{função}}", m.FuncionarioFuncao ?? "", StringComparison.OrdinalIgnoreCase)
            .Replace("{{cliente}}", m.NomeEmpresa, StringComparison.OrdinalIgnoreCase)
            .Replace("{{data}}", data, StringComparison.OrdinalIgnoreCase);
    }

    private static readonly Dictionary<string, (string Rotulo, float Peso)> ColunasTabela = new()
    {
        ["produto"] = ("Produto", 3.0f),
        ["codigo"] = ("Código", 1.2f),
        ["tamanho"] = ("Tamanho", 1.2f),
        ["certificado"] = ("Certificado", 1.4f),
        ["data"] = ("Data de entrega", 1.8f),
        ["tempo_max"] = ("Tempo máx. de uso", 1.2f),
        ["local"] = ("Local de solicitação", 1.8f),
        ["autorizacao"] = ("Autorização", 1.8f),
        ["qtd"] = ("Qtd", 0.7f),
        ["total"] = ("Total", 0.8f),
        ["tipo_entrega"] = ("Tipo de entrega", 1.2f),
        ["status"] = ("Status", 1.1f),
        ["confirmado_por"] = ("Confirmado por", 1.6f),
        ["observacao"] = ("Observação", 1.8f),
    };

    private static void RenderTabela(ColumnDescriptor col, Dictionary<string, JsonElement> o, FichaPdfModel m, string primaria, string secundaria)
    {
        var colunas = Lista(o, "colunas");
        if (colunas.Count == 0) colunas = new() { "produto", "codigo", "tamanho", "certificado", "data", "tempo_max", "local", "autorizacao" };
        ColunasTabela.TryGetValue("produto", out var primeiraColuna);
        colunas = colunas.Where(c => ColunasTabela.ContainsKey(c)).ToList();
        if (colunas.Count == 0) colunas = new() { "produto" };

        var tipos = Lista(o, "tipos");
        if (tipos.Count == 0) tipos = new() { "retirada", "devolucao", "troca" };
        bool Inclui(string tipo) => IncluiTipo(tipos, tipo);

        var agrupado = Bool(o, "agrupado", false);
        var ordenacao = Str(o, "ordenacao", "data_desc");
        var mostrarHorario = Bool(o, "mostrarHorario", true);
        var mostrarRotulos = Bool(o, "mostrarRotulos", true);

        var linhas = m.Movimentacoes.Where(x => Inclui(x.Tipo)).ToList();
        linhas = ordenacao == "data_asc" ? linhas.OrderBy(x => x.Quando).ToList() : linhas.OrderByDescending(x => x.Quando).ToList();

        col.Item().PaddingTop(4).Table(table =>
        {
            table.ColumnsDefinition(c =>
            {
                foreach (var chave in colunas)
                    c.RelativeColumn(ColunasTabela[chave].Peso);
            });

            if (mostrarRotulos)
            {
                table.Header(header =>
                {
                    foreach (var chave in colunas)
                        header.Cell().Element(c => c.Background(primaria).PaddingVertical(3).PaddingHorizontal(3))
                            .Text(ColunasTabela[chave].Rotulo).FontColor("#ffffff").Bold().FontSize(7f);
                });
            }

            if (linhas.Count == 0)
            {
                table.Cell().ColumnSpan((uint)colunas.Count).Padding(8).AlignCenter()
                    .Text("Nenhuma movimentação registrada no período.").Italic().FontSize(8.5f).FontColor("#4c647e");
                return;
            }

            if (agrupado)
            {
                foreach (var grupo in linhas.GroupBy(x => x.Produto))
                {
                    table.Cell().ColumnSpan((uint)colunas.Count).Background("#f1f5f9").PaddingVertical(3).PaddingHorizontal(3)
                        .Text(grupo.Key).Bold().FontSize(7.5f).FontColor(secundaria);
                    foreach (var linha in grupo)
                        AdicionarLinhaTabela(table, colunas, linha, mostrarHorario);
                }
            }
            else
            {
                foreach (var linha in linhas)
                    AdicionarLinhaTabela(table, colunas, linha, mostrarHorario);
            }
        });
    }

    public static bool IncluiTipo(IReadOnlyCollection<string> tipos, string tipo) =>
        tipos.Any(t => string.Equals(t, tipo, StringComparison.OrdinalIgnoreCase))
        || (string.Equals(tipo, "Retirada", StringComparison.OrdinalIgnoreCase) && tipos.Contains("retiradas"))
        || ((string.Equals(tipo, "Devolução", StringComparison.OrdinalIgnoreCase) || string.Equals(tipo, "Devolucao", StringComparison.OrdinalIgnoreCase))
            && (tipos.Contains("devolucoes") || tipos.Contains("devolucao")))
        || (string.Equals(tipo, "Troca", StringComparison.OrdinalIgnoreCase) && tipos.Contains("trocas"));

    public static bool IncluiTipoDevolucao(FichaPdfModel modelo, IEnumerable<string> tipos, string tipo) =>
        IncluiTipo(tipos.ToList(), tipo);

    private static void AdicionarLinhaTabela(TableDescriptor table, List<string> colunas, FichaMovimentacaoLinha linha, bool mostrarHorario)
    {
        foreach (var chave in colunas)
        {
            var valor = chave switch
            {
                "produto" => linha.Produto,
                "codigo" => linha.Codigo,
                "tamanho" => linha.Tamanho,
                "certificado" => linha.Certificado,
                "data" => mostrarHorario ? linha.DataEntrega : (linha.DataEntrega.Length >= 10 ? linha.DataEntrega[..10] : linha.DataEntrega),
                "tempo_max" => linha.TempoMaxUso,
                "local" => linha.LocalSolicitacao,
                "autorizacao" => linha.Autorizacao,
                "qtd" => linha.Quantidade,
                "total" => linha.Total,
                "tipo_entrega" => linha.TipoEntrega,
                "status" => linha.Status,
                "confirmado_por" => linha.ConfirmadoPor,
                "observacao" => linha.Observacao,
                _ => ""
            };
            table.Cell().Element(CelulaValor).Text(valor ?? "").FontSize(7f);
        }
    }

    private static void RenderAssinatura(ColumnDescriptor col, Dictionary<string, JsonElement> o, FichaPdfModel m, string primaria)
    {
        var novaPagina = Bool(o, "novaPagina", false);
        if (novaPagina) col.Item().PageBreak();
        var assinantes = Lista(o, "assinantes");
        if (assinantes.Count == 0) assinantes = new() { "funcionario", "supervisor" };
        var rotuloFunc = Str(o, "rotuloFuncionario", "Assinatura do Funcionário");
        var rotuloSup = Str(o, "rotuloSupervisor", "Assinatura do Supervisor");
        var mostrarData = Bool(o, "mostrarData", true);

        col.Item().PaddingTop(18).Row(row =>
        {
            foreach (var a in assinantes)
            {
                var rotulo = a.Equals("supervisor", StringComparison.OrdinalIgnoreCase) ? rotuloSup : rotuloFunc;
                row.RelativeItem().PaddingRight(26).Column(c =>
                {
                    if (mostrarData) c.Item().AlignRight().Text("Data: ____/____/________").FontSize(7.5f).FontColor("#4c647e");
                    c.Item().Height(26);
                    c.Item().BorderBottom(0.8f).BorderColor("#334155").Height(1);
                    c.Item().PaddingTop(3).Text(rotulo).FontSize(8).FontColor("#334155");
                });
            }
        });
        var emitido = string.IsNullOrWhiteSpace(m.EmitidoEmLocal)
            ? DateTimeOffset.UtcNow.ToString("dd/MM/yyyy HH:mm", CultureInfo.GetCultureInfo("pt-BR"))
            : m.EmitidoEmLocal;
        col.Item().PaddingTop(6).AlignRight().Text($"Emitido em {emitido} · Código de verificação {new string('•', 4)}").FontSize(0.1f).FontColor("#ffffff");
    }

    private static IContainer CelulaRotulo(IContainer c) => c.BorderBottom(0.5f).BorderColor("#d9e2ec").PaddingVertical(3).PaddingHorizontal(4);
    private static IContainer CelulaValor(IContainer c) => c.BorderBottom(0.5f).BorderColor("#d9e2ec").PaddingVertical(3).PaddingHorizontal(3);

    private static string Str(Dictionary<string, JsonElement> o, string key, string def = "")
    {
        if (!o.TryGetValue(key, out var e)) return def;
        return e.ValueKind switch
        {
            JsonValueKind.String => e.GetString() ?? def,
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            JsonValueKind.Number => e.ToString(),
            _ => def
        };
    }

    private static bool Bool(Dictionary<string, JsonElement> o, string key, bool def = false)
    {
        if (!o.TryGetValue(key, out var e)) return def;
        return e.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.String => bool.TryParse(e.GetString(), out var b) && b,
            _ => def
        };
    }

    private static List<string> Lista(Dictionary<string, JsonElement> o, string key)
    {
        if (!o.TryGetValue(key, out var e)) return new();
        if (e.ValueKind == JsonValueKind.Array)
            return e.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).ToList();
        if (e.ValueKind == JsonValueKind.String)
            return (e.GetString() ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        return new();
    }
}
