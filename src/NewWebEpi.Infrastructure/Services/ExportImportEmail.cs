using System.Globalization;
using System.Text;
using ClosedXML.Excel;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Configuration;
using MimeKit;
using NewWebEpi.Application;
using NewWebEpi.Domain;

namespace NewWebEpi.Infrastructure.Services;

public sealed class ExportService : IExportService
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public byte[] Gerar(ExportTable tabela, TipoExportacao formato)
    {
        return formato switch
        {
            TipoExportacao.Xlsx => GerarXlsx(tabela),
            TipoExportacao.CsvVirgula => GerarCsv(tabela, ','),
            _ => GerarCsv(tabela, ';'),
        };
    }

    public string ContentType(TipoExportacao formato) => formato == TipoExportacao.Xlsx
        ? "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet" : "text/csv; charset=utf-8";

    public string Extensao(TipoExportacao formato) => formato == TipoExportacao.Xlsx ? ".xlsx" : ".csv";

    private static byte[] GerarXlsx(ExportTable t)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Dados");
        for (var c = 0; c < t.Cabecalhos.Length; c++)
        {
            var cell = ws.Cell(1, c + 1);
            cell.Value = t.Cabecalhos[c];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#E8F3EC");
        }
        for (var r = 0; r < t.Linhas.Count; r++)
        {
            var linha = t.Linhas[r];
            for (var c = 0; c < linha.Length && c < t.Cabecalhos.Length; c++)
            {
                var v = linha[c];
                var cell = ws.Cell(r + 2, c + 1);
                switch (v)
                {
                    case null: cell.Value = ""; break;
                    case decimal d: cell.Value = d; break;
                    case double d: cell.Value = d; break;
                    case int i: cell.Value = i; break;
                    case long l: cell.Value = l; break;
                    case DateTimeOffset dto: cell.Value = dto.ToLocalTime().DateTime; cell.Style.DateFormat.Format = "dd/mm/yyyy hh:mm"; break;
                    case DateTime dt: cell.Value = dt; cell.Style.DateFormat.Format = "dd/mm/yyyy"; break;
                    case DateOnly d: cell.Value = d.ToDateTime(TimeOnly.MinValue); cell.Style.DateFormat.Format = "dd/mm/yyyy"; break;
                    case bool bo: cell.Value = bo ? "Sim" : "Não"; break;
                    default: cell.Value = Convert.ToString(v, PtBr) ?? ""; break;
                }
            }
        }
        if (t.Cabecalhos.Length > 0) ws.Columns().AdjustToContents(1, Math.Min(t.Linhas.Count + 1, 200));
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    private static byte[] GerarCsv(ExportTable t, char sep)
    {
        var sb = new StringBuilder();
        sb.Append(string.Join(sep, t.Cabecalhos.Select(h => CsvCampo(h, sep)))).Append("\r\n");
        foreach (var linha in t.Linhas)
        {
            var campos = new List<string>();
            for (var c = 0; c < linha.Length; c++)
            {
                var v = linha[c];
                var txt = v switch
                {
                    null => "",
                    decimal d => d.ToString("0.####", PtBr),
                    DateTimeOffset dto => dto.ToLocalTime().ToString("dd/MM/yyyy HH:mm", PtBr),
                    DateTime dt => dt.ToString("dd/MM/yyyy HH:mm", PtBr),
                    DateOnly d => d.ToString("dd/MM/yyyy", PtBr),
                    bool bo => bo ? "Sim" : "Não",
                    _ => Convert.ToString(v, PtBr) ?? ""
                };
                campos.Add(CsvCampo(txt, sep));
            }
            sb.Append(string.Join(sep, campos)).Append("\r\n");
        }
        var bom = Encoding.UTF8.GetPreamble();
        var conteudo = Encoding.UTF8.GetBytes(sb.ToString());
        var resultado = new byte[bom.Length + conteudo.Length];
        Buffer.BlockCopy(bom, 0, resultado, 0, bom.Length);
        Buffer.BlockCopy(conteudo, 0, resultado, bom.Length, conteudo.Length);
        return resultado;
    }

    internal static string CsvCampo(string? valor, char sep)
    {
        valor ??= "";
        // Anti CSV-injection: campo de texto iniciando com = + - @ (após espaços) vira fórmula no Excel.
        // BUG-145: inclui também \t e \r iniciais (lista OWASP).
        var aparado = valor.TrimStart();
        var primeiro = valor.Length > 0 ? valor[0] : '\0';
        var eFormula = primeiro is '=' or '+' or '-' or '@' or '\t' or '\r'
            || (aparado.Length > 0 && (aparado[0] is '=' or '+' or '-' or '@'));
        var seguro = eFormula ? "'" + valor : valor;
        if (seguro.Contains(sep) || seguro.Contains('"') || seguro.Contains('\n') || seguro.Contains('\r'))
            return "\"" + seguro.Replace("\"", "\"\"") + "\"";
        return seguro;
    }
}

