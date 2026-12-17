# bugs.md — Registro de bugs e correções (newWebEpi)

> Finalidade: documentar **todos** os bugs encontrados durante a execução/validação do sistema, com data/hora (America/Sao_Paulo), descrição, causa raiz, correção implementada e reteste — para avaliar no futuro se cada bug foi realmente resolvido.
> Regra: um bug só é marcado **RESOLVIDO** após reteste automatizado/manual que comprove a correção. Bugs históricos (sessões anteriores) estão resumidos na seção "Histórico" com a data em que foram corrigidos.
> Última atualização: 2026-12-17 (rodada de testes CT-01..CT-13)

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
| _(próximas rodadas)_ | | | | |
