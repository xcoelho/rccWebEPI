# bugs.md — Registro de bugs e correções (newWebEpi)

> Finalidade: documentar **todos** os bugs encontrados durante a execução/validação do sistema, com data/hora (America/Sao_Paulo), descrição, causa raiz, correção implementada e reteste — para avaliar no futuro se cada bug foi realmente resolvido.
> Regra: um bug só é marcado **RESOLVIDO** após reteste automatizado/manual que comprove a correção. Bugs históricos (sessões anteriores) estão resumidos na seção "Histórico" com a data em que foram corrigidos.
> Última atualização: 2026-12-18 (rodada de análise estática `docs/web IA`)

## Como usar / legenda

- **Severidade:** Crítica (perda de dados/segurança), Alta (fluxo principal quebrado), Média (fluxo secundário ou workaround), Baixa (cosmético/qualidade).
- **Status:** ABERTO → EM CORREÇÃO → CORRIGIDO (aguarda reteste) → RESOLVIDO (reteste PASS) · ou NÃO REPRODUZIDO / ACEITO (risco aceito documentado).
- Cada entrada registra: ID, título, data/hora da descoberta, etapa/CT afetado, passos para reproduzir, comportamento esperado × obtido, causa raiz, arquivo(s) corrigido(s), correção aplicada, data/hora da correção, reteste (comando/resultado) e evidência (log/print/RELATORIO).

## Resumo

| ID | Título | Severidade | Status | Descoberto em | Corrigido em | Reteste |
|---|---|---|---|---|---|---|
| BUG-001 | `System.Text.Json 11.0.0` vulnerável (NU1903) | Alta | RESOLVIDO | 2026-12-17 | 2026-12-17 | `dotnet list package --vulnerable` = 0 |
| BUG-002 | URL `Urls` no `appsettings.Development.json` prendia app em `localhost:5080` no container | Alta | RESOLVIDO | 2026-12-17 (histórico) | 2026-12-17 | stack dev no Docker `/health/ready` 200 |
| BUG-003 | Seed sem `CertificadoId` em saldos/movimentações/transações | Média | RESOLVIDO | 2026-12-17 (histórico) | 2026-12-17 | fluxos HTTP/PDF PASS com certificados |
| BUG-004 | `AuditSaveChangesInterceptor` — ordem de checagem (`ApiChave.ExcluidoEmUtc`) | Alta | RESOLVIDO | 2026-12-17 (histórico) | 2026-12-17 | auditoria/integração PASS |
| BUG-005 | QuestPDF: fonte "Arial" indisponível quebrava geração | Alta | RESOLVIDO | 2026-12-17 (histórico) | 2026-12-17 | PDF individual/integração PASS |
| BUG-006 | `AppDbContext`: navegações `Produto.Tamanhos/Certificados` geravam FK sombra | Média | RESOLVIDO | 2026-12-17 (histórico) | 2026-12-17 | `has-pending-model-changes` = No changes |
| BUG-007 | Teste de concorrência de estoque não idempotente (motivo fixo) | Média | RESOLVIDO | 2026-12-17 | 2026-12-17 | integração 11/11 em 2 execuções seguidas |
| BUG-008 | `gate.sh` executava Playwright sem stack dev no ar (falso FAIL) | Média | RESOLVIDO | 2026-12-17 | 2026-12-17 | gate Etapa 13 PASS completo |
| BUG-009 | Playwright CT-01: lockout de login entre projetos contaminava testes seguintes | Baixa | RESOLVIDO | 2026-12-17 | 2026-12-17 | Playwright 15/15 PASS |
| BUG-010 | `abrir-sistema.cmd`: `timeout /t 3` travava execução automatizada | Baixa | RESOLVIDO | 2026-12-17 | 2026-12-17 | launcher `--check` e abertura OK |
| BUG-011 | Instância local em execução trava `bin/Debug` e quebra `dotnet ef`/`dotnet build` (MSB3027/MSB3021) | Baixa | RESOLVIDO (procedimento) | 2026-12-17 ~03:12 | 2026-12-17 03:14 | `has-pending-model-changes` = No changes com app parada |
| BUG-012 | Baterias HTTP consecutivas disparam rate-limit de login (429) e lockout (5/15 min) | Baixa | RESOLVIDO (procedimento) | 2026-12-17 ~03:20 | 2026-12-17 03:21 | login empresa-b 302 após reset + janela; bateria 34/34 |
| BUG-013 | Asserts frágeis na bateria CT complementar (rota de detalhe inexistente; rota POST de CSRF inexistente) | Baixa | RESOLVIDO | 2026-12-17 ~03:20 | 2026-12-17 03:21 | bateria complementar 34/34 PASS |
| BUG-014 | Launcher `abrir-sistema.cmd` trava sob automação não-interativa na 2ª abertura (`start` interativo) | Baixa | ABERTO (monitorar) | 2026-12-17 ~03:14–03:19 | — | abertura manual OK; automação via PowerShell travou (timeout 300s) |
| BUG-015 | Redirect pós-salvamento em Produtos (e Armazéns/Grupos/Treinamentos/Máquinas) apontava p/ `/{recurso}/{id}` = **404** | Alta | RESOLVIDO | 2026-12-17 ~03:45 | 2026-12-17 ~03:52 | `bug015-produto-imagem.mjs` 0 falhas (imagem salva + redirect 200) |
| BUG-016 | Sidebar marcava **todos** os itens de Relatórios/Fichas como selecionados | Média | RESOLVIDO | 2026-12-17 ~03:58 | 2026-12-17 ~04:13 | `bug016-sidebar-active.mjs` 0 falhas (1 active/grupo) |
| BUG-017 | (Melhoria UX) Miniaturas da lista de Produtos pequenas demais p/ identificar o EPI | Baixa | RESOLVIDO | 2026-12-17 ~09:52 | 2026-12-17 ~09:58 | medição 68×68px + print `tests/evidence/etapa-05/` |
| BUG-018 | Login/logout/2FA do AdminRC retornavam **500** (`FK_AuditLogs_Empresas_EmpresaId` com `EmpresaId = Guid.Empty`) | Crítica | RESOLVIDO | 2026-12-17 (varredura) | 2026-12-17 | migration `DropAuditLogsEmpresaFk`; `regressao-varredura.mjs` A1 PASS; auditoria AdminRC gravada |
| BUG-019 | Redirects pós-salvar/excluir de Funcionários para `/funcionarios/{id}` inexistente = **404** | Alta | RESOLVIDO | 2026-12-17 (varredura) | 2026-12-17 | `regressao-varredura.mjs` A2 PASS (redirects → `/funcionarios/editar/{id}` 200) |
| BUG-020 | Restrição por setor não aplicada em detalhes/transações/fichas; nível sem setores liberava tudo | Alta | RESOLVIDO | 2026-12-17 (varredura) | 2026-12-17 | `regressao-varredura.mjs` A3 PASS (supervisora: Carlos 403; POST 403; fichas filtradas) |
| BUG-021 | Elegibilidade de devolução/troca não descontava itens já trocados | Alta | RESOLVIDO | 2026-12-17 (varredura) | 2026-12-17 | `regressao-varredura.mjs` A4 PASS (Botina 41 não elegível; POST rejeitado R07) |
| BUG-022 | Troca web perdia certificado do item devolvido (saldo duplicado `CertificadoId NULL`) | Alta | RESOLVIDO | 2026-12-17 (varredura) | 2026-12-17 | verificação manual/banco: `CertificadoDevolvidoId` preenchido e saldo certificado atualizado |
| BUG-023 | Excluir funcionário com ficha emitida fazia a ficha sumir da listagem/verificação pública | Alta | RESOLVIDO | 2026-12-17 (varredura) | 2026-12-17 | exclusão bloqueada; verificação pública e listagem OK após soft-delete do funcionário |
| BUG-024 | Campos `bool` duplicados: modal de usuário não gerava convite; alerta nascia inativo | Média | RESOLVIDO | 2026-12-17 (varredura) | 2026-12-17 | `regressao-varredura.mjs` A7/A8 PASS |
| BUG-025 | Exportações ignoravam filtros (ação/texto/setor/origem/máquina/produto novo) | Média | RESOLVIDO | 2026-12-17 (varredura) | 2026-12-17 | `regressao-varredura.mjs` A9 PASS (6 casos) |
| BUG-026 | Limite R05 de 10 bloqueados não aplicado; switch global de bloqueio de tamanho (R03) inerte | Média | RESOLVIDO | 2026-12-17 (varredura) | 2026-12-17 | `regressao-varredura.mjs` A10 PASS + unitários `BloqueiaTamanhoDiferente` PASS |
| BUG-027 | Webhooks: assinatura/cabeçalho/payload divergentes, retry desligado, eventos sem emissor, segredo em texto puro | Média | RESOLVIDO | 2026-12-17 (varredura) | 2026-12-17 | `regressao-webhooks.mjs` 13/13 PASS (HMAC, 3 eventos, retry) |
| BUG-028 | Treinamentos: tamanho do vídeo exibia `.ToString("0.0")` literal | Baixa | RESOLVIDO | 2026-12-17 (varredura) | 2026-12-17 | `regressao-varredura.mjs` A13 PASS |
| BUG-029 | Ficha PDF ignorava página Letter/margens do editor e usava UTC; Teste PDF deixava arquivo órfão | Baixa | RESOLVIDO | 2026-12-17 (varredura) | 2026-12-17 | integração `FichaPdfGeneratorTests` 2/2 PASS |
| BUG-030 | `/api/docs` acessível anonimamente também no host de tenant | Baixa | RESOLVIDO | 2026-12-17 (varredura) | 2026-12-17 | `regressao-varredura.mjs` A15 PASS (302 sem login; 200 autenticado/AdminRC) |
| BUG-031 | Ajustes menores: R02×R05, rate-limit global (não tenant+IP), recálculo sem PodeEditar, coluna 2FA enganosa | Baixa | RESOLVIDO | 2026-12-17 (varredura) | 2026-12-17 | build + unitários 87/87; `Program.cs` partition; recálculo exige `PodeEditar("relatorios")` |
| BUG-032 | face-engine placeholder em Production aprovava qualquer rosto e não era barrado no boot | Crítica | CORRIGIDO (validação VPS pendente) | 2026-12-18 (análise web IA) | 2026-12-18 | unitários `FaceEngineCircuitBreakerTests` 10/10; build Release; VPS pendente |
| BUG-033 | Seed com senha fixa e segredos previsíveis no `.env.example` podiam ir para produção | Alta | CORRIGIDO (bootstrap VPS pendente) | 2026-12-18 (análise web IA) | 2026-12-18 | seed dev + integração 32/32; CI dev com `SEED_ENABLED=true`; bootstrap prod documentado |
| BUG-034 | Tempo de Uso cortava retiradas > 6 meses e escondia EPIs de vida longa (divergia da R02) | Alta | RESOLVIDO | 2026-12-18 (análise web IA) | 2026-12-18 | integração `TempoUso_inclui_retirada_com_mais_de_6_meses_e_marca_vencido` PASS |
| BUG-035 | Troca não aplicava situação/R01/R05/R03/R06 no item novo | Alta | RESOLVIDO | 2026-12-18 (análise web IA) | 2026-12-18 | integração `Troca_rejeita_funcionario_inativo` PASS (validação compartilhada com retirada) |
| BUG-036 | R07 com `RetiradaItemId` dava saldo 0 quando outra retirada do mesmo produto/tamanho já tinha sido devolvida | Alta | RESOLVIDO | 2026-12-18 (análise web IA) | 2026-12-18 | integração `R07_agregado_por_produto_tamanho_e_idempotencia_de_retirada` PASS |
| BUG-037 | Concorrência em R07/EstoqueMotor e retirada web sem idempotência (duplo envio) | Alta | RESOLVIDO | 2026-12-18 (análise web IA) | 2026-12-18 | `sp_getapplock` por funcionário/saldo; integração 32/32 (incl. concorrência e chave de idempotência) |
| BUG-038 | Fallback de confirmação sem rate limit/limite de tentativas, supervisor sem lockout e podia ser o operador | Alta | CORRIGIDO | 2026-12-18 (análise web IA) | 2026-12-18 | build + integração 32/32; não há teste dedicado para os 3 cenários novos |
| BUG-039 | Permissões presas ao claim `nivel_id` do cookie; troca de nível não valia sem relogin | Média | RESOLVIDO | 2026-12-18 (análise web IA) | 2026-12-18 | integração `Permissoes_leem_nivel_atual_no_banco_e_nao_o_claim_do_cookie` PASS |
| BUG-040 | Auditoria: 1 AuditLog por chamada da API, gravação em 2º SaveChanges pós-commit e sem retenção | Média | RESOLVIDO | 2026-12-18 (análise web IA) | 2026-12-18 | `ExecuteUpdate` em `UltimoUsoEmUtc`; auditoria no mesmo SaveChanges; integração 32/32; retenção config default 0 |
| BUG-041 | Falhas silenciosas: `MigrarNoStartup` engolia erro, job recorrente só logava warning, `DbUpdateException` sem log; cron diário em UTC | Média | CORRIGIDO | 2026-12-18 (análise web IA) | 2026-12-18 | build Release 0 erros; hosted service com retry e fuso America/Sao_Paulo; logger no `TransacaoService` |
| BUG-042 | JS/CSS velhos após deploy; service worker cache-first com nome fixo e escopo `/` | Média | RESOLVIDO | 2026-12-18 (análise web IA) | 2026-12-18 | `pwa-camera-unit.mjs` 26/26 PASS; `asp-append-version`; `sw.js?v=` + SWR; escopo `/entrega` |
| BUG-043 | Slug: regex aceitava 1/rejeitava 2; `admin`/`www` não reservados; view divergente | Baixa | RESOLVIDO | 2026-12-18 (análise web IA) | 2026-12-18 | unitários `SlugValido`/`SlugReservado` PASS (146 unitários) |
| BUG-044 | Deploy: Healthcheck/AllowedHosts interno, Caddy wildcard sem DNS-01/plugin, XFF confiando em qualquer proxy, X-Frame-Options divergente | Alta | CORRIGIDO (validação VPS pendente) | 2026-12-18 (análise web IA) | 2026-12-18 | `docker compose config` prod/dev OK; Caddy on-demand + `/internal/caddy/ask`; `ForwardedHeaders:KnownNetworks`; compose/scripts/doc atualizados |
| BUG-045 | Verificação pública de ficha sem rate limit e com código de 40 bits | Baixa | CORRIGIDO | 2026-12-18 (análise web IA) | 2026-12-18 | policy `publica` 30/min; código 16 hex (64 bits); build/testes |
| BUG-046 | API v1: IP IPv4 mapeado em IPv6, `retiradas` sem nome do tamanho; exportações expunham `ex.Message` e exports sem usuário | Baixa | RESOLVIDO (unit/integração) | 2026-12-18 (análise web IA) | 2026-12-18 | `IpRulesTests` PASS; build/integração 32/32; filtro owner-only nas exportações |
| BUG-047 | Login enumerava conta inativa; `.dockerignore` não excluía `App_Data` aninhado; `$null`/zip no contexto | Baixa | CORRIGIDO | 2026-12-18 (análise web IA) | 2026-12-18 | login com mensagem genérica; `.dockerignore` com `**/App_Data`/`**/storage`; `$null` removido |

