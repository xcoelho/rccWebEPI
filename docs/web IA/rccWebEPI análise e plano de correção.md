# rccWebEPI: análise e plano de correção

Commit analisado: `58247b9` (25/12/2026) · Análise de 29/12/2026

## Resumo

Há **14 problemas** para corrigir. Recomendo não publicar em produção antes dos 4 críticos.

| ID | Gravidade | Problema |
| --- | --- | --- |
| BUG-117 | Crítica | Ficha de EPI mostra tentativas recusadas como entregas |
| BUG-118 | Crítica | Troca é recusada pela regra R05 (período mínimo) |
| BUG-119 | Crítica | Caddy entra em loop infinito na rota ACME |
| BUG-120 | Crítica | Repositório público com scripts que expõem o sistema |
| BUG-121 | Alta | Importação apaga campos e reativa desligados |
| BUG-122 | Alta | Desligado continua com acesso web e biometria |
| BUG-123 | Alta | Produto inativo e vencido trava todas as retiradas |
| BUG-124 | Média | E-mail de tempo de uso disparado a cada movimentação |
| BUG-125 | Média | Limite de 10 requisições/min dividido entre login e operações |
| BUG-126 | Média | Duas retiradas simultâneas furam a R05 |
| BUG-127 | Média | Desligado não aparece na devolução nem nos filtros |
| BUG-128 | Baixa | Job diário roda com bypass de tenant ligado |
| BUG-129 | Baixa | Entrega preparada grava o supervisor digitado, não o autenticado |
| BUG-130 | Baixa | Limiar facial mínimo permissivo |

**Como foi verificado:** leitura do código dos fluxos principais (não de todos os arquivos). O BUG-119 foi reproduzido com o Caddy 2.8.4 e uma configuração reduzida. Não compilei nem rodei os testes (.NET indisponível aqui), então os demais vêm da leitura do código e precisam de um teste que falhe antes da correção.

## Críticos

### BUG-117: ficha de EPI com entregas que não aconteceram

**Onde:** `FichaService.cs` (\~linha 98) e `PontoEntregaController.RegistrarFalhaConfirmacaoAsync`.

Cada confirmação recusada (senha errada, supervisor inválido, falta de estoque) grava uma `Retirada` com status `Cancelada` e todos os itens. A ficha busca as retiradas **sem filtrar o status**, e as colunas padrão do PDF não incluem Status. O item aparece como entregue, com CA e quantidade. Como a ficha é documento de comprovação (NR-6), este é o problema mais sério.

**Correção:** filtrar `r.Status == StatusRetirada.Entregue` na ficha. Depois, avaliar gravar as falhas só no log operacional. Reemita as fichas já geradas dos funcionários que tenham retiradas canceladas (filtro Status = Cancelada no relatório de Retiradas).

### BUG-118: troca recusada pela R05

**Onde:** `TransacaoService.ConstruirValidarAsync`, chamado por `RegistrarTrocaAsync`.

A troca desliga a R02, mas mantém a R05. Uma bota entregue ontem com período de 180 dias não pode ser trocada por defeito ou tamanho errado: o sistema responde que o EPI ainda está no período mínimo. Os testes de troca usam `PeriodoDias = 1`, o que esconde o erro.

Há um problema ligado: com bloqueio de tamanho ativo, trocar para outro tamanho exige autorização (R03), e a tela de troca não envia supervisor. A troca de tamanho fica impossível.

**Correção:**

- Isentar da R05 apenas o item em que o produto novo é o mesmo que o devolvido. A marca deve ser definida pelo serviço, nunca pelo formulário.
- Adicionar supervisor, senha e motivo na troca, como na retirada, e perguntar se o novo tamanho passa a ser o fixado.

### BUG-119: loop infinito no Caddy

**Onde:** `deploy/Caddyfile.prod`, bloco `http://`, incluído na última correção (BUG-114).

`reverse_proxy caddy:80` envia a requisição para o próprio Caddy, que cai na mesma regra de novo. No teste, **um único acesso** a `/.well-known/acme-challenge/teste` gerou milhares de requisições internas até o cliente desistir. Qualquer pessoa na internet pode derrubar o servidor assim.

**Correção:** remover o bloco `@acme`. O Caddy já atende os desafios de certificado sozinho.

```
http:// {
    redir https://{host}{uri} 308
}
```

### BUG-120: repositório público e teste remoto

Consegui clonar o repositório sem autenticação. Ele contém:

- `ops/teste-remoto/`, que publica o ambiente de desenvolvimento na internet por um túnel Cloudflare, com o usuário `admin` e a senha escrita no código.
- `ultimo-link.txt`, com o endereço do túnel e um token de redefinição de senha (validade de 2 horas).
- `exemplos/concorrente/`, com capturas de tela de outro sistema.

**Ação imediata:** rodar `parar-teste-remoto.cmd` se o túnel estiver ativo, tornar o repositório privado (item que ficou pendente no plano anterior), tirar `ultimo-link.txt` do Git, ler a senha do script de uma variável de ambiente e remover as capturas.

## Altos

### BUG-121: importação destrutiva

**Onde:** `FuncionariosController.Importar`.

No modo de atualização, uma coluna ausente na planilha vira valor vazio. Um CSV só com Nome e Matrícula apaga e-mail, admissão, setor, função, centros de custo e grupo. A situação vazia vira `Ativo`, o que **reativa desligados**.

**Correção:** alterar somente os campos cujas colunas existem no arquivo. Situação vazia mantém a atual.

### BUG-122: desligado mantém acesso

Marcar um funcionário como `Desligado` (tela ou importação) não desativa o usuário web vinculado nem revoga a biometria. Ele continua entrando no sistema e, se tiver permissão, pode autorizar R03.

