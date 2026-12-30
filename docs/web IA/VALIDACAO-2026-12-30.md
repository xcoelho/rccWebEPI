# Validação da análise web IA — 2026-12-30

> Método: li a análise `docs/web IA/rccWebEPI análise e plano de correção.md` (14 itens, BUG-117..130)
> e conferi **cada alegação linha a linha contra o código atual** (commit `58247b9`, HEAD) e contra o
> `bugs.md` (BUG-001..116). **Nenhum código foi alterado** — este documento só valida, classifica e
> confirma o plano. Sem build/testes nesta rodada (revisão estática + verificação de configuração).
>
> Legenda: **REAL** = confirmado no código · **PARCIAL** = procede com ressalva · **NÃO** = não se
> confirma no código atual.

## 1. Resumo executivo

- **14 de 14 achados são REAIS** (nenhum falso positivo): 4 Críticos, 3 Altos, 4 Médios, 3 Baixos.
- **7 são efeitos colaterais/regressões das correções das rodadas anteriores:**
  BUG-117 (efeito do BUG-063), BUG-118 (BUG-035 + BUG-096), BUG-119 (regressão do BUG-114),
  BUG-124 (efeito do BUG-111), BUG-125 (regressão do BUG-105), BUG-128 (regressão do BUG-100) e
  BUG-129 (residual do BUG-101). BUG-123 é interação com o BUG-050. Os demais são lacunas antigas.
- **Teste que esconde defeito:** o cenário de troca usa `PeriodoDias = 1`
  (`AnaliseWebSonnetTests.cs:353`) — e no próprio commit `58247b9` o valor foi reduzido de 30 para 1
  ("dentro da janela"). Com período real (ex.: 180 dias) a R05 bloqueia a troca (BUG-118).
- **Fase 0 (exposição) é operacional e independe de código:** repositório público com senha
  `admin`/`Admin@2026!` e token de reset em `ops/teste-remoto/ultimo-link.txt` (confirmado via API
  do GitHub: `"private": false`, `"visibility": "public"`).
- O item "remover `QuantidadeRetiradaDisponivelAsync`" também se confirma: o método
  (`TransacaoService.cs:667-673`) não tem nenhum chamador.
- As 4 "melhorias sugeridas" da análise não foram tratadas como bug (fora do escopo da verificação).

## 2. Tabela de validação

