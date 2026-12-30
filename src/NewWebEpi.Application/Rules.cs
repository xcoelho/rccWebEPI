using System.Text.RegularExpressions;
using NewWebEpi.Domain;

namespace NewWebEpi.Application;

/// <summary>Regras puras (testáveis) do sistema.</summary>
public static class Regras
{
    // R17 — CNPJ (numérico legado e alfanumérico RFB desde abr/2026) com DVs.
    // Alfanumérico: 12 primeiros [0-9A-Z] (valor = caractere-'0'), 2 DVs numéricos.
    public static bool CnpjValido(string? cnpj)
    {
        var d = SomenteAlfanumerico(cnpj);
        if (d.Length != 14 || d.Distinct().Count() == 1) return false;
        // BUG-142: DVs são dígitos ASCII (char.IsDigit aceitava dígitos Unicode).
        if (!EhDigitoAscii(d[12]) || !EhDigitoAscii(d[13])) return false;
        int[] pesos1 = { 5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2 };
        int[] pesos2 = { 6, 5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2 };
        var d1 = DigitoAlfanumerico(d, pesos1);
        var d2 = DigitoAlfanumerico(d, pesos2);
        return d[12] - '0' == d1 && d[13] - '0' == d2;
    }

    private static int DigitoAlfanumerico(string d, int[] pesos)
    {
        var soma = 0;
        for (var i = 0; i < pesos.Length; i++) soma += (d[i] - '0') * pesos[i];
        var resto = soma % 11;
        return resto < 2 ? 0 : 11 - resto;
    }

    private static bool EhDigitoAscii(char c) => c is >= '0' and <= '9';

    private static bool EhAlfanumericoAscii(char c) => c is >= '0' and <= '9' or >= 'A' and <= 'Z' or >= 'a' and <= 'z';

    // BUG-142: só ASCII [0-9A-Z] — char.IsLetterOrDigit aceitava Ç/É/Á e dígitos de outros alfabetos.
    public static string SomenteAlfanumerico(string? v) =>
        new((v ?? "").Where(EhAlfanumericoAscii).Select(char.ToUpperInvariant).ToArray());

    public static string SomenteDigitos(string? v) => new((v ?? "").Where(EhDigitoAscii).ToArray());

    public static bool CepValido(string? cep) => SomenteDigitos(cep).Length == 8;

    private static readonly HashSet<string> Ufs = new(StringComparer.OrdinalIgnoreCase)
    {
        "AC","AL","AP","AM","BA","CE","DF","ES","GO","MA","MT","MS","MG","PA","PB","PR","PE","PI","RJ","RN","RS","RO","RR","SC","SP","SE","TO"
    };
    public static bool UfValida(string? uf) => !string.IsNullOrWhiteSpace(uf) && Ufs.Contains(uf.Trim());

    // R18 — senha de dispositivo: 6 a 10 caracteres, letras sem acento e números, sem sequências proibidas.
    private static readonly string[] SequenciasProibidas = { "123456", "000000", "12345", "654321", "password", "senha", "111111", "123123" };
    public static string? ValidarSenhaDispositivo(string? senha)
    {
        if (string.IsNullOrEmpty(senha)) return "Informe a senha do dispositivo.";
        if (senha.Length < 6 || senha.Length > 10) return "A senha deve ter de 6 a 10 caracteres.";
        if (!Regex.IsMatch(senha, "^[A-Za-z0-9]+$")) return "Use apenas letras sem acento e números.";
        if (!senha.Any(char.IsLetter) || !senha.Any(char.IsDigit)) return "A senha deve conter letras e números.";
        var lower = senha.ToLowerInvariant();
        if (SequenciasProibidas.Any(s => lower.Contains(s))) return "A senha contém uma sequência proibida.";
        return null;
    }

    // Política de senha web: mínimo 10, maiúscula, minúscula, dígito e especial.
    public static string? ValidarSenhaForte(string? senha)
    {
        if (string.IsNullOrEmpty(senha) || senha.Length < 10) return "A senha deve ter no mínimo 10 caracteres.";
        if (!senha.Any(char.IsUpper)) return "A senha deve conter ao menos uma letra maiúscula.";
        if (!senha.Any(char.IsLower)) return "A senha deve conter ao menos uma letra minúscula.";
        if (!senha.Any(char.IsDigit)) return "A senha deve conter ao menos um número.";
        if (!senha.Any(c => !char.IsLetterOrDigit(c))) return "A senha deve conter ao menos um caractere especial.";
        return null;
    }

