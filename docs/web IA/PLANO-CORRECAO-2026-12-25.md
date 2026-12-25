# Plano de correção — análises Qwen 4 Max e Sonnet (25/12/2026)

> Escopo: validar item a item as duas avaliações em `docs/web IA/qwen4-max.txt` e
> `docs/web IA/sonnet-plano-correcao.md` contra o código no commit `f000b8f` (+ working tree
> atual com as correções BUG-093..098), classificar o que é **verdadeiro / parcial / falso ou
> já coberto**, e propor um plano de correção em fases.
>
> **Estado (25/12/2026): IMPLEMENTADO E VALIDADO nas Fases 0–4** (gate local PASS:
> unitários 190/190, integração 41/41, E2E/simulações verdes). Decisões tomadas:
> bloquear a troca com confirmação obrigatória; supervisor R03 exige `ponto_entrega`;
> devolvido continua contando em uso; quantidade do grupo segue como sugestão.
> Pendente apenas a validação na VPS/smoke-prod (BUG-032/033/044/048/054/076/085/091).
>
> Numeração proposta: **BUG-099 em diante** (o `bugs.md` hoje vai até BUG-098). Sugestão de IDs
> abaixo; a numeração final pode ser ajustada ao registrar.

---

## 1. Veredito por item

### 1.1 Qwen 4 Max (`qwen4-max.txt`)