---

## Detalhamento

### BUG-001 — `System.Text.Json 11.0.0` vulnerável (NU1903) — RESOLVIDO
- **Descoberto em:** 2026-12-17 (retomada Etapa 13) · **Severidade:** Alta
- **Sintoma:** `dotnet list package --vulnerable` reportava `NuGet.Packaging`/transitivo `System.Text.Json 11.0.0` com GHSA-jhxf-6qff-p2jg e GHSA-mr7c-36pq-2g89 (NU1903).
- **Causa raiz:** pacote transitivo do framework na versão 11.0.0 (vulnerável); correção disponível em 11.0.1.
- **Correção:** `PackageReference` direto `System.Text.Json 11.0.1` em `NewWebEpi.Web.csproj` e `NewWebEpi.Infrastructure.csproj` (override transitivo).
- **Reteste:** `dotnet list package --vulnerable --include-transitive` = **0 vulnerabilidades**; gate Etapa 13 PASS. Evidência: `tests/evidence/etapa-13/vulnerable.log`.

### BUG-002 — `Urls` em `appsettings.Development.json` quebrava container — RESOLVIDO
- **Descoberto em:** 2026-12-17 (histórico, antes da retomada) · **Severidade:** Alta
- **Sintoma:** dentro do container a app escutava só em `localhost:5080`, inacessível pelo mapeamento/Caddy.
- **Causa raiz:** `Urls` no `appsettings.Development.json` vencia `ASPNETCORE_URLS` do compose.
- **Correção:** removido `Urls` do `appsettings.Development.json`; porta local 5080 preservada em `Properties/launchSettings.json` (`dotnet run`).
- **Reteste:** stack dev no Docker sobe saudável (`/health/ready` 200); smoke + fluxos HTTP 0 falhas no container.