    // R08 — estoque baixo.
    public static bool EstoqueBaixo(decimal quantidade, decimal? minimoProduto, decimal padrao) =>
        quantidade <= (minimoProduto ?? padrao);

    // R09 — status do tempo de uso.
    public static (StatusUsoEpi Status, int DiasRestantes) CalcularStatusUso(DateOnly vencimento, DateOnly hoje, int janelaDias)
    {
        var dias = vencimento.DayNumber - hoje.DayNumber;
        if (dias < 0) return (StatusUsoEpi.Vencido, dias);
        if (dias <= janelaDias) return (StatusUsoEpi.AVencer, dias);
        return (StatusUsoEpi.Ok, dias);
    }

    public static string DescreverStatusUso(StatusUsoEpi status, int dias) => status switch
    {
        StatusUsoEpi.Vencido => $"Vencido ({Math.Abs(dias)} {(Math.Abs(dias) == 1 ? "dia" : "dias")})",
        StatusUsoEpi.AVencer => $"A vencer ({dias} {(dias == 1 ? "dia" : "dias")})",
        _ => "Em dia"
    };

    // R02 — retirada obrigatória: o produto vencido exige reposição.
    public static bool ExigeReposicao(int retiradaObrigatoriaProduto, bool retiradaObrigatoriaGlobal)
        => retiradaObrigatoriaProduto switch { 1 => true, 2 => false, _ => retiradaObrigatoriaGlobal };

    // R03 — bloqueio de tamanho: 1 habilitada, 2 desabilitada, 0 herda a regra da empresa.
    public static bool BloqueiaTamanhoDiferente(int regraFuncionario, bool regraEmpresa)
        => regraFuncionario switch { 1 => true, 2 => false, _ => regraEmpresa };

    public static string Slugify(string valor)
    {
        var s = (valor ?? "").Trim().ToLowerInvariant();
        s = Regex.Replace(s, "[áàâãä]", "a");
        s = Regex.Replace(s, "[éèêë]", "e");
        s = Regex.Replace(s, "[íìîï]", "i");
        s = Regex.Replace(s, "[óòôõö]", "o");
        s = Regex.Replace(s, "[úùûü]", "u");
        s = Regex.Replace(s, "[ç]", "c");
        s = Regex.Replace(s, "[^a-z0-9]+", "-").Trim('-');
        return s;
    }

    // Auditoria §5 (melhoria 5): inclui nomes técnicos/rota que não podem virar slug de tenant.
    private static readonly HashSet<string> SlugsReservados = new(StringComparer.OrdinalIgnoreCase)
    {
        "admin", "www", "api", "hangfire", "health", "static", "cdn", "mail", "smtp"
    };

    public static bool SlugValido(string? slug) => !string.IsNullOrWhiteSpace(slug) && Regex.IsMatch(slug, "^[a-z0-9][a-z0-9-]{1,38}[a-z0-9]$");

    public static bool SlugReservado(string? slug) => !string.IsNullOrWhiteSpace(slug) && SlugsReservados.Contains(slug.Trim());
}

/// <summary>
/// BUG-125: contador separado de tentativas inválidas de senha de supervisor na R03
/// (janela deslizante em memória, por operador). Substitui o lockout Identity do supervisor
/// (removido no BUG-105 para não permitir travar a conta de terceiros).
/// </summary>
public static class LimiteTentativasSupervisorR03
{
    public const int MaxFalhas = 10;
    public static readonly TimeSpan Janela = TimeSpan.FromMinutes(1);
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, List<DateTimeOffset>> _falhas = new();

    public static bool Permitido(Guid operador, DateTimeOffset agora)
    {
        if (!_falhas.TryGetValue(operador, out var lista)) return true;
        lock (lista)
        {
            lista.RemoveAll(t => agora - t >= Janela);
            return lista.Count < MaxFalhas;
        }
    }

    public static void RegistrarFalha(Guid operador, DateTimeOffset agora)
    {
        var lista = _falhas.GetOrAdd(operador, _ => new List<DateTimeOffset>());
        lock (lista)
        {
            lista.RemoveAll(t => agora - t >= Janela);
            lista.Add(agora);
        }
    }

    public static void RegistrarSucesso(Guid operador) => _falhas.TryRemove(operador, out _);

    public static void Limpar() => _falhas.Clear();
}
