using Xunit;
using NewWebEpi.Application;
using NewWebEpi.Domain;

namespace NewWebEpi.Tests.Unit;

public class RegrasTests
{
    // R17 — CNPJ
    [Theory]
    [InlineData("11222333000181", true)]
    [InlineData("11.222.333/0001-81", true)]
    [InlineData("11444777000161", true)]
    [InlineData("11222333000182", false)] // DV incorreto
    [InlineData("11111111111111", false)] // dígitos repetidos
    [InlineData("1122233300018", false)]  // 13 dígitos
    [InlineData("", false)]
    [InlineData(null, false)]
    public void CnpjValido(string? cnpj, bool esperado) => Assert.Equal(esperado, Regras.CnpjValido(cnpj));

    [Theory]
    [InlineData("01001-000", true)]
    [InlineData("01001000", true)]
    [InlineData("01001-00", false)]
    [InlineData(null, false)]
    public void CepValido(string? cep, bool esperado) => Assert.Equal(esperado, Regras.CepValido(cep));

    [Theory]
    [InlineData("SP", true)]
    [InlineData("sp", true)]
    [InlineData("XX", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void UfValida(string? uf, bool esperado) => Assert.Equal(esperado, Regras.UfValida(uf));

    [Fact]
    public void SomenteDigitos_remove_mascara() => Assert.Equal("11222333000181", Regras.SomenteDigitos("11.222.333/0001-81"));

    // R18 — senha de dispositivo
    [Theory]
    [InlineData("abc123", true)]
    [InlineData("abcd12", true)]
    [InlineData("Ab9xY2", true)]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("ab12", false)]       // curta (<6)
    [InlineData("abcd1234567", false)] // longa (>10) e contém proibida
    [InlineData("ábc123", false)]     // acento
    [InlineData("abc 123", false)]    // espaço
    [InlineData("abcdef", false)]     // sem dígito
    [InlineData("123456", false)]     // sem letra / sequência proibida
    [InlineData("senha1", false)]     // palavra proibida
    [InlineData("x123456", false)]    // 123456 proibida
    public void ValidarSenhaDispositivo(string? senha, bool valido)
        => Assert.Equal(valido, Regras.ValidarSenhaDispositivo(senha) is null);

    // Senha web forte (10+, 4 classes)
    [Theory]
    [InlineData("Admin@2026!", true)]
    [InlineData("admin@2026!", false)] // sem maiúscula
    [InlineData("ADMIN@2026!", false)] // sem minúscula
    [InlineData("Admin2026x", false)]  // sem especial
    [InlineData("Admin@abcd", false)]  // sem dígito
    [InlineData("Ad@1a", false)]       // curta
    [InlineData(null, false)]
    public void ValidarSenhaForte(string? senha, bool valido)
        => Assert.Equal(valido, Regras.ValidarSenhaForte(senha) is null);

    // R08 — estoque baixo: mínimo do produto prevalece sobre o padrão
    public static IEnumerable<object?[]> EstoqueBaixoCasos()
    {
        yield return new object?[] { 10m, null, 10m, true };
        yield return new object?[] { 11m, null, 10m, false };
        yield return new object?[] { 3m, null, 10m, true };
        yield return new object?[] { 10m, 5m, 10m, false };
        yield return new object?[] { 5m, 5m, 10m, true };
    }

    [Theory]
    [MemberData(nameof(EstoqueBaixoCasos))]
    public void EstoqueBaixo(decimal qtd, decimal? minimoProduto, decimal padrao, bool esperado)
        => Assert.Equal(esperado, Regras.EstoqueBaixo(qtd, minimoProduto, padrao));

    // R09 — tempo de uso
    [Theory]
    [InlineData("2026-01-10", "2026-01-15", 30, StatusUsoEpi.Vencido, -5)]
    [InlineData("2026-01-10", "2026-01-10", 30, StatusUsoEpi.AVencer, 0)]
    [InlineData("2026-02-09", "2026-01-10", 30, StatusUsoEpi.AVencer, 30)]
    [InlineData("2026-02-10", "2026-01-10", 30, StatusUsoEpi.Ok, 31)]
    public void CalcularStatusUso(string vencimento, string hoje, int janela, StatusUsoEpi esperado, int diasEsperados)
    {
        var (status, dias) = Regras.CalcularStatusUso(DateOnly.Parse(vencimento), DateOnly.Parse(hoje), janela);
        Assert.Equal(esperado, status);
        Assert.Equal(diasEsperados, dias);
    }

    [Theory]
    [InlineData(StatusUsoEpi.Vencido, -1, "Vencido (1 dia)")]
    [InlineData(StatusUsoEpi.Vencido, -5, "Vencido (5 dias)")]
    [InlineData(StatusUsoEpi.AVencer, 1, "A vencer (1 dia)")]
    [InlineData(StatusUsoEpi.AVencer, 30, "A vencer (30 dias)")]
    [InlineData(StatusUsoEpi.Ok, 90, "Em dia")]
    public void DescreverStatusUso(StatusUsoEpi status, int dias, string esperado)
        => Assert.Equal(esperado, Regras.DescreverStatusUso(status, dias));

    // R02 — retirada obrigatória: exceção do produto prevalece sobre a regra global
    [Theory]
    [InlineData(1, false, true)]
    [InlineData(1, true, true)]
    [InlineData(2, true, false)]
    [InlineData(2, false, false)]
    [InlineData(0, true, true)]
    [InlineData(0, false, false)]
    public void ExigeReposicao(int produto, bool global, bool esperado)
        => Assert.Equal(esperado, Regras.ExigeReposicao(produto, global));

    [Theory]
    [InlineData(1, false, true)]
    [InlineData(1, true, true)]
    [InlineData(2, true, false)]
    [InlineData(2, false, false)]
    [InlineData(0, true, true)]
    [InlineData(0, false, false)]
    public void BloqueiaTamanhoDiferente(int regra, bool empresa, bool esperado)
        => Assert.Equal(esperado, Regras.BloqueiaTamanhoDiferente(regra, empresa));

    [Theory]
    [InlineData("Empresa Açaí & Cia.", "empresa-acai-cia")]
    [InlineData("  Óculos  ", "oculos")]
    [InlineData("São Paulo--SP", "sao-paulo-sp")]
    public void Slugify_remove_acentos_e_simbolos(string valor, string esperado)
        => Assert.Equal(esperado, Regras.Slugify(valor));

    [Theory]
    [InlineData("empresa-a", true)]
    [InlineData("abc", true)]
    [InlineData("a", false)]
    [InlineData("ab", false)]
    [InlineData("empresa_a", false)]
    [InlineData("Empresa-A", false)]
    [InlineData("-empresa", false)]
    [InlineData("empresa-", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    [InlineData("abcdefghijklmnopqrstuvwxyz0123456789abcd", true)]
    [InlineData("abcdefghijklmnopqrstuvwxyz0123456789abcde", false)]
    public void SlugValido(string? slug, bool esperado) => Assert.Equal(esperado, Regras.SlugValido(slug));

    [Theory]
    [InlineData("admin", true)]
    [InlineData("www", true)]
    [InlineData("ADMIN", true)]
    [InlineData("empresa-a", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void SlugReservado(string? slug, bool esperado) => Assert.Equal(esperado, Regras.SlugReservado(slug));
}