**Correção:** ao desligar, desativar o usuário, renovar o security stamp, revogar a biometria e apagar a senha do dispositivo. Rodar uma limpeza única para quem já está desligado. A retenção de biometria também é um ponto de LGPD.

### BUG-123: R02 trava o funcionário

Se um EPI obrigatório vencido é inativado, a R02 exige a reposição, mas o sistema recusa o produto por estar inativo. O funcionário não consegue retirar **nenhum** item.

**Correção:** ignorar produtos inativos na R02. O mesmo bloqueio ocorre sem estoque ou sem CA válido (ver Decisões).

## Médios

### BUG-124: e-mails em excesso

Efeito colateral do BUG-111. Toda retirada, devolução ou troca agora agenda `RecalcularTempoUso`, e esse job também envia o alerta de tempo de uso. Com a deduplicação de 6 horas, o destinatário pode receber até 4 e-mails iguais por dia.

**Correção:** o job só recalcula. O envio fica no job diário.

### BUG-125: limite de requisições compartilhado

Retirada, devolução e troca usam a política `login` (10/min por host e IP). Numa empresa atrás de um único IP, todos os operadores e logins dividem esse limite. Na troca de turno, o operador recebe erro 429 e perde o formulário.

**Correção:** criar uma política própria para transações (por exemplo, 60/min por usuário, movendo `UseRateLimiter` para depois da autenticação) e um contador separado para senha errada de supervisor.

### BUG-126: dupla entrega simultânea

Devolução e troca bloqueiam o funcionário, a retirada não. A R05 é validada antes da transação, então dois operadores ao mesmo tempo podem entregar o mesmo EPI duas vezes.

**Correção:** adquirir o lock `RecursoFuncionario` no início da transação, antes dos locks de saldo, e validar as regras dentro dela.

### BUG-127: devolução de desligado

A lista da tela de devolução e os filtros dos relatórios excluem desligados (`TransacoesControllers.cs`, linhas 19 e 351). É justamente no desligamento que o EPI é recolhido e o histórico é consultado.

**Correção:** incluir desligados nessas duas listas, identificados como tal. Conferir também a emissão de ficha para eles.

## Baixos

- **BUG-128:** em `ManutencaoJobs.ExecutarDiario`, a limpeza liga o bypass e ele não é desligado antes do laço por empresa. As consultas filtram por empresa, então não vi vazamento. Adicionar `DefinirBypass(false)`.
- **BUG-129:** na preparação da entrega, `ValidarRetiradaAsync` valida uma cópia, e a entrega pendente grava o texto digitado como nome do supervisor. A retirada confirmada sai correta. Completa o BUG-101.
- **BUG-130:** o limiar mínimo de 70 equivale a similaridade de cosseno 0,40, bem abaixo do usual para o Facenet512 (cerca de 0,70, ou nota 85). O padrão 85 está bom. Subir o mínimo para 83 a 85 e calibrar com rostos reais.

## Plano de implementação

Um commit por fase. Em cada bug, escrever primeiro o teste que falha. O portão é o mesmo do projeto: build, unitários, integração, E2E e atualização do `bugs.md`.

### Fase 0: exposição (hoje, sem mudar o sistema)

- [ ] BUG-120: parar o túnel, tornar o repositório privado, limpar arquivos e trocar senhas usadas em ambientes acessíveis.

### Fase 1: críticos

- [ ] BUG-119: corrigir o Caddyfile. Aceite: o acesso à rota ACME inexistente responde na hora.
- [ ] BUG-117: filtrar a ficha e reemitir as afetadas. Aceite: confirmação recusada não aparece no PDF.
- [ ] BUG-118: R05 e R03 na troca. Aceite: com período de 180 dias, trocar no dia seguinte funciona; trocar por outro produto recém-entregue continua bloqueado.

### Fase 2: dados e acesso

- [ ] BUG-121: importação parcial preserva os demais campos.
- [ ] BUG-122: desligado não faz login nem autoriza R03.
- [ ] BUG-123: produto inativo não bloqueia a retirada.
- [ ] BUG-127: desligado aparece na devolução e nos relatórios.

### Fase 3: concorrência e operação

- [ ] BUG-126: duas retiradas paralelas resultam em só uma entrega.
- [ ] BUG-125: 20 retiradas em um minuto não bloqueiam o login.
- [ ] BUG-124: uma retirada não envia alerta de tempo de uso.

### Fase 4: ajustes

- [ ] BUG-128, 129 e 130.
- [ ] Remover `QuantidadeRetiradaDisponivelAsync`, que não é usado.

## Melhorias sugeridas (não são bugs)

- **Condição na devolução:** hoje o EPI usado volta ao estoque disponível se o produto permite devolução. Sugiro escolher entre reutilizável, higienização e descarte.
- **Permissão de usuários:** quem edita usuários pode atribuir qualquer nível, inclusive a si mesmo. Limitar aos níveis iguais ou inferiores.
- **Recálculo por funcionário:** recalcular só quem movimentou, em vez da empresa inteira.
- **Reconhecimento facial:** hoje vale o melhor dos 3 quadros. Exigir também que os quadros sejam da mesma pessoa.

## Decisões para você

| Pergunta | Minha sugestão |
| --- | --- |
| Troca do mesmo produto ignora a R05? | Sim, com motivo obrigatório |
| EPI obrigatório sem estoque bloqueia os outros itens? | Não; liberar com justificativa registrada |
| Afastado (`Inativo`) perde o acesso web? | Não; só o desligado |
| Falhas de confirmação continuam na tabela de retiradas? | Por enquanto sim, filtradas na ficha |
