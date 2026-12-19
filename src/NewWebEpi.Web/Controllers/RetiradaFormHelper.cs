using System.Globalization;
using NewWebEpi.Application;

namespace NewWebEpi.Web.Controllers;

public static class RetiradaFormHelper
{
    public static RetiradaInput Montar(Guid funcionarioId, Guid armazemId, string? observacao, IFormCollection form)
    {
        var input = new RetiradaInput
        {
            FuncionarioId = funcionarioId,
            ArmazemId = armazemId,
            Observacao = string.IsNullOrWhiteSpace(observacao) ? null : observacao.Trim(),
            TipoEntrega = "Normal",
            ChaveIdempotencia = Guid.TryParse(form["idempotencyKey"], out var chave) ? chave : null
        };
        foreach (var selecionado in form["item"].Where(v => !string.IsNullOrWhiteSpace(v)))
        {
            if (!Guid.TryParse(selecionado, out var produtoId)) continue;
            var tamanhoId = Guid.TryParse(form[$"tamanho_{produtoId}"], out var t) ? t : Guid.Empty;
            Guid? certId = Guid.TryParse(form[$"certificado_{produtoId}"], out var c) ? c : null;
            // BUG-092.1: pt-BR ("1,5"=1.5); inválido rejeitado pelo serviço (qtd<=0), sem default silencioso.
            var qtd = QuantidadeParse.Tentar(form[$"quantidade_{produtoId}"], out var q) ? q : 0m;
            var aut = form[$"autorizado_{produtoId}"].ToString();
            var autorizado = aut is "true" or "on" or "1";
            Guid? supId = Guid.TryParse(form[$"supervisor_{produtoId}"], out var s) ? s : null;
            input.Itens.Add(new RetiradaItemInput
            {
                ProdutoId = produtoId, TamanhoId = tamanhoId, CertificadoId = certId, Quantidade = qtd,
                TamanhoAutorizado = autorizado, AutorizadoPor = form[$"autorizadoPor_{produtoId}"], MotivoAutorizacao = form[$"motivo_{produtoId}"],
                SupervisorUsuarioId = supId, SupervisorSenha = form[$"supervisorSenha_{produtoId}"]
            });
        }
        return input;
    }
}
