using Xunit;
using NewWebEpi.Application;
using NewWebEpi.Domain;

namespace NewWebEpi.Tests.Unit;

public class ValidatorsTests
{
    [Fact]
    public void Empresa_valida_passa()
    {
        var e = new Empresa
        {
            Slug = "empresa-a", NomeFantasia = "Empresa A", RazaoSocial = "Empresa A LTDA",
            Cnpj = "11222333000181", Cep = "01001-000", Estado = "SP"
        };
        Assert.True(new EmpresaValidator().Validate(e).IsValid);
    }

    [Fact]
    public void Empresa_invalida_reprova_cnpj_slug_e_obrigatorios()
    {
        var e = new Empresa { Slug = "Empresa A!", Cnpj = "123" };
        var r = new EmpresaValidator().Validate(e);
        Assert.False(r.IsValid);
        Assert.Contains(r.Errors, x => x.PropertyName == nameof(Empresa.Cnpj));
        Assert.Contains(r.Errors, x => x.PropertyName == nameof(Empresa.Slug));
        Assert.Contains(r.Errors, x => x.PropertyName == nameof(Empresa.NomeFantasia));
        Assert.Contains(r.Errors, x => x.PropertyName == nameof(Empresa.RazaoSocial));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(-1, false)]
    [InlineData(30, true)]
    public void Produto_tempo_maximo_maior_que_zero(int dias, bool valido)
    {
        var p = new Produto { Nome = "Luva", TempoMaximoUsoDias = dias };
        Assert.Equal(valido, new ProdutoValidator().Validate(p).IsValid);
    }

    [Fact]
    public void Produto_unidades_por_embalagem_e_estoque_minimo_nao_negativos()
    {
        var p = new Produto { Nome = "Luva", UnidadesPorEmbalagem = 0, EstoqueMinimo = -1 };
        var r = new ProdutoValidator().Validate(p);
        Assert.False(r.IsValid);
        Assert.Contains(r.Errors, x => x.PropertyName == nameof(Produto.UnidadesPorEmbalagem));
        Assert.Contains(r.Errors, x => x.PropertyName == nameof(Produto.EstoqueMinimo));
    }

    [Fact]
    public void Funcionario_exige_nome_matricula_e_email_valido()
    {
        Assert.True(new FuncionarioValidator().Validate(
            new Funcionario { Nome = "Maria", Matricula = "M001", Email = "maria@empresa.com" }).IsValid);

        var r = new FuncionarioValidator().Validate(new Funcionario { Email = "sem-arroba" });
        Assert.False(r.IsValid);
        Assert.Contains(r.Errors, x => x.PropertyName == nameof(Funcionario.Nome));
        Assert.Contains(r.Errors, x => x.PropertyName == nameof(Funcionario.Matricula));
        Assert.Contains(r.Errors, x => x.PropertyName == nameof(Funcionario.Email));
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, true)]
    [InlineData(365, true)]
    [InlineData(366, false)]
    public void RegraNegocio_janela_entre_0_e_365(int janela, bool valido)
        => Assert.Equal(valido, new RegraNegocioValidator().Validate(new RegraNegocio { JanelaAvisoVencimentoDias = janela }).IsValid);

    [Fact]
    public void Permissoes_tem_26_entidades_sem_duplicata()
    {
        Assert.Equal(26, Permissoes.Entidades.Count);
        Assert.Equal(26, Permissoes.Entidades.Select(e => e.Chave).Distinct().Count());
        Assert.All(Permissoes.Entidades, e => Assert.True(Permissoes.Existe(e.Chave)));
        Assert.False(Permissoes.Existe("nao-existe"));
        Assert.True(Permissoes.Existe("ponto_entrega"));
        Assert.True(Permissoes.Existe("biometria"));
    }
}