### BUG-003 — Seed sem `CertificadoId` — RESOLVIDO
- **Descoberto em:** 2026-12-17 (histórico) · **Severidade:** Média
- **Sintoma:** saldos/movimentações/retiradas/devoluções/trocas do seed sem certificado vinculado; fluxos de estoque/PDF inconsistentes.
- **Correção:** seed grava `CertificadoId` em saldos, movimentações, retiradas, devoluções, trocas e empresa B.
- **Reteste:** fluxos HTTP (retirada/devolução/troca/movimentação) PASS; integração de estoque/PDF PASS.

### BUG-004 — `AuditSaveChangesInterceptor`: erro `ApiChave.ExcluidoEmUtc não encontrado` — RESOLVIDO
- **Descoberto em:** 2026-12-17 (histórico) · **Severidade:** Alta
- **Sintoma:** falha ao salvar auditoria por checagem de propriedade em entidade sem soft delete.
- **Causa raiz:** ordem/condição da checagem no interceptor assumia `ExcluidoEmUtc` em todas as entidades auditadas.
- **Correção:** ordem de checagem corrigida no `AuditSaveChangesInterceptor`.
- **Reteste:** auditoria operacional PASS (smoke/fluxos + integração de imutabilidade).

### BUG-005 — QuestPDF: fonte "Arial" indisponível — RESOLVIDO
- **Descoberto em:** 2026-12-17 (histórico) · **Severidade:** Alta
- **Sintoma:** geração de PDF da ficha falhava quando a fonte configurada ("Arial") não existia no SO/container.
- **Correção:** `FontRegistry` com fontes do sistema + fallback "Lato".
- **Reteste:** PDF individual, teste de integração do PDF e emissão/visualização pública PASS (inclusive no Linux do container).

### BUG-006 — Navegações `Produto.Tamanhos/Certificados` com FK sombra — RESOLVIDO
- **Descoberto em:** 2026-12-17 (histórico) · **Severidade:** Média
- **Sintoma:** modelo EF gerava FK sombra/duplicada nas navegações de `Produto`.
- **Correção:** navegações corrigidas no `AppDbContext` (mapeamento explícito).
- **Reteste:** `dotnet ef migrations has-pending-model-changes` = "No changes"; integração guarda de modelo×RLS PASS.

### BUG-007 — Teste de concorrência de estoque não idempotente — RESOLVIDO
- **Descoberto em:** 2026-12-17 (gate Etapa 13, 2ª execução) · **Severidade:** Média
- **Sintoma:** na reexecução da suíte de integração, o teste de concorrência encontrava 2 movimentações com o mesmo motivo fixo e falhava.
- **Causa raiz:** identificação da movimentação pelo `Motivo` constante; banco de teste reutilizado entre execuções.
- **Correção:** sufixo único por execução no motivo (`Guid` curto) em `EstoqueConcorrenciaTests`.
- **Reteste:** banco de testes recriado do zero + gate completo PASS; reexecução idempotente.

### BUG-008 — `gate.sh` executava Playwright sem stack dev (falso FAIL) — RESOLVIDO
- **Descoberto em:** 2026-12-17 (gate Etapa 13) · **Severidade:** Média
- **Sintoma:** gate marcava E2E como FAIL quando a stack dev estava fora do ar, mascarando o resultado real.
- **Correção:** `gate.sh` detecta stack dev fora e **pula** o Playwright com registro explícito (SKIP ≠ FAIL), em vez de executar contra porta morta.
- **Reteste:** gate com stack dev no ar = PASS completo (build, unitários, integração, vulneráveis, smoke, E2E).

### BUG-009 — Playwright Etapa 1: lockout contaminava projetos seguintes — RESOLVIDO
- **Descoberto em:** 2026-12-17 (E2E Etapa 1) · **Severidade:** Baixa (teste)
- **Sintoma:** CT-01-05 (senha errada repetida) disparava o lockout de 5 falhas/15 min e o CT-01-04 (login válido) falhava em seguida nos outros projetos/viewports.
- **Causa raiz:** estado de lockout persistido no banco entre testes do mesmo usuário.
- **Correção:** teardown do spec reseta `AccessFailedCount`/`LockoutEnd` via banco (`SET QUOTED_IDENTIFIER ON`) antes de cada projeto; helper ajustado.
- **Reteste:** Playwright **15/15 PASS** nos 3 viewports (1440×900, 1366×768, 390×844).

### BUG-010 — `abrir-sistema.cmd`: `timeout /t 3` travava automação — RESOLVIDO
- **Descoberto em:** 2026-12-17 · **Severidade:** Baixa
- **Sintoma:** o launcher travava ao final quando executado sem TTY interativo (`timeout` aguardando stdin).
- **Correção:** removido o `timeout /t 3` do `abrir-sistema.cmd` (commit `1211bfe`).
- **Reteste:** `--check` OK; abertura completa OK; reexecução detecta "já rodando" e abre o navegador; `/health/ready` = `ready`.

### BUG-011 — Instância local trava `bin/Debug` e quebra EF/build — RESOLVIDO (procedimento)
- **Descoberto em:** 2026-12-17 ~03:12 (America/Sao_Paulo) · **Severidade:** Baixa (operacional/DX) · **Etapa afetada:** 13 (CT-13/validação EF)
- **Sintoma:** `dotnet ef migrations has-pending-model-changes` e `dotnet build` (Debug) falhavam com `MSB3027/MSB3021: O arquivo é bloqueado por "NewWebEpi.Web (16552)"` ao copiar DLLs para `src/NewWebEpi.Web/bin/Debug/net10.0/`.
- **Causa raiz:** a aplicação local (`dotnet run`, PID 16552/19696) mantém as DLLs de Debug abertas; o EF Tools recompila o projeto Web em Debug e não consegue sobrescrever os binários em uso. Não é defeito do produto — é comportamento esperado do Windows com processo em execução (já registrado como "Ponto de atenção" no CHECKLIST).
- **Correção/procedimento:** parar a instância local (PIDs da `dotnet run`) antes de `dotnet ef`/`dotnet build` Debug; religar pelo `abrir-sistema.cmd` ao final. Build Release não é afetado (outra pasta `bin`).
- **Reteste:** 2026-12-17 03:14 — com a app parada, `dotnet ef migrations has-pending-model-changes` = **"No changes have been made to the model since the last migration."** (exit 0). App religada em seguida e `/health/ready` = `ready`.

### BUG-012 — Baterias consecutivas disparam rate-limit 429 + lockout — RESOLVIDO (procedimento)
- **Descoberto em:** 2026-12-17 ~03:20 · **Severidade:** Baixa (teste) · **Etapas:** 1, 2 (login)
- **Sintoma:** na 1ª execução da bateria complementar CT-02..CT-12, o login da empresa-b retornou **429** (rate-limit de login por tenant+IP devido ao acumulado das baterias smoke+fluxos+Playwright anteriores); sem sessão, os asserts de isolamento falharam em cascata (302 para `/entrar`).
- **Causa raiz:** proteção antiforça-bruta funcionando como projetado — rate-limit de login + lockout Identity (5 falhas/15 min). O acumulado de logins das baterias anteriores estourou a janela.
- **Correção/procedimento:** reset de `AccessFailedCount`/`LockoutEnd` no banco `NewWebEpi` (`SET QUOTED_IDENTIFIER ON; UPDATE AspNetUsers SET AccessFailedCount=0, LockoutEnd=NULL`) + aguardar a janela do rate-limit (~65 s) antes de reexecutar. Em automação, espaçar baterias com login ou resetar o lockout entre elas (mesmo padrão do BUG-009 no Playwright).
- **Reteste:** 2026-12-17 03:21 — login empresa-b = 302; bateria complementar completa = **34/34 PASS** (incl. CT-02-04 cross-tenant 404/403 e lista isolada).

### BUG-013 — Asserts frágeis na bateria CT complementar (rotas inexistentes) — RESOLVIDO
- **Descoberto em:** 2026-12-17 ~03:20 · **Severidade:** Baixa (teste) · **Etapas:** 7, 12
- **Sintoma:** 2 falhas na 1ª execução da bateria complementar: (a) `CT-07 detalhe do funcionário` — GET `/funcionarios/{id}` retornou não-200 (não existe rota dedicada de detalhe; o detalhe é drawer na listagem); (b) `CT-12 POST sem antiforgery` — POST `/setores/novo` sem token retornou **404**, não 400 (rota POST inexistente nesse path).
- **Causa raiz:** asserts da bateria escritos sem confirmar as rotas reais da aplicação.
- **Correção:** (a) validar via `/funcionarios/editar/{id}` (200) em vez do detalhe; (b) CSRF testado em rota POST real `/movimentacoes/executar` sem token → **400** esperado. Arquivo: `tests/e2e/ct-complementar.mjs`.
- **Reteste:** 2026-12-17 03:21 — bateria complementar = **34/34 PASS**.