| Item Qwen | Veredito | Evidência no código |
|---|---|---|
| **A — Jobs sem contexto de tenant → RLS fail-closed vira no-op** | ⚠️ **Verdadeiro, mas com alcance menor que o descrito** | `Jobs.cs`: `ExportacaoJobs.EntregarWebhook/DispararNotificacoes/RecalcularTempoUso` e `ManutencaoJobs.ExecutarDiario/LimparEntregasExpiradas/PurgarAuditoriaAsync` **não** chamam `DefinirBypass`/`DefinirEmpresa`. `TenantSessionInterceptor.cs:17,30` grava `EmpresaId=NULL, PermitirBypassTenant=0` sem tenant; `SqlSeguranca.cs:28` (`fn_TenantFilter`) então bloqueia tudo. **Porém:** (a) `ManutencaoJobs.ExecutarDiario` lê `Empresas` (tabela sem RLS de tenant) e passa o `id` explicitamente às chamadas — o recálculo/alertas internos filtram por esse `id`, então o efeito real é mais sutil: predicados explícitos + filtro global nulo podem limitar, mas não é o “0 linhas em tudo” absoluto; (b) **não** afeta exportações — `ExportacaoDadosService.cs:460-461` já faz `DefinirBypass(true)` com o comentário citado. O caso mais limpo e grave é o **webhook**: `WebhookService.ExecutarEntregaAsync` busca `WebhookEntregas` por Id sem bypass → `null` → retorna sem entregar. **Correção necessária; teste de reprodução antes.** |
| **B — `AllowedHosts` com vírgulas no compose prod** | ✅ **Verdadeiro** | `deploy/docker-compose.prod.yml:30`: `"${BASE_DOMAIN},*.${BASE_DOMAIN},localhost,127.0.0.1,web"`. O HostFiltering do ASP.NET Core separa por `;`. Com vírgulas, nenhum host casa → **400 em tudo em produção**. é o bug de maior impacto imediato junto com o A. Correção trivial (`,` → `;`). |
| **C — Reset/convite consome o token depois do reset** | ✅ **Verdadeiro** | `AccountController.cs:352-360` (RedefinirSenha) e `:399-403` (Convite): `ResetPasswordAsync` roda **antes** de `ConsumirAsync`, apesar do comentário dizer o contrário. Duas requisições concorrentes com o mesmo token passam em `ValidarAsync` e trocam a senha (last-writer-wins). Correção: consumir primeiro (atômico), depois resetar. |
| **D — 2FA do AdminRC sem rate limit** | ✅ **Verdadeiro** | `AdminController.cs:93-99`: POST `/admin/entrar/2fa` **sem** `[EnableRateLimiting("login")]` (o POST de login, linha 55, tem; o 2FA do tenant também tem). Falhas de TOTP não alimentam lockout. Correção: aplicar a policy + contador/auditoria de falha. |
| **E — Concorrência residual: `AjustarAsync` e `ExecutarRetiradaAsync` sem catch completo; locks fora de ordem** | ✅ **Verdadeiro** (residual do BUG-069) | `TransacaoService.cs:518-529`: `ExecutarRetiradaAsync` captura só `DbUpdateConcurrencyException`/`DbUpdateException`; `OperacaoBloqueadaException` (timeout de applock) e `SqlException 1205/1222` caem no `catch { rollback; throw; }` → **500**. Devolução (`:707-710`) e troca (`:854-857`) já tratam os quatro casos — falta replicar na retirada e no `AjustarAsync` (`EstoqueService`). Ordem de locks de saldo segue a ordem dos itens (troca ordena) → deadlock entre duas retiradas em ordem inversa é possível. |
| **F — Índice único de saldo exclui linhas sem CA** | ✅ **Verdadeiro (risco de integridade, hoje mitigado)** | `AppDbContext.cs:243`: `UX_SaldosEstoque_Chave` com `HasFilter("[CertificadoId] IS NOT NULL")`. No SQL Server, índice único **sem** filtro já permite no máximo 1 linha com `NULL` — o filtro só enfraquece. Hoje o applock por chave + checagem no tracker (BUG-053) protegem, mas qualquer caminho futuro sem lock duplica. Correção: migration removendo o filtro, **precedida** de script de verificação/dedup de saldos sem CA duplicados. |
| **G — Caddy sem redirect HTTP→HTTPS** | ✅ **Verdadeiro (menor gravidade)** | `deploy/Caddyfile.prod`: só existe bloco `https://` (on-demand). Sem bloco `http://` com `redir`, digitar o subdomínio sem `https://` não redireciona. Correção: bloco redirect 308 preservando `/.well-known/acme-challenge/*`. |
| **H — Snapshot de auditoria trunca JSON em 8000 → JSON inválido; retry pode duplicar logs** | ✅ **Verdadeiro (menor)** | `Interceptors.cs:156`: `json.Length > 8000 ? json[..8000] : json` — corta no meio, gerando JSON inválido. O `_pendentes.Clear()` em `Preparar` (linha 83) reduz o risco de duplicação em retry, mas o **truncamento inválido é real**. Correção: truncar com marcador válido (ex. `{"_truncado":true}`). |
| **I — EsqueciSenha engole falha de e-mail sem log** | ✅ **Verdadeiro (menor)** | `AccountController.cs:317`: `catch { }` vazio no envio do link de redefinição (resposta neutra ao usuário está certa; falta o `ILogger`). |
| **J — RecalcularTempoUso lê histórico antes do applock** | ⚠️ **Parcial/plausível** | O recálculo (BUG-081) já roda em transação com applock por empresa, mas as leituras de histórico da retirada podem ocorrer antes da aquisição do lock — janela curta em que um snapshot nasce desatualizado até o próximo recálculo. Baixo impacto; correção barata (mover leituras p/ dentro da transação, após o applock). |
| **K — `ValidarTokenDispositivoAsync` faz `ExecuteUpdate` a cada request** | ⚠️ **Plausível (performance, menor)** | Write amplification no polling do tablet. Não verificado linha a linha nesta rodada; se confirmado, throttling (>60s) resolve. |
| **L — CSP `unsafe-inline`, HSTS duplicado, `Encrypt=False`** | ⚠️ **Parcial** | `Encrypt=False` na connection string de produção é real (rede interna/Docker, mas endurecível → `Encrypt=True;TrustServerCertificate=True`). CSP com `unsafe-inline` já estava registrado como pendência no BUG-079. HSTS: o `Caddyfile.prod` define HSTS; verificar se o app também define (duplicidade/divergência) antes de tratar como bug. |

**Itens que o Qwen marcou como OK e conferem:** idempotência com índices únicos, antiforgery global, e-mail único por tenant, anti-SSRF com revalidação de DNS, guarda de path traversal, pareamento com hash/uso único/expiração. Sem falso positivo nesses pontos.

### 1.2 Sonnet (`sonnet-plano-correcao.md`)

