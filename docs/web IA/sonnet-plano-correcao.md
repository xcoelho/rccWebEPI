# rccWebEPI: bugs e plano de correção

Revisão do commit f000b8f · 25/12/2026

## Resumo

O sistema está bem estruturado, mas eu **não publicaria em produção antes de corrigir os itens 1 e 2 e decidir o item 3**.

Esta foi uma leitura estática e parcial do código, focada em retirada, devolução, troca, estoque, Ponto de Entrega, API e isolamento entre empresas. Não compilei nem executei testes. Telas, PDF, importação, webhooks, biometria e scripts de deploy não foram revisados a fundo.

| # | Problema | Gravidade | Esforço |
| --- | --- | --- | --- |
| 1 | Entrega com tamanho autorizado (R03) não pode ser confirmada no Ponto de Entrega | Crítica | Médio |
| 2 | Retirada devolve erro 500 em disputa de bloqueio de estoque | Alta | Pequeno |
| 3 | Troca entrega EPI sem a confirmação obrigatória do funcionário | Alta | Pequeno a médio |
| 4 | Qualquer permissão de edição autoriza a R03 | Alta | Pequeno |
| 5 | Grupos e Treinamentos ignoram a restrição por setor | Média | Pequeno |
| 6 | Tempo de uso fica desatualizado após movimentações | Média | Pequeno |
| 7 | Filtro de empresa libera tudo quando não há contexto | Preventiva | Médio |

## Bugs confirmados na leitura do código

### 1. R03 trava no Ponto de Entrega

Na preparação, o supervisor e a senha são validados, mas `EntregaPendenteItem` é gravado só com `TamanhoAutorizado`, `AutorizadoPor` e `MotivoAutorizacao`. Na confirmação, `ExecutarRetiradaAsync` remonta os itens e chama `ValidarSupervisorR03Async`, que exige `SupervisorUsuarioId` e `SupervisorSenha`. A confirmação sempre falha com “Informe o supervisor autorizador”, seja por face, senha ou supervisor.

Há um segundo efeito: o nome do supervisor é preenchido numa cópia do input (`ValidarRetiradaAsync`), então `AutorizadoPor` grava o que veio do formulário, e não o supervisor autenticado.

**Correção:** gravar no item pendente o ID e o nome do supervisor e a hora da autorização, definidos pelo servidor. Na confirmação, não pedir a senha de novo, mas conferir se o supervisor continua ativo, com permissão e diferente do operador. Essa marca de “já autorizado” não pode vir do formulário. Exige migration.

### 2. Erro 500 na retirada

`EstoqueMotor.BaixarAsync` lança `OperacaoBloqueadaException` quando não consegue o bloqueio. Devolução e troca tratam essa exceção e os erros SQL 1205/1222. `ExecutarRetiradaAsync` não trata. Além disso, a retirada bloqueia os saldos na ordem dos itens, então duas retiradas com os mesmos produtos em ordem inversa podem travar uma à outra.

**Correção:** adquirir os bloqueios em ordem fixa antes das baixas, como já é feito na troca, e adicionar os mesmos `catch`. `AjustarAsync` também merece tratamento de erro.

### 3. Troca contorna a confirmação obrigatória

Com `ExigirConfirmacao` ligado, a retirada pela web é bloqueada, mas `RegistrarTrocaAsync` e o `TrocasController` não verificam a opção. Quem já tem um item retirado pode receber um item novo sem face, senha ou supervisor.

**Correção:** decidir a regra. A opção simples é bloquear a troca quando a confirmação for obrigatória. A completa é levar a troca para o Ponto de Entrega.

### 4. Permissão fraca na R03

`ValidarSupervisorR03Async` aceita qualquer usuário com `Editar` em qualquer entidade, por exemplo apenas treinamentos. O fallback do Ponto de Entrega exige `ponto_entrega`.

**Correção:** exigir uma permissão específica (`ponto_entrega` ou uma nova, de autorização R03).

No mesmo método, senha errada conta para o bloqueio da conta do supervisor, permitindo que um operador a bloqueie de propósito. Antes de remover essa contagem, coloque limite de requisições em `/retiradas` e nas trocas, para não abrir espaço a tentativa de senha.

### 5. Restrição por setor incompleta

As listas de funcionários em Grupos e Treinamentos (`OperacaoControllers.cs`) filtram só por empresa. O registro de treinamento também aceita qualquer funcionário da empresa. Um usuário restrito a um setor vê e altera dados de outros.

**Correção:** aplicar `SetoresPermitidos` nessas consultas e `FuncionarioNoEscopoAsync` nas gravações.

### 6. Tempo de uso desatualizado

`AgendarCalculoUso` existe, mas não é chamado. O cálculo roda às 03:00 ou manualmente, então relatórios e alertas podem mostrar como vencido um EPI reposto no mesmo dia.

**Correção:** agendar o recálculo após retirada, devolução e troca, de preferência só do funcionário afetado. A troca também não agenda o alerta de estoque baixo.

## Melhorias e regras a confirmar

### 7. Filtro de empresa sem contexto

`FiltroEmpresaId` fica nulo quando não há empresa definida, mesmo sem bypass, e o filtro global então retorna todas as empresas. Não encontrei uma rota que explore isso, mas uma falha futura vazaria dados. Para corrigir, use `Guid.Empty` quando não houver empresa e não houver bypass, **e ligue o bypass explicitamente nos jobs**, que hoje dependem desse comportamento.

### Regras para você decidir

- A quantidade definida no grupo de EPI é só sugestão: não há limite na retirada. Deve haver um máximo ou um alerta?
- Um EPI devolvido continua contando como em uso no cálculo de vencimento. É o esperado?

### Repositório

O repositório é público (clonei sem autenticação). Ele contém capturas do sistema concorrente em `exemplos/concorrente`, os relatórios de falhas (`bugs.md`, `docs/web IA`) e a senha de desenvolvimento do SQL Server. Recomendo torná-lo privado e nunca usar essa senha em produção.

## Plano de implementação

### Etapa 0: preparação

- Tornar o repositório privado.
- Criar uma branch de correção e confirmar que os testes atuais passam.

### Etapa 1: bloqueadores

- Escrever primeiro um teste que prepare uma entrega com R03 e a confirme. Ele deve falhar hoje.
- Corrigir os itens 1 e 4 juntos (migration e permissão).
- Corrigir o item 2 e testar duas retiradas simultâneas com itens em ordem inversa.

### Etapa 2: regras de acesso

- Aplicar a decisão do item 3, com teste que tente a troca com confirmação obrigatória.
- Corrigir o item 5, com teste de usuário restrito a um setor.

### Etapa 3: consistência

- Corrigir o item 6.
- Corrigir o item 7 em commit separado, rodando todos os testes e o job diário.

### Etapa 4: validação antes da VPS

- Rodar testes unitários, de integração e E2E. O `bugs.md` registra que o Playwright não foi executado.
- Em homologação, fechar os itens que o `bugs.md` marca como pendentes de VPS e testar a restauração de um backup.