### BUG-014 — Launcher trava sob automação não-interativa (2ª abertura) — ABERTO (monitorar)
- **Descoberto em:** 2026-12-17 ~03:14–03:19 · **Severidade:** Baixa · **Arquivo:** `abrir-sistema.cmd`
- **Sintoma:** ao religar a app após parar para o EF, `cmd /c ".\abrir-sistema.cmd"` sob PowerShell não-interativo travou até o timeout de 300 s, embora a aplicação tenha subido e respondido (`/health/ready` = `ready`); ficaram processos `cmd /k dotnet run` órfãos (PIDs 4232 antigo + 12144 novo).
- **Causa raiz (provável):** sem TTY interativo, o `start` de novas janelas e o encadeamento do cmd aguardam/blockam de forma diferente do duplo-clique manual; a 1ª abertura (sessão anterior) concluiu normalmente. App em si saudável — o travamento é do processo orquestrador, não do sistema.
- **Correção:** nenhuma alteração de código nesta rodada (uso manual via duplo-clique funciona). Mitigação: para automação, subir com `dotnet run` direto em background em vez do `.cmd`; o `.cmd` permanece para uso manual. Reavaliar se automatizar de fato (ex.: `start /min` + redirecionamento).
- **Reteste:** pendente — se reproduzir no duplo-clique manual, reabrir como bug de produto. Evidência: `/health/ready` OK em 03:19 apesar do timeout do orquestrador.

### BUG-015 — Redirect pós-salvamento 404 em Produtos/Armazéns/Grupos/Treinamentos/Máquinas — RESOLVIDO
- **Descoberto em:** 2026-12-17 ~03:45 (America/Sao_Paulo), relato do usuário ao salvar produto com nova imagem · **Severidade:** Alta · **Etapas:** 5 (Estoque), 6 (Operação)
- **Sintoma:** após **Salvar alterações** (com ou sem imagem), o navegador caía em `http://empresa-a.localhost:5080/produtos/{id}?tab=basico` com **HTTP 404** ("Não é possível encontrar esta página"). Os dados/imagem eram gravados, mas a tela de retorno não existia.
- **Reprodução:** `GET /produtos/detalhe/{id}` = 302 p/ login (existe); `GET /produtos/{id}?tab=basico` = **404** (não existe rota `{controller}/{id}` — o detalhe é a action `Detalhe`).
- **Causa raiz:** todos os `Redirect($"/produtos/{id}?...")` (e equivalentes em Armazéns/Grupos/Treinamentos/Máquinas) omitiam o segmento da action `detalhe`. As views linkam corretamente para `/produtos/detalhe/{id}`, mas os redirects pós-POST foram escritos como `/{recurso}/{id}`.
- **Correção:** redirects corrigidos para `/{recurso}/detalhe/{id}` preservando `?tab=`:
  - `ProdutosController`: Criar, SalvarBasico (incl. erro de imagem/validação), RemoverImagem, Adicionar/ExcluirTamanho, Adicionar/ExcluirCertificado (19 redirects);
  - `ArmazensController.Criar` (1);
  - `GruposController` (19), `TreinamentosController` (17), `MaquinasController` (14) em `OperacaoControllers.cs`.
  - Conferência final por grep: nenhum `"/(produtos|armazens|grupos|treinamentos|maquinas)/{"` restante nos controllers.
- **Reteste:** 2026-12-17 ~03:52 — build Release 0 erros; app religada; `node tests/e2e/bug015-produto-imagem.mjs` = **0 falhas**: login 302 → `GET /produtos/detalhe/{id}` 200 → `POST /produtos/salvarbasico` (multipart c/ PNG 1×1) 302 p/ `/produtos/detalhe/{id}?tab=basico` → destino 200 → `GET /produtos/imagem/{id}` 200 `image/png` (68 bytes).

### BUG-016 — Sidebar: todos os itens de Relatórios/Fichas marcados como ativos — RESOLVIDO
- **Descoberto em:** 2026-12-17 ~03:58 (America/Sao_Paulo), relato do usuário com print da sidebar · **Severidade:** Média (visual/UX) · **Etapas:** 1 (Shell), 9 (Fichas), 10 (Relatórios)
- **Sintoma:** ao abrir qualquer página do grupo **Relatórios** (Retiradas/Devoluções/Trocas/Registros/Tempo de Uso), todos os 5 itens apareciam destacados (fundo verde); só **Exportações** ficava sem destaque. O mesmo ocorria no grupo **Fichas** (4 itens destacados).
- **Não era o CSS:** `.nav-item.active` em `wwwroot/css/app.css` está correto (destaca só quem tem a classe). O defeito estava no markup/dados: vários `<a class="nav-item">` compartilhavam a **mesma chave** de navegação (`nav == "relatorios"` / `nav == "fichas"`), então todos recebiam `active` ao mesmo tempo. Exportações (`nav == "exportacoes"`) era o único com chave própria — por isso era o único correto na foto.
- **Causa raiz:** em `_Layout.cshtml`, os 5 itens de Relatórios usavam `nav == "relatorios"` e os 4 itens de Fichas usavam `nav == "fichas"`; os controllers (`Pagina(..., "relatorios")` / `"fichas"`) também reusavam a chave do grupo para todas as páginas-filhas.
- **Correção:** chaves **distintas por item** (mantendo a chave genérica só para abrir o `<details>` do grupo):
  - `_Layout.cshtml`: itens com `rel-retiradas`, `rel-devolucoes`, `rel-trocas`, `rel-treinamentos`, `rel-tempo-uso`, `fichas-emitir`, `fichas-lote`, `fichas-emitidas` (+ `grupoRelatorios`/`grupoFichas` reconhecendo as novas chaves para manter o grupo aberto);
  - Controllers: `TransacoesControllers.Relatorio*` → `rel-*`; `RelatoriosController.RegistrosTreinamento` → `rel-treinamentos`, `TempoUso` → `rel-tempo-uso` (o índice `Index` mantém `"relatorios"`); `FichasControllers.Emitir/Lote/Emitidas` → `fichas-*` (Index/Editor mantêm `"fichas"`).
- **Reteste:** 2026-12-17 ~04:13 — build Release 0 erros; app religada; antes da correção `bug016-sidebar-active.mjs` reproduziu 5 ativos (Relatórios) e 4 ativos (Fichas) em 9 páginas; depois = **0 falhas** (exatamente 1 `active` por grupo, no item da página), smoke 0 falhas, unitários 81/81.

### BUG-017 — (Melhoria UX) Miniaturas da lista de Produtos maiores — RESOLVIDO
- **Descoberto em:** 2026-12-17 ~09:52 (America/Sao_Paulo), pedido do usuário com print da lista · **Severidade:** Baixa (UX) · **Etapa:** 5 (Estoque)
- **Pedido:** deixar as imagens dos EPIs na lista de Produtos pelo menos 80% maiores para identificar o equipamento.
- **Estado anterior:** `.thumb`/`.thumb-ph` = 38×38px globais (lista e detalhe).
- **Correção:** regra escopada `.produtos-lista .thumb, .produtos-lista .thumb-ph { width:68px; height:68px }` (+68/38 ≈ +79% ≈ 80%; placeholder com ícone 30px) em `wwwroot/css/app.css`, aplicada só à tabela da lista (`Views/Produtos/Index.cshtml` com classe `produtos-lista`). O detalhe mantém 38px (preview de 64px inline).
- **Reteste:** 2026-12-17 ~09:58 — build Release 0 erros; app religada; `node tests/e2e/bug017-produtos-thumb.mjs` mediu `.produtos-lista .thumb` = **68×68px** (CSS `68px`) e gerou `tests/evidence/etapa-05/produtos-lista-thumb-68px.png`; smoke 0 falhas.


---

### BUG-018 — Login/logout/2FA do AdminRC retornavam HTTP 500 — RESOLVIDO
- **Descoberto em:** 2026-12-17 (varredura) · **Severidade:** Crítica
- **Sintoma:** login em `localhost:5080/admin/entrar` com `admin@adminrc.local` retornava página “Erro interno” (500); log: `FK_AuditLogs_Empresas_EmpresaId`.
- **Causa raiz:** `AdminController.Login/TwoFactor/Logout` auditam com `empresaId: Guid.Empty`; o interceptor não preenche o tenant em host AdminRC e a FK de `AuditLogs → Empresas` (NO_ACTION) rejeitava.
- **Correção:** `AppDbContext` sem a FK de `Empresas` em `AuditLogs` + migration `20261217180645_DropAuditLogsEmpresaFk` (aplicada); audit AdminRC permanece com `EmpresaId = Guid.Empty` (escopo plataforma; RLS libera sem `SESSION_CONTEXT`).
- **Reteste:** `regressao-varredura.mjs` A1 PASS (login 302 `/admin`, `/admin` 200); `sys.foreign_keys` = 0; `AuditLogs` AdminRC com `EmpresaId = 00000000-...` gravado.