| ID | Veredito | Evidência no código (commit 58247b9) | Cruzamento com `bugs.md` |
|---|---|---|---|
| BUG-117 | **REAL · Crítica** | `FichaService.cs:98-101` busca `_db.Retiradas` sem filtro de status; o loop em `:126` também não filtra; `PontoEntregaController.cs:57-82` (`RegistrarFalhaConfirmacaoAsync`) grava `Retirada` com `Status = Cancelada` e **todos os itens** (chamado em `:492` e `:573`). Colunas padrão do modelo novo (`FichasControllers.cs:66`, `AdminController.cs:183`) e o fallback do gerador (`FichaPdfGenerator.cs:257`) **não** incluem `status`. | Efeito colateral do BUG-063 (falha gravada como Retirada Cancelada). |
| BUG-118 | **REAL · Crítica** | `RegistrarTrocaAsync` chama `ConstruirValidarAsync(..., validarR02: false)` (`TransacaoService.cs:834`) — a R05 continua ativa (`:139-145`); o item novo é montado sem `TamanhoAutorizado`/supervisor (`:824-833`); a R03 exige `TamanhoAutorizado` (`:157-160`); `TrocaItemInput` não tem campo de supervisor (`Dtos.cs:95-104`), `TrocasController.Registrar` não lê nenhum (`TransacoesControllers.cs:566-586`) e `Views/Trocas/Nova.cshtml` não tem campo de supervisor. Testes de troca usam `PeriodoDias = 1` (`AnaliseWebSonnetTests.cs:353`), que cai em "A vencer" (janela 30d) e não exercita a R05. | Combinação BUG-035 (R05 no item novo da troca) + BUG-096 (R05 passou a bloquear). |
| BUG-119 | **REAL · Crítica** | `deploy/Caddyfile.prod:30-34`: bloco `http://` com `@acme path /.well-known/acme-challenge/*` → `reverse_proxy caddy:80`; o serviço `caddy` é o próprio container (`deploy/docker-compose.prod.yml:114-129`) → proxy reverso para si mesmo; token inexistente não é interceptado pelo handler ACME interno e reentra na mesma rota (loop). | Regressão do BUG-114 (bloco `http://` adicionado em 25/12). |
| BUG-120 | **REAL · Crítica (operacional)** | API do GitHub para `xcoelho/rccWebEPI`: `"private": false`, `"visibility": "public"`. `ops/teste-remoto/gerar-link-acesso.mjs:73` tem `login('admin', 'Admin@2026!')`; `ops/teste-remoto/ultimo-link.txt:1-3` (URL trycloudflare + token de reset + usuário) está versionado (`git ls-files`); scripts do túnel e `exemplos/concorrente/**` (capturas de outro sistema) também versionados. | Pendência do plano anterior ("tornar repositório privado"). |
| BUG-121 | **REAL · Alta** | `FuncionariosController.cs:412-413`: no modo `atualizar`, sobrescreve `Email`, `DataAdmissao`, `Situacao`, `SetorId`, `FuncaoId`, `CentroCustoId`, `CentroCusto2Id` e `GrupoId` com o que veio (vazio vira `null`/`Ativo`); `:393` mapeia `""` → `SituacaoFuncionario.Ativo` (reativa desligado). | Lacuna antiga. |
| BUG-122 | **REAL · Alta** | `FuncionariosController.SalvarBasico` (`:184-196`) e `Importar` (`:412-413`) só gravam `Situacao`; nenhum desativa usuário ou revoga biometria. Só a **exclusão** desativa o usuário (`:307-308`). O login checa apenas `user.Ativo` (`AccountController.cs:69-76`), não a situação do funcionário vinculado. A R03 (`TransacaoService.cs:66-75`) também só olha `user.Ativo` + permissão `ponto_entrega`. A biometria só é revogada pelo fluxo explícito (`BiometriaService.cs:109-125`). | Lacuna antiga (LGPD). |
| BUG-123 | **REAL · Alta** | `ConstruirValidarAsync`: item de produto inativo é rejeitado (`TransacaoService.cs:134`); a R02 (`:178-192`) percorre `grupoProdutos` **sem checar `Ativo`** e exige o produto no input (`:189`); incluir o item falha em `:134`, não incluir falha na R02 → retirada bloqueada por inteiro. Idem CA vencido (`:153-154`) e estoque (`:203-207`). | Interação com BUG-050 (rejeição de inativo). |
| BUG-124 | **REAL · Média** | `ExportacaoJobs.RecalcularTempoUso` (`Jobs.cs:50-58`) chama `DispararAsync(empresaId, TempoMaximoUso)` após recalcular; `AgendarCalculoUso` é chamado em retirada (`TransacaoService.cs:617`), devolução (`:780`) e troca (`:939`). Dedup de 6h por (alerta, tipo) em `NotificacaoService.cs:103-108` → até 4 envios/dia. | Efeito colateral do BUG-111. |
| BUG-125 | **REAL · Média** | `Program.cs:123-126`: política `login` = 10 req/min por partição `host/IP` (`ChaveLimite`). A mesma política foi aplicada aos 3 POSTs de transação no commit `58247b9` (`TransacoesControllers.cs:200, 382, 555`, comentário do BUG-105) → login + retirada + devolução + troca dividem os 10/min por IP; 429 ao estourar. | Regressão do BUG-105. |
| BUG-126 | **REAL · Média** | `ExecutarRetiradaAsync`: `ConstruirValidarAsync` roda **antes** da transação (`TransacaoService.cs:390` vs `:413`); dentro da tx só são adquiridos locks de saldo (`:418-430`); `RecursoFuncionario` é usado em devolução (`:715`) e troca (`:847`), não na retirada. Duas retiradas paralelas do mesmo funcionário passam ambas pela R05 antes de qualquer lock → dupla entrega se houver saldo. | Lacuna antiga (applock por funcionário só em devolução/troca, BUG-037). |
| BUG-127 | **REAL · Média** | `TransacoesControllers.cs:19` (`FiltrosHelper.OpcoesAsync`: `f.Situacao != SituacaoFuncionario.Desligado`) e `:351` (`DevolucoesController.MontarNovaAsync` idem); também `:522` (troca). Fichas `Emitir`/`Lote` listam só `Ativo` (`FichasControllers.cs:269, 313`). As linhas citadas na análise batem exatamente. | Lacuna antiga. |
| BUG-128 | **REAL · Baixa** | `ManutencaoJobs.ExecutarDiario` (`Jobs.cs:93-118`) chama `LimparEntregasExpiradas` (`:124`, `DefinirBypass(true)` sem reset) e `PurgarAuditoriaAsync` (`:146`); `TenantContext.DefinirEmpresa` (`CoreServices.cs:20-23`) não desliga o bypass; `FiltroEmpresaId` fica `null` (`AppDbContext.cs:21`), desligando o filtro global no laço. As consultas do laço filtram por `EmpresaId` explicitamente, então não há vazamento visível hoje. | Regressão do BUG-100. |
| BUG-129 | **REAL · Baixa** | `PontoEntregaController.Preparar` (`:177`) chama `ValidarRetiradaAsync`, que valida `CopiarInput(input)` (`TransacaoService.cs:221`, `:39-54`); o nome autenticado é gravado na **cópia** (`:169-173`). A entrega pendente grava `item.AutorizadoPor` do formulário em `AutorizadoPor` e `SupervisorNome` (`PontoEntregaController.cs:199, 202`). Na confirmação o nome é corrigido (`TransacaoService.cs:306-312`) — a Retirada final sai correta. | Residual do BUG-101. |
| BUG-130 | **REAL · Baixa (config/decisão)** | `RegrasBiometria.LimiarMinimo = 70`, `LimiarPadrao = 85` (`BiometriaContratos.cs:71-73`); `deploy/face-engine/main.py:359-360` converte `score = (cosine+1)/2*100` → nota 70 = cosseno 0,40; nota 85 = cosseno 0,70 (limiar usual do Facenet512). | Lacuna antiga (calibração). |