| Item Sonnet | Veredito | Evidência no código |
|---|---|---|
| **1 — R03 trava no Ponto de Entrega** | ✅ **Verdadeiro (crítico)** | `PontoEntregaController.cs:194-198` grava em `EntregaPendenteItem` só `TamanhoAutorizado/AutorizadoPor/MotivoAutorizacao` — **sem** `SupervisorUsuarioId`/`SupervisorSenha` (nem há esses campos na entidade, `EntregaOnline.cs:88-93`). Na confirmação, `ExecutarRetiradaAsync` remonta os itens e chama `ValidarSupervisorR03Async` (`TransacaoService.cs:56-61`), que exige `SupervisorUsuarioId` + `SupervisorSenha` → **sempre falha** com “Informe o supervisor autorizador”, por qualquer método (face/senha/supervisor). Segundo efeito confirmado: `item.AutorizadoPor = supervisor.NomeExibicao…` (`:78`) é atribuído a uma **cópia** do input em `ValidarRetiradaAsync`, então o persistido é o texto do formulário, não o supervisor autenticado. **Correção:** gravar no item pendente `SupervisorUsuarioId`, nome e hora da autorização (definidos pelo servidor; exige migration); na confirmação, não pedir a senha de novo — revalidar que o supervisor segue ativo/com permissão/diferente do operador. |
| **2 — Retirada devolve 500 em disputa de lock** | ✅ **Verdadeiro** | Idêntico ao item E do Qwen: `ExecutarRetiradaAsync` (`TransacaoService.cs:518-529`) não trata `OperacaoBloqueadaException`/1205/1222; locks na ordem dos itens. Devolução/troca já tratam. |
| **3 — Troca contorna a confirmação obrigatória** | ✅ **Verdadeiro (Alto; exige decisão)** | Com `ExigirConfirmacao=true`, a retirada web é bloqueada (`TransacaoControllers.cs:185-187,202-204`; `TransacaoService.cs:218-219,358-360`), mas `RegistrarTrocaAsync` (`TransacaoService.cs:722+`) e `TrocasController` **não** verificam a opção — quem já tem um item pode receber um novo sem face/senha/supervisor. **Decisão necessária:** (a) bloquear a troca quando a confirmação for obrigatória (simples) ou (b) levar a troca ao Ponto de Entrega (completa). |
| **4 — Qualquer permissão de edição autoriza a R03** | ✅ **Verdadeiro (Alto)** | `ValidarSupervisorR03Async` (`TransacaoService.cs:67-69`): basta **qualquer** `Editar` no nível (ex.: só treinamentos). O fallback do Ponto de Entrega exige `ponto_entrega`. Correção: exigir permissão específica (`ponto_entrega` ou nova, ex. `autorizar_r03`). **Nuance do próprio Sonnet, correta:** senha errada hoje chama `AccessFailedAsync` do supervisor (linha 74) — um operador pode travar a conta do supervisor. Mas simplesmente remover a contagem abre força bruta de senha; antes, colocar rate-limit em `/retiradas` e trocas. |
| **5 — Grupos e Treinamentos ignoram restrição por setor** | ✅ **Verdadeiro (Médio)** | `OperacaoControllers.cs`: `GruposController.Detalhe` lista `ViewBag.Funcionarios` filtrando só `EmpresaId` (linha ~63); `TreinamentosController.Detalhe` idem (`ViewBag.Funcionarios`) e `Registrar` aceita qualquer funcionário da empresa sem `FuncionarioNoEscopoAsync`. Um usuário restrito a um setor vê/altera dados de outro. Correção: aplicar `SetoresPermitidos` nas listas e `FuncionarioNoEscopoAsync` nas gravações (mesmo padrão do BUG-020/067). |
| **6 — Tempo de uso desatualizado (`AgendarCalculoUso` nunca chamado)** | ✅ **Verdadeiro (Médio)** | `AgendarCalculoUso` existe em `Abstractions.cs:77` e `Jobs.cs:17,29`, mas **nenhum chamador** no código de produto (grep confirma: só interface + implementações). O recálculo roda só no job das 03:00 ou manualmente → relatório/alerta pode mostrar “vencido” um EPI reposto no mesmo dia. Correção: agendar após retirada/devolução/troca (ideal: por funcionário). Nota: a troca também não agenda o alerta de estoque baixo. |
| **7 — Filtro de empresa libera tudo sem contexto** | ⚠️ **Verdadeiro como defesa em profundidade; sem exploração atual** | `AppDbContext.cs:18`: `FiltroEmpresaId => Bypass ? null : EmpresaId` — sem contexto e sem bypass, fica `null`, e o filtro global (`:561-563`) libera todas as linhas. A RLS em si é fail-closed (BUG-086 corrigiu), mas a **camada EF** é fail-open — assimetria real. Hoje os jobs que dependem disso são justamente os do item A do Qwen. **Correção conjunta obrigatória:** `Guid.Empty` quando não há empresa nem bypass + ligar bypass explicitamente nos jobs (commit separado, rodando todos os testes + job diário). |
| **Regra a confirmar — qtd do grupo é só sugestão, sem limite** | ℹ️ **Decisão de produto** | Já registrado no `bugs.md` como “NÃO-bug” (UI diz “Sugerido”). Se quiser limite/alerta, é feature nova — não entra como correção. |
| **Regra a confirmar — EPI devolvido continua contando como em uso** | ℹ️ **Decisão de negócio** | O snapshot usa a última entrega (R02 incl. trocas, BUG-055) sem descontar devoluções. Pode ser intencional (vencimento = última entrega) ou não. Confirmar a regra antes de mexer. |
| **Repositório público / senha de dev no repo** | ℹ️ **Operacional** | Medida fora do código: tornar o repo privado e garantir que a senha de dev do SQL Server nunca vá p/ produção (o `.env.example` já foi esvaziado no BUG-033 — conferir o que restou). |