### BUG-019 — Redirects pós-salvamento de Funcionários apontavam p/ rota inexistente — RESOLVIDO
- **Descoberto em:** 2026-12-17 (varredura) · **Severidade:** Alta
- **Sintoma:** criar/salvar/excluir (com erro) em Funcionários redirecionava para `/funcionarios/{id}` (404), após gravar.
- **Causa raiz:** mesmo padrão do BUG-015, não corrigido em `FuncionariosController` (`Criar`, `SalvarBasico`, `SalvarDispositivo`, `SalvarTamanhos`, `SalvarBloqueios`, `Excluir`); rota real é `/funcionarios/editar/{id}`.
- **Correção:** redirects corrigidos para `/funcionarios/editar/{id}` com `?tab=...` preservado.
- **Reteste:** `regressao-varredura.mjs` A2 PASS (criar → `/funcionarios/editar/{id}` 200; `salvarbasico` 200; exclusão bloqueada redireciona com toast de erro).

### BUG-020 — Autorização por setor incompleta (detalhes, transações, fichas, setor vazio) — RESOLVIDO
- **Descoberto em:** 2026-12-17 (varredura) · **Severidade:** Alta
- **Sintoma:** `supervisora` (setores = Produção) abria `funcionarios/detalhes/{Carlos}`, `retiradas/devolucoes/trocas/nova?funcionarioId={Carlos}` (200) e conseguia POSTar em endpoints sem checagem de setor; nível com `TodosSetores=false` e zero setores liberava os filtros (`Count > 0`).
- **Correção:** helpers `SetorPermitido`/`FuncionarioNoEscopoAsync` em `BaseController`; checks em `FuncionariosController` (detalhes/salvar/dispositivo/tamanhos/bloqueios/excluir/importar/criar), `TransacoesControllers` (montar nova/registrar), `TransacaoService` (defesa em profundidade), `FichasController` (emitir/teste/emitidas/download/lote) e `NiveisAcessoController` (exige ≥1 setor quando não é “Todos”); todas as condições `SetoresPermitidos` passaram a fail-closed (`is not null`).
- **Reteste:** `regressao-varredura.mjs` A3 PASS (Carlos 403; POST 403; nova transação sem dados de Carlos; fichas emitidas filtradas; nível vazio rejeitado).

### BUG-021 — Elegibilidade de devolução/troca não descontava itens trocados — RESOLVIDO
- **Descoberto em:** 2026-12-17 (varredura) · **Severidade:** Alta
- **Sintoma:** após troca (seed Carlos: Botina 41 → 42), a Botina 41 continuava elegível para nova devolução/troca (quantidade 1), permitindo saída dupla de estoque.
- **Causa raiz:** `FiltrosHelper.ElegiveisAsync` e `TransacaoService.QuantidadeRetiradaDisponivelAsync` subtraíam apenas `DevolucaoItens`, ignorando `TrocaItens` (`ProdutoDevolvidoId`/`TamanhoDevolvidoId`).
- **Correção:** subtração de trocas `Entregue` nas duas rotinas; validação agrupa itens duplicados do POST para somar quantidades antes de comparar com o disponível.
- **Reteste:** `regressao-varredura.mjs` A4 PASS (Botina 41 ausente em nova devolução/troca; POST de devolução rejeitado com “excede ... (R07)”).

### BUG-022 — Troca web perdia o certificado do item devolvido — RESOLVIDO
- **Descoberto em:** 2026-12-17 (varredura) · **Severidade:** Alta
- **Sintoma:** troca feita pela tela gravava `TrocaItens.CertificadoDevolvidoId = NULL` e criava/atualizava saldo do item devolvido com `CertificadoId NULL`, separado do saldo certificado (ex.: Óculos 62 com CA + 1 sem certificado).
- **Causa raiz:** `Trocas/Nova.cshtml` não enviava o certificado devolvido; `TrocasController.Registrar` não o lia; `RegistrarTrocaAsync` não validava certificados de devolução/novo.
- **Correção:** hidden `devCertificado_@i` na view, leitura em `TrocasController.Registrar`, validação de certificados em `RegistrarTrocaAsync` e uso do certificado no `EntrarAsync`.
- **Reteste:** verificação manual/banco: `TrocaItem.CertificadoDevolvidoId` = `01A2824A-8185-754C-...` (não nulo), saldo da Luva G no certificado incrementado (8) sem nova linha nula.

### BUG-023 — Ficha de funcionário excluído sumia e falhava a verificação pública — RESOLVIDO
- **Descoberto em:** 2026-12-17 (varredura) · **Severidade:** Alta
- **Sintoma:** após excluir funcionário com ficha emitida (permitido), a ficha continuava no banco mas desaparecia de `/fichas/emitidas`; `/fichas/verificar/{codigo}` respondia “Ficha não encontrada”.
- **Causa raiz:** `FuncionariosController.Excluir` não checava `FichasEmitidas`/snapshots; `Include(Funcionario)` em FK obrigatória sofria o filtro global de soft-delete do funcionário.
- **Correção:** exclusão bloqueada com histórico de fichas/snapshots; consultas de `FichasController` (emitidas/emitir) e `FichasPublicController.Verificar` usam `IgnoreQueryFilters()` com `EmpresaId` explícito, mantendo a ficha visível.
- **Reteste:** verificação manual: funcionário soft-deleted — verificação pública 200 exibindo nome; `/fichas/emitidas` lista a ficha; `regressao-varredura` não exclui mais funcionário com ficha (bloqueio com toast).

### BUG-024 — Campos `bool` duplicados (convite de usuário e alerta ativo) — RESOLVIDO
- **Descoberto em:** 2026-12-17 (varredura) · **Severidade:** Média
- **Sintoma:** criar usuário com “Enviar convite” marcado não gerava convite/link; criar alerta com “Alerta ativo” marcado nascia Inativo.
- **Causa raiz:** hidden `value="false"` antes do checkbox de mesmo nome; model binding usava o primeiro valor.
- **Correção:** removidos os hidden duplicados em `Views/Usuarios/Index.cshtml` e `Views/Notificacoes/Index.cshtml`; `UsuariosController.Criar` com `enviarConvite` default false (checkbox marcado envia true).
- **Reteste:** `regressao-varredura.mjs` A7/A8 PASS (link de convite gerado; alerta Ativo criado e Inativo após editar sem `ativo`).

### BUG-025 — Exportações ignoravam filtros da tela — RESOLVIDO
- **Descoberto em:** 2026-12-17 (varredura) · **Severidade:** Média
- **Sintoma/escopo:** logs de auditoria ignoravam `acao`; devoluções/trocas ignoravam `texto`; trocas só filtravam produto devolvido; treinamentos ignoravam `setorId`/`texto`; tempo de uso ignorava `texto`; logs operacionais ignoravam `origem`/`maquinaId` (e link sem esses parâmetros).
- **Correção:** `RelatorioFiltro` ganhou `Origem`/`MaquinaId`; controllers repassam todos os filtros; `ExportacaoDadosService` aplica `Acao`, `Texto` (incl. e-mail), `SetorId`, `ProdutoId` devolvido/novo, `Origem`, `MaquinaId`; view de logs operacionais inclui os parâmetros no link de exportação.
- **Reteste:** `regressao-varredura.mjs` A9 PASS (filtros de ação, texto, setor e origem comparados com o CSV; link de export inclui origem).

### BUG-026 — Limite R05 e switch global de bloqueio de tamanho (R03) — RESOLVIDO
- **Descoberto em:** 2026-12-17 (varredura) · **Severidade:** Média
- **Sintoma:** POST `salvarbloqueios` aceitava 11+ produtos; `BloqueioTamanhoPorFuncionario` desligado não liberava “Herdar” (regra 0) na retirada.
- **Correção:** `SalvarBloqueios` rejeita >10 válidos antes de alterar dados; `Regras.BloqueiaTamanhoDiferente` (1 bloquear, 2 liberar, 0 herdar da empresa) usada em `TransacaoService.RegistrarRetiradaAsync`.
- **Reteste:** `regressao-varredura.mjs` A10 PASS (11 produtos → permanece 1 bloqueado; cleanup); unitários `BloqueiaTamanhoDiferente` 6/6 PASS.

