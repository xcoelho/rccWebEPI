# Manual do Usuário — NewWebEpi (Gestão de EPI)

> Guia rápido para quem opera o sistema no dia a dia (almoxarifado, supervisores e equipe de SST).

## 1. Entrar no sistema

1. Abra o endereço da sua empresa (ex.: `empresa-a.sistema.seudominio.com.br`).
2. Informe **usuário ou e-mail** e **senha** → **Entrar**.
3. “Manter conectado neste dispositivo” mantém a sessão; “Esqueci minha senha” envia um link por e-mail.
4. O tema claro/escuro persiste entre visitas (botão de sol/lua no topo).

Erros comuns: senha incorreta mostra mensagem genérica (não revela qual dado falhou); 5 falhas bloqueiam temporariamente (15 min).

## 2. Dashboard

- Cartões no topo: **Retiradas hoje / na semana / no mês**, **Funcionários ativos**, **Produtos** e **Máquinas**.
- Gráficos: retiradas por dia e produtos mais retirados. Atalhos: **Nova retirada**, **Nova devolução**, **Nova troca**, **Emitir ficha**.

## 3. Registrar uma retirada

1. Menu **Transações → Nova retirada** (ou o atalho no dashboard).
2. Selecione o **funcionário** (precisa estar ativo e ter grupo de EPI) — o cartão mostra setor, função, centro de custo e grupo.
3. Veja as **pendências**: EPIs vencidos são destacados; quando a retirada obrigatória está ativa, é preciso repor o item vencido na mesma retirada.
4. Escolha o **armazém/ponto de entrega** e os **itens do grupo** (produto + tamanho + quantidade).
   - Item bloqueado para o funcionário não aparece/limita a seleção.
   - Tamanho diferente do fixado exige **autorização de supervisor + motivo**.
5. Confira o estoque (sem saldo, a retirada é bloqueada) → **Confirmar**. O saldo baixa na hora e a retirada fica registrada com data/hora e responsável.

## 4. Devolução e troca

- **Devolução**: escolha funcionário e itens retirados (quantidade até o limite retirado). Itens cujo produto permite devolução voltam ao estoque automaticamente.
- **Troca**: informe o produto devolvido e o novo (com tamanhos); os saldos são ajustados nos dois sentidos.

## 5. Minhas entregas e fichas

- Em **Transações**, filtre por período, funcionário, setor, produto, ponto e status; toque no **olho** para ver o detalhe completo.
- **Ficha de EPI**: gere o PDF individual do funcionário (botão na listagem de funcionários ou em Fichas → Emitir). O PDF traz código de verificação e QR — qualquer pessoa confere a autenticidade em `/fichas/verificar/{codigo}`.
- Para vários funcionários, use **Fichas → Lote** (gera um ZIP com um PDF por funcionário).

## 6. Relatórios e exportações

- **Relatórios**: Retiradas, Devoluções, Trocas, Registros de Treinamento e Tempo de Uso de EPI (quem está vencido ou “a vencer”).
- Use os filtros (drawer) e **Exportar** (Excel ou CSV) respeitando os filtros aplicados. Exportações grandes rodam em segundo plano e ficam em **Exportações** para download.

## 7. Estoque no dia a dia

- **Movimentações**: entradas, ajustes (com motivo) e transferências entre armazéns.
- Fique de olho nos selos **Sem estoque** (vermelho) e **Estoque baixo** (amarelo) em Produtos/Armazéns.

## 8. Dúvidas frequentes

| Sintoma | O que fazer |
|---|---|
| “Funcionário inativo/desligado não pode participar” | Reative o funcionário (Funcionários → Editar) ou escolha outro. |
| “Produto não faz parte do grupo” | O funcionário precisa estar no grupo correto (Organização → Funcionários). |
| “Estoque insuficiente” | Registre uma entrada/transferência em Movimentações. |
| “Tamanho divergente exige autorização” | Informe supervisor autorizador + motivo na retirada. |
| Menu/setor invisível | Seu nível de acesso restringe setores — fale com o administrador. |

Suporte do administrador: ver `docs/MANUAL-ADMINISTRADOR.md`.