### 1.3 O que **não** é bug (falsos positivos / já coberto)

- Plano do Qwen sugere registrar como “BUG-093…104” — **a numeração 093–098 já existe** (verificação computer use, 19/12). Usar **099+**.
- O “0 linhas em tudo” do item A é exagerado p/ `ExecutarDiario` (ver 1.1-A) — o webhook é o caso certo; os demais precisam do teste de reprodução p/ dimensionar.
- Itens já corrigidos nas Ondas 1–4 (BUG-048..092) e validados em 19/12 — **não** reabrir sem evidência nova: R07 por CA, produto inativo/CA vencido, idempotência de devolução/troca, RLS fail-closed, anti-SSRF, CSV injection, XSS, CNPJ alfanumérico etc.
- `AgendarCalculoUso` “não chamado” (Sonnet #6) é verdadeiro, mas o recálculo manual/diário funciona — é defasagem de até 1 dia, não quebra.

---

## 2. Plano de correção por fases (checklist)

> Ordem pensada por risco: primeiro o que quebra produção / trava fluxo (AllowedHosts, jobs,
> R03 no Ponto de Entrega), depois segurança, depois integridade/concorrência, por último
> performance/observabilidade. Cada fase termina com o gate do projeto (build Release →
> unitários → integração → `has-pending-model-changes` → E2E → `docker compose config` →
> atualizar `bugs.md`/`CHECKLIST.md`).

### Fase 0 — Preparação (sem mudança de comportamento)

- [ ] Tornar o repositório privado (Sonnet, operacional).
- [ ] Confirmar baseline verde: build Release + unitários + integração no commit atual.
- [ ] Registrar os itens confirmados no `bugs.md` como BUG-099+ (ABERTO), com este veredito.
- [ ]⚠️ **Decisões pendentes (bloqueiam a Fase 2/3):**
  - [ ] Troca com `ExigirConfirmacao=true`: bloquear (simples) ou levar ao Ponto de Entrega?
  - [ ] Permissão do supervisor R03: `ponto_entrega` ou permissão nova (`autorizar_r03`)?
  - [ ] EPI devolvido conta como em uso no vencimento? (manter × descontar)
  - [ ] Qtd do grupo: manter como sugestão ou virar limite/alerta?

### Fase 1 — Bloqueadores de produção e de fluxo

- [ ] **BUG-099 (Qwen B) — AllowedHosts:** `,` → `;` em `deploy/docker-compose.prod.yml:30`. Trivial.
- [ ] **BUG-100 (Qwen A + Sonnet #7, juntos) — Contexto de tenant nos jobs:**
  - [ ] Teste de reprodução (`JobsTenantTests.cs`): instanciar jobs em escopo novo sem bypass pré-setado; deve falhar antes da correção (webhook: entrega fica `Pendente`).
  - [ ] `DefinirEmpresa(empresaId)` nos jobs por empresa (menor privilégio que bypass): `EntregarWebhook` (buscar empresa pela entrega → definir → executar), `DispararNotificacoes`, `RecalcularTempoUso`.
  - [ ] `DefinirBypass(true)` só nos cross-empresa: `LimparEntregasExpiradas`, `PurgarAuditoriaAsync`, loop do `ExecutarDiario` (por empresa, definir empresa ou bypass controlado).
  - [ ] `FiltroEmpresaId` fail-closed: sem empresa e sem bypass → `Guid.Empty` (nunca `null` liberando tudo) — **no mesmo PR/commit**, porque os jobs passam a depender do bypass explícito.
  - [ ] E2E `regressao-webhooks.mjs` estendido: entrega real com sucesso (destino de teste que passe pelo anti-SSRF) assertando `Status=Enviado` + assinatura `t=…,v1=…`.
- [ ] **BUG-101 (Sonnet #1) — R03 no Ponto de Entrega:**
  - [ ] Teste que prepara entrega com R03 e confirma → deve falhar hoje (“Informe o supervisor autorizador”).
  - [ ] Migration: `SupervisorUsuarioId` (Guid?), `SupervisorNome`, `AutorizadoEmUtc` em `EntregaPendenteItem`, preenchidos pelo servidor na preparação.
  - [ ] `AutorizadoPor` gravado = nome do supervisor **autenticado** (não o texto do formulário).
  - [ ] Na confirmação: não revalidar senha; revalidar supervisor ativo + permissão + ≠ operador.
- [ ] **BUG-102 (Sonnet #2 / Qwen E, parcial) — Retirada sem catch de concorrência:**
  - [ ] Adicionar `catch (OperacaoBloqueadaException)` + `catch (SqlException 1205/1222)` (+ `ChangeTracker.Clear()`) em `ExecutarRetiradaAsync`, espelhando devolução/troca e logando.
  - [ ] Ordenar os locks de saldo da retirada (determinístico, como na troca) antes das baixas.
  - [ ] Teste: duas retiradas concorrentes com itens em ordem inversa → nenhuma vira 500.

### Fase 2 — Segurança

- [ ] **BUG-103 (Qwen C) — Consumir token antes do reset:** inverter a ordem em `RedefinirSenha` e `Convite` (`ConsumirAsync` → `ResetPasswordAsync`); teste de concorrência com o mesmo token (só 1 reset vence).
- [ ] **BUG-104 (Qwen D) — 2FA AdminRC sem freio:** `[EnableRateLimiting("login")]` no POST `/admin/entrar/2fa` + contador de falhas por usuário + auditoria de falha; teste de rajada → 429 (`TwoFactorAuthenticatorSignInAsync` já conta p/ lockout Identity? verificar e complementar).
- [ ] **BUG-105 (Sonnet #4) — Permissão específica p/ supervisor R03:** exigir a permissão decidida na Fase 0 (substituir “qualquer `Editar`” em `ValidarSupervisorR03Async`); **antes** de remover o `AccessFailedAsync`, adicionar rate-limit em `/retiradas` e trocas p/ não abrir força bruta de senha do supervisor.
- [ ] **BUG-106 (Sonnet #3) — Troca × confirmação obrigatória:** implementar a decisão da Fase 0, com teste (troca com `ExigirConfirmacao=true` deve ser barrada ou ir ao Ponto de Entrega).
- [ ] **BUG-107 (Qwen I) — EsqueciSenha:** logar a falha de e-mail (`ILogger`), mantendo a resposta neutra anti-enumeração.
- [ ] (endurecimento, Qwen 6.4) Forçar `DeveTrocarSenha`/`Requer2FA` também no host admin — avaliar junto à Fase 2.

### Fase 3 — Integridade, setor e consistência

- [ ] **BUG-108 (Qwen F) — Índice único sem filtro:** script de verificação/dedup de `SaldosEstoque` sem CA duplicados → migration removendo o filtro de `UX_SaldosEstoque_Chave` (rollback = recriar com filtro).
- [ ] **BUG-109 (Qwen E, resto) — `AjustarAsync`:** mesmos `catch` de `DbUpdateException`/1205/1222 + `ChangeTracker.Clear()`; `EstoqueControllers.Executar` sem 500 em deadlock/timeout.
- [ ] **BUG-110 (Sonnet #5) — Setor em Grupos/Treinamentos:** `SetoresPermitidos` em `ViewBag.Funcionarios` (Grupos.Detalhe, Treinamentos.Detalhe) e `FuncionarioNoEscopoAsync` em `TreinamentosController.Registrar` (+ qualquer gravação por funcionário nesses controllers); teste com usuário restrito a um setor.
- [ ] **BUG-111 (Sonnet #6) — Tempo de uso atualizado:** chamar `AgendarCalculoUso(empresaId)` após retirada/devolução/troca (ideal: recálculo só do funcionário afetado); troca também agenda alerta de estoque baixo.
- [ ] **BUG-112 (Qwen J) — Recálculo dentro da transação:** mover as leituras do histórico p/ depois do applock em `RecalcularTempoUsoAsync`.
- [ ] **BUG-113 (Qwen H) — Auditoria truncada:** snapshot com marcador válido em vez de corte seco de 8000 chars; garantir limpeza de `AuditLog` anexados em retry falho.

### Fase 4 — Performance, deploy e observabilidade

- [ ] **BUG-114 (Qwen G) — Caddy:** bloco `http://` com redirect 308 p/ HTTPS preservando `/.well-known/acme-challenge/*`; remover HSTS duplicado se o app também emitir (manter um só, valores alinhados).
- [ ] **BUG-115 (Qwen K) — Throttling do `UltimoAcessoEmUtc`** do dispositivo (>60s) — confirmar o ponto antes.
- [ ] **BUG-116 (Qwen L, resto) — Endurecimento:** `Encrypt=True;TrustServerCertificate=True` nas connection strings de produção (validar na VPS); CSP sem `unsafe-inline` quando viável (depende de mover scripts inline — pode virar item separado).
- [ ] **Observabilidade de jobs:** log/métrica “job executou e afetou N linhas” + alerta se 0 por X dias (teria detectado o BUG-100 sozinho).
- [ ] **Smoke de produção no CI:** subir o compose prod e `curl -H "Host: empresa-a.$BASE_DOMAIN"` esperando ≠ 400 (teria detectado o BUG-099).
- [ ] **Validação na VPS:** fechar os itens “VPS pendente” do `bugs.md` (BUG-032/033/044/048/054/076/085/091) e testar restauração de backup.

---

## 3. Resumo executivo

- **Verdadeiros e corrigir:** AllowedHosts (Qwen B), jobs sem tenant + filtro fail-open (Qwen A + Sonnet #7, escopo ajustado), token consumido depois do reset (Qwen C), 2FA AdminRC sem rate-limit (Qwen D), concorrência residual na retirada/ajuste (Qwen E = Sonnet #2), índice de saldo sem CA (Qwen F), R03 travada no Ponto de Entrega (Sonnet #1), troca sem confirmação (Sonnet #3, decisão), permissão fraca do supervisor R03 (Sonnet #4), setor em Grupos/Treinamentos (Sonnet #5), `AgendarCalculoUso` nunca chamado (Sonnet #6), e os menores do Qwen (G–L, com J/K/L parciais).
- **Não são bugs:** os “OK” do Qwen (conferidos), a numeração 093–104 sugerida (já ocupada), o “0 linhas em tudo” do `ExecutarDiario` (exagerado), qtd do grupo como sugestão e EPI devolvido em uso (decisões, não defeitos).
- **Bloqueadores de produção:** BUG-099 (AllowedHosts) e BUG-100 (webhook/jobs) quebram o deploy/uso real; BUG-101 trava qualquer entrega R03 no Ponto de Entrega. Recomendo não publicar antes de fechar a Fase 1.
- **Nenhum código foi alterado.** Este plano segue o padrão já usado nas rodadas anteriores (registro → validação → correção por ondas → reteste), aguardando autorização para implementar, fase a fase.