### BUG-027 — Webhooks fora do contrato (assinatura, cabeçalho, payload, retry, eventos, segredo) — RESOLVIDO
- **Descoberto em:** 2026-12-17 (varredura) · **Severidade:** Média
- **Sintoma:** enviava `SHA256(segredo+payload)` e `X-WebEpi-Signature` (docs diziam HMAC-SHA256/X-Webhook-Signature); payload sem nome do evento; só `retirada.criada` era emitido; `AutomaticRetry(Attempts=0)` desligava retentativa; segredo em texto puro.
- **Correção:** `WebhookAssinatura.HmacSha256Hex`; payload `{evento, dados}`; cabeçalhos `X-Webhook-Event`/`X-Webhook-Signature`; `WebhookDispatcher` com eventos `retirada.criada`, `ficha.emitida` e `estoque.baixo`; `[AutomaticRetry(Attempts = 2)]`; `ISecretProtector`/`DataProtectionSecretProtector` (`dp:` + Data Protection, fallback para legado); docs atualizadas.
- **Reteste:** `regressao-webhooks.mjs` 13/13 PASS (listener local: 3 eventos, HMAC validado, retry 500→200); unitário vetor HMAC PASS; banco com segredo `dp:`.

### BUG-028 — Treinamentos: tamanho de vídeo exibia `.ToString("0.0")` literal — RESOLVIDO
- **Descoberto em:** 2026-12-17 (varredura) · **Severidade:** Baixa
- **Sintoma:** upload de vídeo mostrava `0,001956...ToString("0.0") MB`.
- **Causa raiz:** Razor fechava `@(...)` antes de `.ToString("0.0")` em `Views/Treinamentos/Detalhe.cshtml`.
- **Correção:** expressão envolvida em parênteses externos com cultura `pt-BR`.
- **Reteste:** `regressao-varredura.mjs` A13 PASS (sem `.ToString(`, com `MB`; vídeo de teste removido).

### BUG-029 — Ficha PDF: página Letter/margens/datas e arquivo órfão do Teste PDF — RESOLVIDO
- **Descoberto em:** 2026-12-17 (varredura) · **Severidade:** Baixa
- **Sintoma:** editor aceitava `Pagina=Letter` e margens 0–150, mas o PDF sempre usava A4 e margens 12–120; `{{data}}`/“Emitido em” usavam UTC; Teste PDF salvava PDF no storage sem registro.
- **Correção:** `FichaPdfGenerator` respeita `Modelo.Pagina` (Letter/A4) e margens 0–150; `FichaPdfModel.EmitidoEmLocal`/`FichaService` preenchem data local usada em placeholders/rodapé; `FichaService.GerarAsync` só salva em storage quando `emitir == true`.
- **Reteste:** integração `FichaPdfGeneratorTests` 2/2 PASS (MediaBox 612×792 para Letter e A4 595×842; margens 0/150; placeholder com data local).

### BUG-030 — `/api/docs` acessível anonimamente no host de tenant — RESOLVIDO
- **Descoberto em:** 2026-12-17 (varredura) · **Severidade:** Baixa
- **Sintoma:** `GET http://empresa-a.localhost:5080/api/docs` sem cookie/chave retornava 200; CHECKLIST dizia “restrito em produção”.
- **Correção:** em host de tenant exige login e `PodeVer("integracao_api")` (sem login → `/entrar?returnUrl=/api/docs`; sem permissão → 403); host AdminRC permanece público (link na tela de login do AdminRC).
- **Reteste:** `regressao-varredura.mjs` A15 PASS (anônimo 302; admin autenticado 200; AdminRC 200).

### BUG-031 — Ajustes menores da varredura — RESOLVIDO
- **Descoberto em:** 2026-12-17 (varredura) · **Severidade:** Baixa
- **Itens/correção:** (a) R02 ignorava itens bloqueados e tornava retirada impossível — loop R02 agora ignora `bloqueados`; (b) rate limit `login`/`api` era global, não tenant+IP — `Program.cs` passou a particionar por `host|IP`; (c) `RecalcularTempoUso` exigia só `PodeVer` — agora exige `PodeEditar("relatorios")` e a view só mostra o botão quando permitido; (d) coluna “2FA” de `Usuarios/Index` mostrava `Requer2FA` como ativo — agora exibe `TwoFactorEnabled` + badge “Obrigatório” quando aplicável.
- **Reteste:** build Release 0 erros; unitários 87/87 (novos casos `BloqueiaTamanhoDiferente`); integração 15/15; `has-pending-model-changes` = No changes.

---

### BUG-032 — face-engine placeholder em Production aprovava qualquer rosto — CORRIGIDO
- **Descoberto em:** 2026-12-18 (análise estática `docs/web IA`) · **Severidade:** Crítica
- **Sintoma/causa:** `deploy/face-engine/main.py` é stub (score 96/liveness true para qualquer frame); `docker-compose.prod.yml` subia o mesmo container e `DependencyInjection.cs` só barrava `FaceEngine:UseStub`; com `ExigirConfirmacao`, qualquer pessoa teria “Identidade confirmada”.
- **Correção:** contrato `FaceEngineHealth`/`ObterSaudeAsync` (`BiometriaContratos.cs`, `FaceBiometriaServices.cs`); `Program.cs` consulta `/health` na subida em Production (fora de `--migrate`) e falha o boot se engine/modelo contiverem `placeholder` (escape consciente `FaceEngine:PermitirPlaceholderEmProducao`); compose prod exige `FACE_ENGINE_NAME`/`FACE_ENGINE_MODEL_VERSION`.
- **Reteste:** build Release 0 erros; unitários `FaceEngineCircuitBreakerTests` (health/placeholder/cancelamento/meia-abertura) PASS; validação com engine real na VPS pendente.
- **Bônus (circuit breaker):** cancelamento do cliente não conta mais como falha; sonda de meia-abertura liberada em `finally` (BUG-032/042).

### BUG-033 — Seed com senha fixa e segredos previsíveis no `.env.example` — CORRIGIDO
- **Descoberto em:** 2026-12-18 (análise web IA) · **Severidade:** Alta
- **Sintoma/causa:** `SeedService` criava `admin@adminrc.local` / `AdminRC@2026!` (e usuários demo com senhas fixas) sem 2FA; `.env.example` trazia `SEED_ENABLED=true`, `MSSQL_SA_PASSWORD` e `FACE_ENGINE_API_KEY=dev-internal-key`; produção só tem o seed como forma de criar o primeiro AdminRC.
- **Correção:** seed de Production cria **apenas o AdminRC**, exige `Seed:AdminRcPassword`/`SEED_ADMINRC_PASSWORD` forte e `Seed:IncluirDemo=false` (demo bloqueado em Production); `SEED_ENABLED=false` no exemplo; segredos do exemplo vazios; CI dev passa `SEED_ENABLED=true`; README/manuais/runbook atualizados com o bootstrap seguro; compose prod repassa `Seed__*`.
- **Reteste:** integração 32/32 (seed dev intacto); `docker compose config` prod/dev OK; bootstrap em VPS pendente.

### BUG-034 — Tempo de Uso ignorava EPIs de vida longa (corte de 6 meses) — RESOLVIDO
- **Descoberto em:** 2026-12-18 (análise web IA) · **Severidade:** Alta
- **Sintoma/causa:** `RecalcularTempoUsoAsync` filtrava `DataEntrega >= UtcNow.AddMonths(-6)`, mas o grupo aceita até 3650 dias; EPIs acima de ~180 dias sumiam do relatório/alerta e não viravam “Vencido”, divergindo da R02 (histórico completo).
- **Correção:** consulta agregada por `(FuncionarioId, ProdutoId)` com histórico completo e máxima `DataEntrega`; sem corte de data (`TransacaoService.cs`).
- **Reteste:** integração `AnaliseWebSonnetTests.TempoUso_inclui_retirada_com_mais_de_6_meses_e_marca_vencido` PASS (seed Maria/Óculos de -190 dias marcado Vencido).

### BUG-035 — Troca não aplicava regras da retirada no item novo — RESOLVIDO
- **Descoberto em:** 2026-12-18 (análise web IA) · **Severidade:** Alta
- **Sintoma/causa:** `RegistrarTrocaAsync` não checava situação, R01, R05, R03, R06, certificado/tamanho/estoque do produto novo — funcionário inativo/bloqueado podia receber item via troca.
- **Correção:** troca monta `RetiradaInput` do lado novo e chama `ConstruirValidarAsync(validarR02: false)` (mesmas regras da retirada; R02 fica fora por decisão de negócio documentada; R03 bloqueia tamanho divergente).
- **Reteste:** integração `Troca_rejeita_funcionario_inativo` PASS; validação compartilhada coberta pelos testes de retirada existentes.