## 3. Nuances e ressalvas (não mudam o veredito)

1. **BUG-117 — coluna Status:** o modelo padrão criado pelo sistema não tem a coluna `status`, mas o
   modelo do seed tem (`SeedService.cs:418, 479`). Mesmo com a coluna, a linha cancelada aparece como
   "Retirada" com CA/quantidade/data; o veredito (documento de comprovação NR-6) se mantém.
2. **BUG-118 — teste "escondido":** além do `PeriodoDias = 1`, o teste de troca
   (`AnaliseWebSonnetTests.cs:397-402`) troca CA1→CA2 no **mesmo** produto e com janela de 30 dias
   (empresa-a) — sempre "A vencer". O caso "período longo + mesmo produto" não existe na suíte.
3. **BUG-124 — emissão:** o alerta de tempo de uso sai **só** pelo job `RecalcularTempoUso`; o
   `AgendarNotificacoes` pós-retirada enfileira apenas `EstoqueBaixo`. O efeito descrito (até 4
   e-mails/dia) procede; o e-mail do job diário das 03:00 pode ser suprimido pela dedup de 6h se
   houve envio recente.
4. **BUG-128 — alcance:** o bypass verdadeiro no laço não vaza hoje porque cada consulta filtra
   `EmpresaId` explicitamente; é defesa em profundidade (por isso Baixa, como na análise).
5. **BUG-130 — natureza:** não é defeito funcional; é decisão de calibração (subir o mínimo para
   83–85 exige medir com rostos reais). O padrão atual (85) já equivale a 0,70.

## 4. Plano (confirmado, com ajustes de teste)

O plano em fases da análise (Fase 0 exposição → Fase 1 críticos → Fase 2 dados/acesso → Fase 3
concorrência/operação → Fase 4 ajustes) está mantido, com os seguintes ajustes de teste:

- **Fase 0 (hoje, operacional):** BUG-120 — parar túnel se ativo, repositório privado, remover
  `ultimo-link.txt`/capturas do Git, ler a senha do script de variável de ambiente e rotacionar
  senhas expostas (seed admin) — sem mudança de código de produto.
- **Fase 1:** BUG-119 (Caddyfile: remover `@acme`), BUG-117 (filtro `Status == Entregue` na ficha +
  reemitir fichas afetadas), BUG-118 (R05 isenta só o mesmo produto; supervisor/senha/motivo na
  troca). Teste que falha antes: troca com `PeriodoDias = 180` no dia seguinte à entrega (hoje falha);
  troca de tamanho com `BloqueiaTamanhoDiferente` ativo (hoje falha).
- **Fase 2:** BUG-121 (atualizar só colunas presentes; situação vazia mantém), BUG-122 (desligar:
  desativar usuário, renovar security stamp, revogar biometria, limpar senha do dispositivo + limpeza
  única), BUG-123 (R02 ignora inativo; decidir sem estoque/CA), BUG-127 (incluir desligados em
  devolução/filtros, identificados).
- **Fase 3:** BUG-126 (lock `RecursoFuncionario` no início da tx de retirada e validar dentro),
  BUG-125 (política própria de transações + contador separado de senha de supervisor), BUG-124
  (job só recalcula; envio fica no diário).
- **Fase 4:** BUG-128/129/130 + remover `QuantidadeRetiradaDisponivelAsync` (confirmado sem uso).
- As decisões da tabela "Decisões para você" da análise permanecem em aberto para aprovação antes
  da Fase 1 (troca do mesmo produto ignora R05?; EPI obrigatório sem estoque bloqueia?; Inativo
  perde acesso web?; falhas continuam na tabela de retiradas?).

## 5. Limitações desta validação

- Revisão **estática** contra o commit `58247b9` (HEAD); não executei build, testes nem reproduzi em
  runtime. O BUG-119 foi confirmado por leitura da configuração (auto-proxy para `caddy:80` no
  próprio container); a reprodução com Caddy fica para o teste de aceite da Fase 1.
- BUG-120 confirmado por `git ls-files` + API pública do GitHub (repositório público neste momento).
- As 4 "melhorias sugeridas" da análise (condição na devolução, permissão de usuários, recálculo por
  funcionário, comparação dos 3 quadros faciais) não foram validadas — a análise não as classifica
  como bug.

— Validação executada em 2026-12-30 sobre o commit `58247b9`. Nenhum arquivo de produto foi alterado.
