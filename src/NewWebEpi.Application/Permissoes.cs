namespace NewWebEpi.Application;

public sealed record EntidadePermissao(string Chave, string Rotulo, string Grupo);

public static class Permissoes
{
    public static readonly IReadOnlyList<EntidadePermissao> Entidades = new List<EntidadePermissao>
    {
        new("funcionarios", "Funcionários", "Organização"),
        new("setores", "Setores", "Organização"),
        new("centros_custo", "Centros de Custo", "Organização"),
        new("funcoes", "Funções", "Organização"),
        new("produtos", "Produtos", "Estoque"),
        new("armazens", "Armazéns", "Estoque"),
        new("estoque", "Saldos e Estoque", "Estoque"),
        new("movimentacoes", "Movimentações", "Estoque"),
        new("grupos", "Grupos", "Operação"),
        new("maquinas", "Máquinas", "Operação"),
        new("treinamentos", "Treinamentos", "Operação"),
        new("retiradas", "Retiradas", "Transações"),
        new("devolucoes", "Devoluções", "Transações"),
        new("trocas", "Trocas", "Transações"),
        new("ponto_entrega", "Ponto de Entrega", "Transações"),
        new("relatorios", "Relatórios", "Relatórios"),
        new("modelos_ficha", "Modelos de Ficha", "Configurações"),
        new("biometria", "Biometria Facial", "Configurações"),
        new("alertas_notificacao", "Notificações", "Configurações"),
        new("usuarios", "Usuários Web", "Configurações"),
        new("niveis_acesso", "Níveis de Acesso", "Configurações"),
        new("empresa", "Configuração da Empresa", "Configurações"),
        new("regras_negocio", "Regras de Negócio", "Configurações"),
        new("logs_auditoria", "Logs de Auditoria", "Configurações"),
        new("logs_operacionais", "Logs Operacionais", "Configurações"),
        new("integracao_api", "Integração de API", "Configurações"),
    };

    public static bool Existe(string chave) => Entidades.Any(e => e.Chave == chave);
}