### BUG-036 — R07 com `RetiradaItemId` dava saldo 0 indevidamente — RESOLVIDO
- **Descoberto em:** 2026-12-18 (análise web IA) · **Severidade:** Alta
- **Sintoma/causa:** `QuantidadeRetiradaDisponivelAsync` filtrava o “retirado” pelo `RetiradaItemId` informado, mas somava devolvido/trocado de todo o funcionário; com duas retiradas do mesmo produto/tamanho, devolver a segunda zerava a disponibilidade da primeira.
- **Correção:** disponibilidade sempre agregada por `(funcionário, produto, tamanho)`; `RetiradaItemId`, quando informado, apenas valida que o item pertence ao funcionário/produto/tamanho; validação R07 agrupa por produto/tamanho dentro da transação.
- **Reteste:** integração `R07_agregado_por_produto_tamanho_e_idempotencia_de_retirada` PASS (devolve 2ª, devolve 1ª OK, 3ª rejeita R07).

### BUG-037 — Concorrência em R07/EstoqueMotor e retirada web sem idempotência — RESOLVIDO
- **Descoberto em:** 2026-12-18 (análise web IA) · **Severidade:** Alta
- **Sintoma/causa:** R07 validada fora da transação (duas devoluções/trocas simultâneas podiam estourar o saldo devolvido); `EstoqueMotor` lia saldo antes do `UPDATE` (movimentações com anterior/posterior velhos e `AjustarAsync` com lost update; insert concorrente violava índice único/duplicava com `CertificadoId NULL`); retirada web sem chave de idempotência.
- **Correção:** helper `AppLock` (`sp_getapplock` transacional) por funcionário em devolução/troca e por chave de saldo em `Baixar/Entrar/Ajustar/Transferir` (chaves ordenadas na transferência); R07 movida para dentro da transação/lock; `Retirada.ChaveIdempotencia` (+ índice único filtrado) e hidden `idempotencyKey` em `Retiradas/Nova` com retorno idempotente no `ExecutarRetiradaAsync`; `DbUpdateException`/`DbUpdateConcurrencyException` agora logados.
- **Reteste:** integração 32/32 PASS (concorrência de estoque existente + novo teste de idempotência/agregado); migration `20261218054415_AjustesAnaliseWebSonnet`; `has-pending-model-changes` = No changes.

### BUG-038 — Fallback de confirmação sem freio / supervisor podia ser o operador — CORRIGIDO
- **Descoberto em:** 2026-12-18 (análise web IA) · **Severidade:** Alta
- **Sintoma/causa:** `/entrega/{id}/fallback` e `/confirmar` sem `EnableRateLimiting`; senhas do dispositivo/supervisor testáveis sem limite; supervisor validado por `VerifyHashedPassword` direto (ignorava lockout Identity) e podia ser o próprio operador.
- **Correção:** policy `confirmacao` (60/min host+IP) nas duas rotas; `EntregaPendente.TentativasFallback` com consumo atômico e limite `Entrega:MaxTentativasFallback` (5); supervisor via `UserManager` (`IsLockedOutAsync`/`CheckPasswordAsync`/`AccessFailedAsync`/`ResetAccessFailedCountAsync`); supervisor obrigatoriamente diferente de `pendente.OperadorUsuarioId` e do usuário atual.
- **Reteste:** build Release 0 erros; integração 32/32 (fluxos existentes de fallback/Ponto de Entrega continuam PASS); cenários novos específicos ainda sem teste dedicado.

### BUG-039 — Permissões presas ao claim `nivel_id` do cookie — RESOLVIDO
- **Descoberto em:** 2026-12-18 (análise web IA) · **Severidade:** Média
- **Sintoma/causa:** `PermissionService` lia o nível do claim do cookie; middleware lia o nível atual no banco para setores; trocar `NivelAcessoId` (`ConfigControllers.cs:344`) sem security stamp mantinha permissões antigas até novo login.
- **Correção:** `PermissionService` busca o `NivelAcessoId` atual no banco por usuário; ao alterar nível/funcionário/2FA, `UpdateSecurityStampAsync` (+ `RefreshSignInAsync` se o próprio usuário).
- **Reteste:** integração `Permissoes_leem_nivel_atual_no_banco_e_nao_o_claim_do_cookie` PASS (claim antigo, banco novo → `PodeEditar("produtos")` vira false sem relogin).

### BUG-040 — Auditoria: ruído por chamada de API, 2º SaveChanges e retenção — RESOLVIDO
- **Descoberto em:** 2026-12-18 (análise web IA) · **Severidade:** Média
- **Sintoma/causa:** cada chamada da API v1 atualizava `ApiChave.UltimoUsoEmUtc` via `SaveChanges` rastreado, gerando `AuditLog` (até 240/min/IP); o interceptor gravava a auditoria num segundo `SaveChanges` após o commit (não atômico); tabela imutável por trigger sem política de retenção; `ChaveHash` não era omitido do snapshot.
- **Correção:** `UltimoUsoEmUtc` via `ExecuteUpdateAsync` com `AsNoTracking`; `AuditSaveChangesInterceptor` anexa os `AuditLog` ao **mesmo** `SaveChanges` (`SavingChanges`/`SavingChangesAsync`, removendo `SavedChanges`/`Gravar`); `ChaveHash` omitido do snapshot; `AppDbContext` com `ChaveHash` protegido no snapshot; migration atualiza `TR_AuditLogs_Imutavel` para permitir purge somente via `SESSION_CONTEXT('PermitirPurgaAuditoria')=1`; job diário purga quando `Auditoria:RetencaoDias>0` (default 0 = manter); `SqlSeguranca` atualizado para novos bancos.
- **Reteste:** integração 32/32 PASS (auditoria/RLS/imutabilidade existentes + migration aplicada); `has-pending-model-changes` = No changes.

### BUG-041 — Falhas silenciosas de startup, job recorrente sem retry e cron em UTC — CORRIGIDO
- **Descoberto em:** 2026-12-18 (análise web IA) · **Severidade:** Média
- **Sintoma/causa:** `MigrarNoStartup=true` logava Fatal mas a app subia mesmo com migration falha; `RecurringJob.AddOrUpdate` em try/catch só logava warning (se o SQL não estivesse pronto, manutenção diária não era agendada); `ExecutarRetiradaAsync` engolia `DbUpdateException` sem log; `Cron.Daily(3)` com `TimeZoneInfo.Utc` rodava 00:00 BRT (docs diziam 03:00).
- **Correção:** catch de migrate/seed sempre relança; novo hosted service `AgendadorJobsRecorrentes` com retry de 30s e fuso `IDateTimeProvider.TimeZone` (America/Sao_Paulo → 03:00 local); `TransacaoService` recebe `ILogger` e loga exceções de retirada.
- **Reteste:** build Release 0 erros; integração 32/32; verificação do agendamento em runtime/VPS pendente.

### BUG-042 — Estáticos sem versão e service worker cache-first fixo — RESOLVIDO
- **Descoberto em:** 2026-12-18 (análise web IA) · **Severidade:** Média
- **Sintoma/causa:** CSS/JS sem versionamento com Cache-Control de 24h; `sw.js` com cache fixo `newwebepi-ponto-v1`, cache-first, registrado com escopo `/` (controlava o app inteiro no tablet).
- **Correção:** `asp-append-version="true"` em todos os layouts/views estáticos; `Cache-Control: no-cache` para `/sw.js` e `/manifest.webmanifest`; `<meta name="app-version">` + registro `/sw.js?v=<versao>` com escopo `/entrega`; `sw.js` com cache `newwebepi-ponto-<versao>`, stale-while-revalidate, pré-cache mínimo e limpeza de caches antigos; manifest com `scope: "/entrega"`.
- **Reteste:** `node tests/e2e/pwa-camera-unit.mjs` 26/26 PASS (atualizado para a nova estratégia).

### BUG-043 — Slug: regex aceitava 1/rejeitava 2; `admin`/`www` não reservados — RESOLVIDO
- **Descoberto em:** 2026-12-18 (análise web IA) · **Severidade:** Baixa
- **Sintoma/causa:** `Regras.SlugValido` aceitava 1 caractere e rejeitava 2 apesar da mensagem “3 a 40”; `admin`/`www` colidiam com hosts AdminRC; view do AdminRC usava `{1,30}`.
- **Correção:** regex `^[a-z0-9][a-z0-9-]{1,38}[a-z0-9]$`; `Regras.SlugReservado` (`admin`, `www`); `EmpresaValidator` valida ambos; view alinhada (3–40). O endpoint `/internal/caddy/ask` usa `SlugValido`.
- **Reteste:** unitários `SlugValido`/`SlugReservado` PASS (146 unitários no total).

