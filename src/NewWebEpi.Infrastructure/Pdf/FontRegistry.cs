using QuestPDF.Drawing;

namespace NewWebEpi.Infrastructure.Pdf;

/// <summary>
/// Registra as fontes do sistema disponíveis para o QuestPDF e resolve um nome de fonte
/// seguro (cai para "Lato", embutida no QuestPDF, quando a fonte escolhida não existe no servidor).
/// </summary>
internal static class FontRegistry
{
    private static readonly object Lock = new();
    private static bool _iniciado;
    private static readonly HashSet<string> Disponiveis = new(StringComparer.OrdinalIgnoreCase) { "Lato" };

    public static string Resolver(string? fonte)
    {
        GarantirFontes();
        var f = (fonte ?? "").Trim();
        if (f.Length == 0) return "Lato";
        if (f.Equals("Helvetica", StringComparison.OrdinalIgnoreCase)) f = "Arial";
        return Disponiveis.Contains(f) ? f : "Lato";
    }

    public static void GarantirFontes()
    {
        if (_iniciado) return;
        lock (Lock)
        {
            if (_iniciado) return;
            _iniciado = true;
            try { QuestPDF.Settings.UseEnvironmentFonts = true; } catch { }
            var pastas = new List<string>();
            var fonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            if (!string.IsNullOrWhiteSpace(fonts)) pastas.Add(fonts);
            pastas.AddRange(new[] { "/usr/share/fonts", "/usr/local/share/fonts" });
            var familias = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
            {
                ["Arial"] = new[] { "arial.ttf", "arialbd.ttf", "ariali.ttf", "arialbi.ttf" },
                ["Times New Roman"] = new[] { "times.ttf", "timesbd.ttf", "timesi.ttf", "timesbi.ttf" },
                ["Courier New"] = new[] { "cour.ttf", "courbd.ttf", "couri.ttf", "courbi.ttf" },
                ["Georgia"] = new[] { "georgia.ttf", "georgiab.ttf", "georgiai.ttf", "georgiaz.ttf" },
                ["Verdana"] = new[] { "verdana.ttf", "verdanab.ttf", "verdanai.ttf", "verdanaz.ttf" },
                ["Tahoma"] = new[] { "tahoma.ttf", "tahomabd.ttf" }
            };
            foreach (var kv in familias)
            {
                var registrou = false;
                foreach (var pasta in pastas)
                {
                    foreach (var nome in kv.Value)
                    {
                        var caminho = Path.Combine(pasta, nome);
                        if (!File.Exists(caminho)) continue;
                        try
                        {
                            using var fs = File.OpenRead(caminho);
                            FontManager.RegisterFont(fs);
                            registrou = true;
                        }
                        catch { /* fonte ilegível: segue com a fallback */ }
                    }
                }
                if (registrou) Disponiveis.Add(kv.Key);
            }
        }
    }
}
