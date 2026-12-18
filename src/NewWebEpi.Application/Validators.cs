using FluentValidation;
using NewWebEpi.Domain;

namespace NewWebEpi.Application;

public class EmpresaValidator : AbstractValidator<Empresa>
{
    public EmpresaValidator()
    {
        RuleFor(x => x.Slug).Must(Regras.SlugValido).WithMessage("Slug inválido. Use letras minúsculas, números e hífen (3 a 40 caracteres).");
        RuleFor(x => x.Slug).Must(s => !Regras.SlugReservado(s)).WithMessage("Este endereço é reservado pelo sistema.");
        RuleFor(x => x.NomeFantasia).NotEmpty().WithMessage("Informe o nome fantasia.").MaximumLength(150);
        RuleFor(x => x.RazaoSocial).NotEmpty().WithMessage("Informe a razão social.").MaximumLength(200);
        RuleFor(x => x.Cnpj).Must(Regras.CnpjValido).WithMessage("CNPJ inválido.");
        RuleFor(x => x.Cep).Must(Regras.CepValido).When(x => !string.IsNullOrWhiteSpace(x.Cep)).WithMessage("CEP inválido.");
        RuleFor(x => x.Estado).Must(Regras.UfValida).When(x => !string.IsNullOrWhiteSpace(x.Estado)).WithMessage("UF inválida.");
    }
}

public class ProdutoValidator : AbstractValidator<Produto>
{
    public ProdutoValidator()
    {
        RuleFor(x => x.Nome).NotEmpty().WithMessage("Informe o nome do produto.").MaximumLength(150);
        RuleFor(x => x.TempoMaximoUsoDias).GreaterThan(0).WithMessage("Tempo máximo de uso deve ser maior que zero.");
        RuleFor(x => x.UnidadesPorEmbalagem).GreaterThan(0).When(x => x.UnidadesPorEmbalagem.HasValue).WithMessage("Unidades por embalagem deve ser maior que zero.");
        RuleFor(x => x.EstoqueMinimo).GreaterThanOrEqualTo(0).When(x => x.EstoqueMinimo.HasValue).WithMessage("Estoque mínimo não pode ser negativo.");
    }
}

public class FuncionarioValidator : AbstractValidator<Funcionario>
{
    public FuncionarioValidator()
    {
        RuleFor(x => x.Nome).NotEmpty().WithMessage("Informe o nome do funcionário.").MaximumLength(150);
        RuleFor(x => x.Matricula).NotEmpty().WithMessage("Informe a matrícula.").MaximumLength(40);
        RuleFor(x => x.Email).EmailAddress().When(x => !string.IsNullOrWhiteSpace(x.Email)).WithMessage("E-mail inválido.");
    }
}

public class RegraNegocioValidator : AbstractValidator<RegraNegocio>
{
    public RegraNegocioValidator()
    {
        RuleFor(x => x.JanelaAvisoVencimentoDias).InclusiveBetween(0, 365).WithMessage("Janela de aviso deve estar entre 0 e 365 dias.");
        RuleFor(x => x.EstoqueBaixoPadrao).GreaterThanOrEqualTo(0).WithMessage("Estoque baixo padrão não pode ser negativo.");
    }
}