### BUG-044 — Deploy: AllowedHosts healthcheck, Caddy wildcard, XFF e X-Frame-Options — CORRIGIDO
- **Descoberto em:** 2026-12-18 (análise web IA) · **Severidade:** Alta
- **Sintoma/causa:** compose prod com `AllowedHosts=BASE_DOMAIN,*.BASE_DOMAIN` e healthchecks chamando `localhost/127.0.0.1:8080` sem Host (400/unhealthy); Caddyfile prod usava `*.dominio` com `caddy:2` padrão sem DNS-01/plugin e `CADDY_EMAIL` não era usado; `KnownProxies.Clear()/KnownIPNetworks.Clear()` confiavam em qualquer `X-Forwarded-For`; Caddy sobrescrevia `X-Frame-Options` (`SAMEORIGIN` vs `DENY` do app).
- **Correção:** `AllowedHosts` inclui `localhost,127.0.0.1,web`; Dockerfile/deploy-vps passam `Host` nos healthchecks; Caddy emite TLS on-demand por host via `/internal/caddy/ask` (endpoint valida domínio base/admin/www/slug ativo; middleware ignora `/internal/caddy`); `CADDY_EMAIL` exigido e usado; `ForwardedHeaders` configurável por `KnownProxies`/`KnownNetworks` (sub-redes fixas 172.28/172.29 nos composes); Caddyfiles sem `X-Frame-Options`; `$null` removido e `.dockerignore` com `**/App_Data`/`**/storage` + `sistemaEPI.zip`.
- **Reteste:** `docker compose -f deploy/docker-compose.prod.yml config --quiet` e dev OK; build Release 0 erros; validação real na VPS pendente (healthcheck, certificado por subdomínio e XFF).

### BUG-045 — Verificação pública de ficha sem rate limit e com código de 40 bits — CORRIGIDO
- **Descoberto em:** 2026-12-18 (análise web IA) · **Severidade:** Baixa
- **Sintoma/causa:** `/fichas/verificar/{codigo}` anônima sem rate limit; código `EPI-` + 10 hex (40 bits) expondo nome/matrícula.
- **Correção:** policy `publica` (30/min host+IP) e `[EnableRateLimiting("publica")]`; novos códigos com 16 hex (64 bits), lookup compatível com legados.
- **Reteste:** build Release 0 erros; unitários/integração PASS; e2e de rajada (429) não executado.

### BUG-046 — API v1 e exportações: IPv4 mapeado, tamanho, `ex.Message`, ownership — RESOLVIDO
- **Descoberto em:** 2026-12-18 (análise web IA) · **Severidade:** Baixa
- **Sintoma/causa:** `IpPermitido` não normalizava IPv4 mapeado (`::ffff:a.b.c.d` falhava); `retiradas` devolvia só `tamanhoId`; exportações filtravam `UsuarioId == null` (visível a todo o tenant, com condição duplicada no Download) e expunham `ex.Message` na tela/ZIP.
- **Correção:** `IpRules` (Application) com normalização IPv4-mapeado/CIDR e testes; `retiradas` inclui `tamanho` (nome) + `tamanhoId`; `ExportacoesController` filtra só `UsuarioId == UserAtual.Id`; `ExportacaoDadosService` recebe `ILogger`, loga exceção e grava mensagem genérica (inclusive `relatorio-motivos.txt`).
- **Reteste:** unitários `IpRulesTests` PASS; integração 32/32; build Release 0 erros.

### BUG-047 — Login enumerava conta inativa; login com digitador dev logo; higiene do build — CORRIGIDO
- **Descoberto em:** 2026-12-18 (análise web IA) · **Severidade:** Baixa
- **Sintoma/causa:** `AccountController.Login` devolvia “Usuário inativo” antes de validar a senha (enumeração); `.dockerignore` usava `App_Data`/`storage` sem `**/` (não excluía `src/NewWebEpi.Web/App_Data/storage`); `$null` e `sistemaEPI.zip` no contexto; `X-Frame-Options` divergente Caddy × app.
- **Correção:** `PasswordSignInAsync` antes de checar `Ativo` (inativo → mensagem genérica, com `SignOutAsync` se houve sucesso/2FA e auditoria interna); `.dockerignore` corrigido; `$null` removido; `.gitignore`/`.dockerignore` com `sistemaEPI.zip`; Caddyfiles sem `X-Frame-Options` (app define DENY/SAMEORIGIN).
- **Reteste:** build Release 0 erros; unitários/integração PASS; validação de headers/contexto Docker na VPS pendente.

---

## Histórico de correções (sessões anteriores à retomada de 17/12/2026)

Itens já registrados no `CHECKLIST.md` ("Correções aplicadas") e validados nas rodadas seguintes; incluídos aqui para rastreabilidade completa:

| Data (aprox.) | Item | Correção | Reteste |
|---|---|---|---|
| 2026-12-17 (antes da retomada) | `Fmt`: datas em `America/Sao_Paulo` (overloads `DateTimeOffset`) | Formatação corrigida | telas/smoke PASS |
| 2026-12-17 (antes da retomada) | `AuditSaveChangesInterceptor` (ordem de checagem) | ver BUG-004 | integração PASS |
| 2026-12-17 (antes da retomada) | QuestPDF `FontRegistry` + fallback Lato | ver BUG-005 | PDF PASS |
| 2026-12-17 (antes da retomada) | Seed `CertificadoId` | ver BUG-003 | fluxos PASS |
| 2026-12-17 (antes da retomada) | Navegações `Produto` (FK sombra) | ver BUG-006 | has-pending-model-changes OK |
| 2026-12-17 (antes da retomada) | Porta no container (`Urls` removido) | ver BUG-002 | Docker PASS |

## Avisos conhecidos (não são bugs funcionais — backlog)

- **Warnings de build pré-existentes:** CS0618 (QuestPDF 2026.9), ASP0026, CS860x — sem impacto funcional; limpeza em backlog.
- **OpenTelemetry não implementado** (opcional no plano); Serilog ativo.
- **Decisão de front registrada:** JS vanilla em `app.js`/`ficha-editor.js`; HTMX/Alpine em `wwwroot/lib` sem uso nas telas atuais.

## Registro de retestes futuros

| Data/hora | Bug IDs retestados | Comando/roteiro | Resultado | Evidência |
|---|---|---|---|---|
| 2026-12-17 | BUG-001..010 | build + unitários + integração + smoke + fluxos HTTP + Playwright + gate | ver `tests/evidence/etapa-13/RELATORIO.md` e `CHECKLIST.md` | logs em `tests/evidence/etapa-13/` |
| 2026-12-17 ~03:11–03:21 | BUG-001..013 (BUG-014 aberto/monitorar) | build Release 0 erros; unitários 81/81; integração 11/11; vulneráveis 0; EF No changes; smoke 0 falhas; fluxos HTTP 0 falhas; Playwright CT-01 15/15; bateria complementar CT-02..CT-12 34/34 | **PASS** (ver CHECKLIST.md) | `tests/e2e/ct-complementar.mjs`; logs da rodada em `tests/evidence/etapa-13/` |
| 2026-12-17 ~03:45–03:52 | BUG-015 | salvar produto com imagem (multipart) → redirect `/produtos/detalhe/{id}` 200 + imagem servida | **PASS** (0 falhas) | `tests/e2e/bug015-produto-imagem.mjs` |
| 2026-12-17 ~03:58–04:13 | BUG-016 | sidebar Relatórios/Fichas: exatamente 1 `active` por grupo (o da página) em 12 URLs | **PASS** (0 falhas) | `tests/e2e/bug016-sidebar-active.mjs` |
| 2026-12-17 (correção da varredura) | BUG-018..031 | build Release 0 erros; unitários 87/87; integração 15/15; EF No changes; `regressao-varredura.mjs` 39/39; `regressao-webhooks.mjs` 13/13; `fluxos-http` 0; `ct-complementar` 34/34; bug015/016/017 PASS; verificação manual/banco das trocas/fichas | **PASS** | `tests/e2e/regressao-varredura.mjs`, `tests/e2e/regressao-webhooks.mjs`, `tests/NewWebEpi.Tests.Integration/FichaPdfGeneratorTests.cs`, `WebhookAssinaturaTests.cs`, logs desta sessão |
| 2026-12-18 (análise web IA) | BUG-032..047 | build Release 0 erros; unitários 146/146; integração 32/32; `pwa-camera-unit.mjs` 26/26; `has-pending-model-changes` = No changes; `docker compose config` prod/dev OK | **PASS local; VPS pendente p/ BUG-032/033/038/041/044/045/047** | `tests/NewWebEpi.Tests.Integration/AnaliseWebSonnetTests.cs`, `tests/NewWebEpi.Tests.Unit/IpRulesTests.cs`, `FaceEngineCircuitBreakerTests.cs`, migration `20261218054415_AjustesAnaliseWebSonnet` |
| _(próximas rodadas)_ | | | | |