public sealed class ImportService : IImportService
{
    public async Task<List<Dictionary<string, string>>> LerAsync(Stream conteudo, string nomeArquivo, CancellationToken ct = default)
    {
        var ext = Path.GetExtension(nomeArquivo).ToLowerInvariant();
        if (ext is ".xlsx" or ".xlsm")
        {
            using var ms = new MemoryStream();
            await conteudo.CopyToAsync(ms, ct);
            ms.Position = 0;
            using var wb = new XLWorkbook(ms);
            var ws = wb.Worksheets.First();
            var rows = ws.RangeUsed()?.RowsUsed().ToList() ?? new List<IXLRangeRow>();
            if (rows.Count == 0) return new();
            var headers = rows[0].Cells().Select(c => c.GetFormattedString().Trim()).ToList();
            var result = new List<Dictionary<string, string>>();
            foreach (var row in rows.Skip(1))
            {
                var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                var vazio = true;
                for (var i = 0; i < headers.Count; i++)
                {
                    if (string.IsNullOrWhiteSpace(headers[i])) continue;
                    var val = row.Cell(i + 1).GetFormattedString().Trim();
                    if (val.Length > 0) vazio = false;
                    dict[headers[i]] = val;
                }
                if (!vazio) result.Add(dict);
            }
            return result;
        }
        if (ext is ".csv" or ".txt")
        {
            using var reader = new StreamReader(conteudo, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            var texto = await reader.ReadToEndAsync(ct);
            var primeiraLinha = texto.Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.None).FirstOrDefault() ?? "";
            var sep = (primeiraLinha.Count(c => c == ';') >= primeiraLinha.Count(c => c == ',')) ? ';' : ',';
            // BUG-145: parser respeita aspas (inclusive campos multilinha) — antes fazia Split('\n') antes de tratar aspas.
            var registros = ParseCsvRecords(texto, sep);
            if (registros.Count == 0) return new();
            var headers = registros[0];
            var result = new List<Dictionary<string, string>>();
            foreach (var campos in registros.Skip(1))
            {
                var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                for (var i = 0; i < headers.Count; i++)
                    dict[headers[i].Trim()] = i < campos.Count ? campos[i].Trim() : "";
                if (dict.Values.Any(v => !string.IsNullOrWhiteSpace(v))) result.Add(dict);
            }
            return result;
        }
        throw new InvalidOperationException("Formato não suportado. Envie um arquivo .csv ou .xlsx.");
    }

    /// <summary>Parser CSV (RFC 4180 simplificado): aspas, aspas duplas escapadas ("") e quebra de linha dentro de aspas.</summary>
    private static List<List<string>> ParseCsvRecords(string texto, char sep)
    {
        var registros = new List<List<string>>();
        var campos = new List<string>();
        var sb = new StringBuilder();
        var emAspas = false;

        void FecharCampo() { campos.Add(sb.ToString()); sb.Clear(); }
        void FecharRegistro()
        {
            FecharCampo();
            if (!(campos.Count == 1 && campos[0].Length == 0)) registros.Add(new List<string>(campos));
            campos.Clear();
        }

        for (var i = 0; i < texto.Length; i++)
        {
            var ch = texto[i];
            if (emAspas)
            {
                if (ch == '"')
                {
                    if (i + 1 < texto.Length && texto[i + 1] == '"') { sb.Append('"'); i++; }
                    else emAspas = false;
                }
                else sb.Append(ch);
            }
            else if (ch == '"' && sb.Length == 0) emAspas = true;
            else if (ch == sep) FecharCampo();
            else if (ch == '\r' || ch == '\n')
            {
                if (ch == '\r' && i + 1 < texto.Length && texto[i + 1] == '\n') i++;
                FecharRegistro();
            }
            else sb.Append(ch);
        }
        if (sb.Length > 0 || campos.Count > 0) FecharRegistro();
        return registros;
    }

    public byte[] GerarModelo(string[] cabecalhos, string[] exemplo)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Modelo");
        for (var i = 0; i < cabecalhos.Length; i++)
        {
            ws.Cell(1, i + 1).Value = cabecalhos[i];
            ws.Cell(1, i + 1).Style.Font.Bold = true;
            ws.Cell(1, i + 1).Style.Fill.BackgroundColor = XLColor.FromHtml("#E8F3EC");
            if (i < exemplo.Length) ws.Cell(2, i + 1).Value = exemplo[i];
        }
        ws.Columns().AdjustToContents();
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }
}

public sealed class EmailSenderService : IEmailSenderService
{
    private readonly IConfiguration _cfg;
    private readonly IFileStorageService _storage;
    public EmailSenderService(IConfiguration cfg, IFileStorageService storage) { _cfg = cfg; _storage = storage; }

    public async Task EnviarAsync(EmailMessage mensagem, CancellationToken ct = default)
    {
        var host = _cfg["Email:Host"];
        var from = _cfg["Email:From"] ?? "nao-responda@newwebepi.local";
        var fromName = _cfg["Email:FromName"] ?? "Gestão de EPI";
        var mime = new MimeMessage();
        mime.From.Add(new MailboxAddress(fromName, from));
        mime.To.Add(new MailboxAddress(mensagem.NomePara ?? mensagem.Para, mensagem.Para));
        mime.Subject = mensagem.Assunto;
        mime.Body = new BodyBuilder { HtmlBody = mensagem.CorpoHtml }.ToMessageBody();

        if (string.IsNullOrWhiteSpace(host))
        {
            // Sem SMTP configurado (dev): grava .eml no storage para inspeção.
            using var ms = new MemoryStream();
            await mime.WriteToAsync(FormatOptions.Default, ms, ct);
            ms.Position = 0;
            await _storage.SalvarAsync(null, "emails", ms, ".eml", ct);
            return;
        }

        var port = int.TryParse(_cfg["Email:Port"], out var p) ? p : 587;
        var user = _cfg["Email:User"];
        var pass = _cfg["Email:Password"];
        using var client = new SmtpClient();
        await client.ConnectAsync(host, port, port == 465 ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTlsWhenAvailable, ct);
        if (!string.IsNullOrWhiteSpace(user))
            await client.AuthenticateAsync(user, pass ?? "", ct);
        await client.SendAsync(FormatOptions.Default, mime, ct);
        await client.DisconnectAsync(true, ct);
    }
}
