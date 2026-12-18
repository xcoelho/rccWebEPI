namespace NewWebEpi.Domain;

/// <summary>Entidade pertencente a uma empresa (tenant).</summary>
public interface ITenantEntity
{
    Guid EmpresaId { get; set; }
}

public interface ISoftDeletable
{
    DateTimeOffset? ExcluidoEmUtc { get; set; }
    Guid? ExcluidoPorUsuarioId { get; set; }
}

public abstract class EntityBase
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
}

public enum TipoEscopoUsuario { Empresa = 1, AdminRC = 3 }
public enum TipoTokenUsuario { Convite = 1, Redefinicao = 2 }
public enum SituacaoFuncionario { Ativo = 1, Inativo = 2, Desligado = 3 }
public enum TipoAcessoFuncionario { Funcionario = 1, AdministradorLocal = 2 }
public enum TipoArmazem { PontoEntrega = 1, Estoque = 2 }
public enum TipoMovimentacao
{
    Entrada = 1, Ajuste = 2, Saida = 3, TransferenciaSaida = 4, TransferenciaEntrada = 5,
    Devolucao = 6, TrocaSaida = 7, TrocaEntrada = 8, Estorno = 9
}
public enum OrigemMovimentacao { Manual = 1, Retirada = 2, Devolucao = 3, Troca = 4, Importacao = 5 }
public enum OrigemTransacao { Web = 1, Maquina = 2, Api = 3, PontoEntrega = 4 }
public enum StatusRetirada { Entregue = 1, Cancelada = 2 }
public enum StatusEntrega { Sucesso = 1, Falha = 2 }
public enum StatusRegistroTreinamento { Pendente = 1, Concluido = 2, Vencido = 3 }
public enum OrigemTreinamento { Web = 1, Importacao = 2, Maquina = 3 }
public enum StatusMaquina { Online = 1, Offline = 2 }
public enum OrigemLog { Sistema = 1, Usuario = 2, Maquina = 3 }
public enum TipoSecaoFicha { Cabecalho = 1, DadosFuncionario = 2, QuebraPagina = 3, TextoLivre = 4, TabelaTransacoes = 5, Assinatura = 6 }
public enum TipoAlerta { EstoqueBaixo = 1, DispositivoOffline = 2, ErroRetirada = 3, TempoMaximoUso = 4 }
public enum StatusEnvio { Pendente = 1, Enviado = 2, Falha = 3 }
public enum StatusExportacao { Pendente = 1, Processando = 2, Concluida = 3, Falha = 4 }
public enum StatusUsoEpi { Ok = 0, AVencer = 1, Vencido = 2 }
public enum TipoExportacao { Xlsx = 1, CsvPontoVirgula = 2, CsvVirgula = 3, CsvLegado = 4 }
