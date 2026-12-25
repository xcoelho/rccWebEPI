# CHECKLIST — newWebEpi (Gestão de EPI)

> Atualizado em: 25/12/2026 (Fases 0–4 das análises Qwen 4 Max + Sonnet — BUG-099..116 corrigidos e validados; gate local PASS, VPS pendente)
> Legenda: `[x]` feito e verificado · `[~]` implementado, falta validação formal · `[ ]` pendente
> Base: `plano-execucao-newwebepi.md` (Etapas 0–13, R01–R22, CT-XX) · Correções recentes: `docs/web IA/PLANO-CORRECAO-2026-12-25.md`
> Bugs/correções: ver `bugs.md` (BUG-001..116)
> Evidências: `tests/evidence/etapa-01/` (prints Playwright), `tests/evidence/etapa-13/` (gate), `tests/e2e/fluxos-http.mjs`, `tests/e2e/ct-complementar.mjs`, `tests/e2e/simulacao-fase{1,2,3}*.mjs`

---

## Ponto de Entrega Online com confirmação facial (implementação 17/12/2026)

> Plano: bloco "Ponto de Entrega Online com confirmação facial" · Guia: `docs/PONTO-ENTREGA-BIOMETRIA.md`

### Implementado e verificado
- [x] Fase 0 — contrato `IFaceBiometriaService`, `DevFaceBiometriaService` (stub determinístico bloqueado em Production), `HttpFaceBiometriaService` (API key/timeout/falha fechada), scaffold `deploy/face-engine` (FastAPI, healthcheck, sem porta pública) integrado aos compose dev/prod com `FACE_ENGINE_API_KEY`
- [x] Fase 1 — domínio `EntregaOnline.cs` + DbSets/EF, índices únicos/filtrados, RowVersion, RLS `SqlSeguranca.TabelasTenant`, migration `AddPontoEntregaBiometria` com backfill (config default + permissões `ponto_entrega`/`biometria`), `SeedService`, `Permissoes` (26 entidades), `BiometriaTemplateProtector` Data Protection (`NewWebEpi.BiometriaTemplate.v1`), `BiometriaService`, `BiometriaController`, `Views/Biometria/Index.cshtml`, `biometria.js`, `camera.js`
- [x] Fase 2 — `RetiradaPreparoService` compartilhado (retiradas legadas + Ponto de Entrega); `TransacaoService.ValidarRetiradaAsync`, `RegistrarRetiradaConfirmadaAsync` (commit atômico, idempotência, `ConfirmacaoEntrega`, `OrigemTransacao.PontoEntrega`, logs/auditoria, bloqueio legado com flag ligada); `PontoEntregaController`, `PontoEntregaDeviceFilter`, fila/preparo/confirmação/fallback/cancelamento/comprovante; `_PontoEntregaLayout`, CSS, JS da máquina de estados, modal de fallback, PWA (`manifest.webmanifest`, `sw.js`), headers `camera=(self)`/CSP
- [x] Fase 3 — comprovante com print, bloco "Recebimento confirmado" em `Retiradas/_Detalhes`, nota de confirmação na ficha, links no `_Layout` com permissões, `ManutencaoJobs.LimparEntregasExpiradas` (+ job recorrente 15 min), scripts `deploy/scripts/deploy-vps.sh` (face-engine/health), README e guia técnico/LGPD
- [x] Continuidade — coluna e filtro "Confirmação" (`comConfirmacao=true|false`) em `Retiradas`/relatório com coluna `Confirmação`/`Confirmacao` nas exportações XLSX/CSV; `face-engine` com `FACE_ENGINE_URL`/`FACE_ENGINE_NAME`/`FACE_ENGINE_MODEL_VERSION` e metadados no `/health`; CI com SQL Server de serviço para integração, script Node `pwa-camera-unit.mjs` (câmera/SW em sandbox) e e2e no stack dev (`fluxos-http` → `biometria-admin` → `entrega-online-biometria` com `face-engine` no compose)
- [x] Fechamento em código — circuit breaker formal no `HttpFaceBiometriaService` (`FaceEngine:CircuitBreaker*`: 5 falhas/30s, só transporte/5xx, meia-abertura, 4xx não abre); e2e Playwright `entrega-camera-falsa.spec.mjs` com câmera falsa (`--use-fake-device-for-media-stream`); coluna configurável `confirmado_por` ("Confirmado por") na ficha (DTO + `FichaService` + `FichaPdfGenerator` + editor `ficha-editor.js`, sem migration); CI publica `newwebepi-face-engine` no GHCR e roda o Playwright de câmera no job `smoke`; scripts `ct-complementar`/`bug015`/`bug017` corrigidos para honrar `EPI_BASE_A` e IDs dinâmicos do seed
- [x] Testes — unitários **119/119** (112 anteriores + 7 do circuit breaker); integração **27/27** (anteriores + ficha "Confirmado por" com retirada legada quando a coluna é habilitada no modelo); `dotnet ef migrations has-pending-model-changes` = **No changes**; Node `pwa-camera-unit.mjs` **0 falhas** (28 verificações); `biometria-admin.mjs` **26/26**; `entrega-online-biometria.mjs` **49/49**; Playwright `entrega-camera-falsa` **1/1** (chromium-1440); `fluxos-http` **0 falhas**, `ct-complementar` **34/34**, `bug015`/`bug016`/`bug017` **0 falhas**, `regressao-varredura` **39/39**, `regressao-webhooks` **13/13** — regressões rodadas em banco limpo com a flag desligada (o `regressao-webhooks` exige a flag desligada porque registra pela rota legada)

### Pendências operacionais (antes do rollout)
- [ ] Fase 0 campo: homologar modelo/engine com licença comercial + acurácia (óculos de proteção/capacete/iluminação) e substituir placeholder de `deploy/face-engine/main.py`; validar HTTPS/câmera em tablet Android real
- [ ] LGPD: revisar termo/versão, retenção, RIPD/DPO e fluxo de revogação/exclusão antes do piloto
- [ ] Piloto em uma empresa: ativar `ExigirConfirmacao`, monitorar aprovação/falsos negativos/fallback/latência e calibrar limiar

---

## Resumo do cronograma

| Etapa | Situação |
|---|---|
| 0 — Fundação, Docker, SQL Server | Validado no Docker + migrate do zero (prints CT-00 e OpenTelemetry pendentes) |
| 1 — Design System, Login, Shell | Validado via Playwright 15/15 com prints (CT-01-01/03/04/05/10); lockout/retorno/logout por comportamento padrão |
| 2 — Multi-tenant, Identity, RLS, Auditoria, AdminRC | RLS/imutabilidade/cross-tenant validados (integração 11/11 + bateria complementar); onboarding/2FA/logo pendentes de roteiro manual |
| 3 — Empresa, Níveis de Acesso, Usuários, Regras | Telas/regas exercitadas via HTTP (leitura); convite/e-mail e matriz fina pendentes |
| 4 — Organização + Importar/Exportar | CRUD base via HTTP; import/export completo pendente |
| 5 — Estoque | Entrada + bloqueio saldo negativo validados; ajuste/transferência/upload pendentes |
| 6 — Operação | Telas validadas via HTTP; uploads/magic bytes pendentes |
| 7 — Funcionários | Listagem/edição validadas; import/export/convite pendentes |
| 8 — Transações | Ciclo retirada/devolução/troca + qtd acima rejeitada validados via HTTP |
| 9 — Ficha + PDF | PDF individual/integração validados; lote ZIP e revisão visual pendentes |
| 10 — Relatórios | 5 relatórios acessíveis + filtro vazio validados; conferência vs banco pendente |
| 11 — Dashboard | KPIs presentes validados; conferência numérica vs banco pendente |
| 12 — Configurações complementares/API | Logs/API/CSRF validados via HTTP; notificações/webhooks reais pendentes |
| 13 — Hardening, CI/CD, Deploy, Aceite | Gate PASS em 17/12/2026 (build/unit/integração/vulneráveis/smoke/E2E); VPS/restore pendentes |

---

## O que já foi feito

### Infraestrutura e código
- [x] Solution com projetos Domain, Application, Infrastructure, Web, Tests.Unit, Tests.Integration (`NewWebEpi.slnx`)
- [x] `Directory.Build.props`, `.editorconfig`, `.gitignore`, `.dockerignore`
- [x] Domain: entidades, enums, `ITenantEntity`, `ISoftDeletable`, `EntityBase`
- [x] Application: DTOs, abstrações, validadores FluentValidation (`Validators.cs`), regras (`Rules.cs`), permissões
- [x] Infrastructure: `AppDbContext` com Global Query Filters (tenant + soft delete), interceptors (auditoria, soft delete, `EmpresaId`, `SESSION_CONTEXT`), `SqlSeguranca` (RLS + triggers), serviços de estoque, transações, fichas, notificações, exportação/importação, e-mail, tokens, storage, PDF QuestPDF, jobs Hangfire, seed
- [x] Web: 14 controllers, 64 views Razor, middlewares (tenant por subdomínio, segurança/CSP, exceção), Identity (lockout 5/15 min, senha forte, 2FA), rate limit de login e API, admin RC com rotas `[Route("admin")]`, API `/api/v1` somente leitura com Bearer
- [x] `wwwroot`: `css/app.css`, `js/app.js`, `js/ficha-editor.js`, libs locais (`htmx`, `alpine`, `chart.js`) — sem CDN
- [x] Health checks: `/health/live` e `/health/ready` (banco + storage)
- [x] `Program.cs` com `--migrate` e `--seed`
- [x] Migration `InitialCreate` aplicada (66 tabelas no banco, incluindo schema do Hangfire) com triggers `TR_AuditLogs_Imutavel` e `TR_MovimentacoesEstoque_Imutavel`
- [x] Seed: 2 empresas (A e B), AdminRC, usuários, 9 funcionários, 8 produtos, 15 retiradas, 2 modelos de ficha, 26 saldos com certificado
- [x] Job diário 03:00 (Hangfire) + dashboard `/hangfire` restrito ao AdminRC

### Views criadas (64 arquivos)
- [x] Account (Login, 2FA, Ativar2FA, TrocarSenha, EsqueciSenha, RedefinirSenha, Conta)
- [x] Admin (Login, TwoFactor, Index)
- [x] Home (Dashboard, Styleguide)
- [x] Shell e layouts (`_Layout`, `_AuthLayout`, `_AdminLayout`, `_Pager`, AcessoNegado, Catalogo/Index, Importar)
- [x] Produtos, Armazéns, Movimentações
- [x] Grupos, Treinamentos, Máquinas
- [x] Funcionários (Index, Editar, _Detalhes)
- [x] Retiradas, Devoluções, Trocas (Index, Nova, _Detalhes)
- [x] Relatórios (Index, RegistrosTreinamento, TempoUso)
- [x] Fichas (Index, Editor, Emitir, Lote, Emitidas) + FichasPublic/Verificar
- [x] Exportações/Index
- [x] Empresa, Níveis de Acesso, Usuários, Regras de Negócio
- [x] Notificações, Logs de Auditoria, Logs Operacionais
- [x] Integração de API (Index, Docs)

### Correções aplicadas
- [x] `Fmt`: exibição de datas em `America/Sao_Paulo` (overloads para `DateTimeOffset`)
- [x] `AuditSaveChangesInterceptor`: ordem de checagem corrigida (erro "ApiChave.ExcluidoEmUtc não encontrado")
- [x] QuestPDF: `FontRegistry` com fontes do sistema e fallback "Lato" (erro "Arial não disponível")
- [x] Seed: `CertificadoId` gravado em saldos, movimentações, retiradas, devoluções, trocas e empresa B
- [x] `AppDbContext`: navegações `Produto.Tamanhos`/`Certificados` corrigidas (removeu FK sombra)
- [x] Porta no container: `Urls` removido de `appsettings.Development.json` (vencia o `ASPNETCORE_URLS` e prendia o app em `localhost:5080` dentro do container); porta local 5080 preservada via `Properties/launchSettings.json` (`dotnet run`)
- [x] Correção da varredura (BUG-018..031): migration `DropAuditLogsEmpresaFk` (login AdminRC); redirects de Funcionários; autorização por setor fail-closed; desconto de trocas na elegibilidade; certificado na troca; bloqueio/resiliência de ficha; campos `bool` duplicados; filtros das exportações; limite R05 e switch R03; webhooks HMAC/retry/eventos/segredo; `/api/docs` com auth no tenant; PDF Letter/margens/datas; tamanho de vídeo; rate-limit por host+IP; recálculo com `PodeEditar`; coluna 2FA

### Testes já executados com sucesso
- [x] Build do projeto Web: 0 erros (14 avisos, incluindo `NU1903` System.Text.Json 11.0.0)
- [x] Banco recriado do zero com `--migrate --seed`
- [x] `ops/scripts/smoke.sh`: 0 falhas (health, login, dashboard, ~40 telas 200, `/hangfire` 403 para tenant, API sem chave 401, login empresa-b)
- [x] `tests/e2e/fluxos-http.mjs`: 0 falhas — login, retirada, devolução, troca, movimentação de entrada, salvar modelo de ficha no editor, PDF de teste, emissão de PDF, ficha em Emitidas + verificação pública + download, exportação XLSX em background (Hangfire) + download, chave de API + `/api/v1/produtos` 200 + rejeição em empresa-b 401, isolamento da empresa-b
- [x] Testes unitários xUnit (`tests/NewWebEpi.Tests.Unit/RegrasTests.cs`, `ValidatorsTests.cs`): **81/81 aprovados** — regras puras R02, R08, R09, R17 (CNPJ/CEP/UF), R18 (senha de dispositivo), senha web forte, slug, validators FluentValidation e matriz de permissões (24 entidades)
- [x] Etapa 0 no Docker: `deploy/Dockerfile` multi-stage (sdk 10 → aspnet 10, non-root `app` uid 1654, curl + libfontconfig1 p/ QuestPDF, volumes storage/keys), `docker-compose.dev.yml`/`prod.yml` validados (`config -q`), Caddyfiles dev/prod, `.env.example`, `README.md`, `.github/workflows/ci.yml` (build Release, unitários, GHCR por SHA, job smoke com stack dev)
- [x] Stack dev no Docker do zero: `migrate` one-shot exit 0 (schema + seed + RLS), `web` healthy, `/health/ready` 200 (DB + storage), container non-root; `ops/scripts/smoke.sh` **0 falhas** e `tests/e2e/fluxos-http.mjs` **0 falhas** contra a stack em container (inclui PDF QuestPDF no Linux)
- [x] Rodada de testes 17/12/2026 ~03:11–03:23: build Release 0 erros · unitários 81/81 · integração 11/11 (banco `NewWebEpiTests` recriado) · vulneráveis 0 · EF "No changes" · smoke 0 falhas · fluxos HTTP 0 falhas · Playwright CT-01 15/15 · bateria complementar CT-02..CT-12 **34/34** (`tests/e2e/ct-complementar.mjs`) · gate Etapa 13 PASS (`tests/evidence/etapa-13/RELATORIO.md`). Bugs da rodada: `bugs.md` BUG-011..014
- [x] Rodada de correção da varredura (17/12/2026): build Release 0 erros · unitários **87/87** · integração **15/15** (banco `NewWebEpiTests`) · `dotnet ef migrations has-pending-model-changes` = No changes · `tests/e2e/regressao-varredura.mjs` **39/39** · `tests/e2e/regressao-webhooks.mjs` **13/13** · `fluxos-http.mjs` 0 falhas · `ct-complementar.mjs` 34/34 · `bug015/016/017` PASS · verificação manual/banco: AdminRC login/auditoria, troca com certificado, ficha de funcionário soft-deleted, HMAC/retry dos webhooks. Bugs/correções: `bugs.md` BUG-018..031

---

## O que falta fazer (TODO)

### Testes unitários e de integração
- [x] Escrever testes unitários xUnit das regras puras (R02, R08, R09, R17, R18) e validadores — 81 testes verdes; regras dependentes de banco (R01, R03–R07, R10–R16, R19–R22) seguem para os testes de integração
- [x] Testes de integração com Testcontainers.MsSql (+ `NEWWEBEPI_TEST_CONNSTR` p/ container existente) — 11/11 PASS em 17/12/2026
- [x] Teste-guarda de RLS por reflexão (todas as tabelas tenant com FILTER + BLOCK) — 46 policies validadas em `sys.security_predicates`
- [x] Teste de imutabilidade: `UPDATE`/`DELETE` negados em `AuditLogs` e `MovimentacoesEstoque`
- [x] Teste cross-tenant (lista, URL direta, POST e SQL direto com `SESSION_CONTEXT`)
- [x] Teste de concorrência de estoque (última unidade: 1 sucesso/1 erro, sem saldo negativo)
- [x] Teste de integração do PDF (bytes `%PDF-`, PNG via `GenerateImages`, emissão registrada em `FichasEmitidas`)
- [x] `dotnet ef migrations has-pending-model-changes` = "No changes" (validado via CLI)

### Etapa 0 — Fundação e deploy
- [x] `.env.example`
- [x] `README.md`
- [x] `deploy/Dockerfile` multi-stage (sdk 10 → aspnet 10, non-root, curl, `/var/lib/webepi/storage` e `/keys`)
- [x] `deploy/docker-compose.dev.yml` e `deploy/docker-compose.prod.yml` (mssql Express 1800 MB, migrate one-shot, web, caddy, perfil test com mailpit; prod sem portas no web/mssql)
- [x] `deploy/Caddyfile.dev` e `deploy/Caddyfile.prod` (TLS + headers de segurança)
- [x] `.github/workflows/ci.yml` (build Release, testes, vulneráveis, GHCR por SHA, smoke com SQL Server real)
- [ ] OpenTelemetry (opcional no plano)
- [~] Executar CT-00-01 a CT-00-06 — validados via CLI em 17/12/2026 (migrate do zero exit 0, `/health/ready` 200, non-root, smoke + fluxos HTTP 0 falhas no container); faltam prints formais e CT-00-06 (workflow roda após `git push`)

### Etapa 1 — Design System, Login e Shell
- [x] Revisão visual com prints: login dark/light, mobile 390×844, shell, styleguide — Playwright 15/15 (CT-01-01/03/04/05/10) com prints em `tests/evidence/etapa-01/` (reexecutado em 17/12/2026 ~03:19)
- [~] Validar tema persistente sem flash (persistência `epi_tema` comprovada), erro inline (comprovado); lockout de 5 falhas, retorno ao destino após login, logout + botão voltar — por comportamento padrão do Identity/cookie (lockout exercitado indiretamente na rodada, BUG-009/012); roteiro manual dedicado pendente (CT-01-06/07/08)
- [~] Validar menu completo e navegação (Dashboard, Organização, Estoque, Operações, Transações, Relatórios, Fichas, Configurações) — navegação principal coberta por smoke (~40 telas 200) + bateria complementar; CT-01-09 (teclado/ESC/foco) pendente de revisão manual. BUG-016 (17/12/2026 ~03:58–04:13): sidebar marcava todos os itens de Relatórios/Fichas como ativos (chave de navegação compartilhada) — corrigido p/ chave por item; reteste `tests/e2e/bug016-sidebar-active.mjs` 0 falhas (ver `bugs.md`)

### Etapa 2 — Multi-tenant, Identity, RLS, Auditoria e AdminRC
- [~] Testar login AdminRC (`admin@adminrc.local`), criar empresa + primeiro AdminEmpresa, desativar empresa — host raiz/admin validado na bateria complementar (não expõe shell do tenant); onboarding completo + desativação pendentes de roteiro manual
- [ ] Testar 2FA obrigatório (ativar, login com código) e troca de senha provisória — pendente (seed local usa `Requer2FA=false`)
- [ ] Testar upload/download de logo e arquivo (chave sem PII, acesso autenticado) — pendente de roteiro manual
- [x] Testar host desconhecido → não vaza tenant (tenant desconhecido não expõe empresa-a) — bateria complementar CT-02-01 PASS
- [x] Concluir testes RLS/cross-tenant/imutabilidade — integração 11/11 (guarda 46 tabelas, cross-tenant EF+SQL, imutabilidade) + bateria complementar CT-02-04 PASS (ID empresa-a em host empresa-b → 404/403; lista isolada)

### Etapa 3 — Empresa, Níveis de Acesso, Usuários e Regras de Negócio
- [~] Testar edição da empresa, validações de CNPJ/CEP/UF, logo no shell/login — leitura de `/empresa` validada (200 com CNPJ) na bateria complementar; edição/validações/logo pendentes de roteiro
- [~] Testar níveis de acesso (criar, excluir com membros, permissões e setores aplicados em menu/rota/POST) — telas acessíveis via smoke; matriz fina/menu/POST pendente
- [ ] Testar convite e redefinição de senha com e-mail real (Mailpit) — pendente (requer Mailpit/SMTP)
- [~] Testar regras de negócio (3 switches + parâmetros) e auditoria — leitura de `/regras-negocio` validada (200 com switches); persistência/auditoria pendentes

### Etapa 4 — Organização + Importar/Exportar
- [~] Testar CRUD de Setores, Funções e Centros de Custo via HTTP/UI — listagens validadas (200) na bateria complementar; CRUD completo pendente
- [ ] Testar exportação XLSX/CSV `;`/CSV `,` com filtros — parcialmente via exportação em background de Retiradas (fluxos-http); catálogos pendentes
- [ ] Testar importação (modelo, dry-run, modos Criar/Atualizar/Criar-Atualizar, erros por linha, limite 10 MB) — pendente
- [x] Testar unicidade por empresa (empresa A × empresa B) — isolamento A×B validado (listas + API 401 cross-tenant) na bateria complementar e fluxos-http

### Etapa 5 — Estoque
- [x] BUG-015 (17/12/2026 ~03:45–03:52): salvar produto com imagem redirecionava p/ `/produtos/{id}` (404) — corrigido p/ `/produtos/detalhe/{id}` também em Armazéns/Grupos/Treinamentos/Máquinas; reteste `tests/e2e/bug015-produto-imagem.mjs` 0 falhas (ver `bugs.md`)
- [x] BUG-017 (17/12/2026 ~09:52–09:58, melhoria UX): miniaturas da lista de Produtos 38px → 68px (~80% maiores, escopo `.produtos-lista`) p/ identificar o EPI; reteste `tests/e2e/bug017-produtos-thumb.mjs` (68×68px) + print em `tests/evidence/etapa-05/` (ver `bugs.md`)
- [~] Testar ajuste e transferência entre armazéns via HTTP/UI — entrada validada (fluxos-http); ajuste/transferência pendentes
- [~] Testar criação/edição de produto, tamanhos, certificados e upload de imagem (magic bytes/tamanho) — leitura de produtos validada; CRUD/upload pendentes
- [ ] Testar bloqueio de exclusão com vínculo/estoque — pendente
- [~] Testar badges Sem estoque / Estoque baixo / normal — conferência visual pendente (regras R08 cobertas por testes unitários)
- [x] Testar exportação de Produtos/Estoque/Movimentação — exportação XLSX em background + download validados (fluxos-http); demais formatos pendentes de conferência fina

### Etapa 6 — Operação
- [~] Testar CRUD de grupos e regras de produtos/treinamentos — listagens validadas (200); grupo com nome vazio rejeitado na bateria complementar; regras completas pendentes
- [ ] Testar uploads de treinamento (PDF, MP4/WebM) e rejeição de arquivo inválido/grande — pendente
- [~] Testar máquinas, canais e logs operacionais — listagem validada (200); canais/logs finos pendentes
- [ ] Testar exportação/importação de grupos — pendente

### Etapa 7 — Funcionários
- [~] Testar criar/editar funcionário (3 abas), matrícula duplicada, senha de dispositivo (R18) — listagem + edição (200) validadas; duplicidade/R18 por unitários (R18) e roteiro pendente
- [~] Testar filtros do drawer, detalhes, exclusão bloqueada com histórico — detalhe via drawer/edição validado; exclusão bloqueada pendente (ver BUG-013)
- [ ] Testar acesso web com convite e login — pendente (Mailpit)
- [ ] Testar tamanhos fixados, exceções e bloqueio de itens (limite 10) — pendente
- [ ] Testar importação/exportação de funcionários — pendente

### Etapa 8 — Transações
- [~] Testar autorização de supervisor + motivo (R03) e captura automática de tamanho (R04) — ciclo principal validado via fluxos-http; R03/R04 finos pendentes
- [x] Testar devolução bloqueada quando não permite devolução (R07) e quantidade acima da retirada — quantidade acima rejeitada na bateria complementar (CT-08); R07 por regra/serviço
- [~] Testar filtros, drawers e chips das 3 listagens — relatórios das 3 transações acessíveis (200); filtros finos pendentes
- [~] Testar exportações 50.000, CSV Legado e job em background de Retiradas — job em background + XLSX validados (fluxos-http); 50k/legado pendentes
- [ ] Testar permissões (só visualizar, setor restrito) e auditoria das operações — pendente (matriz unitária cobre permissões base)
- [ ] Testar cancelamento de retirada/estorno, se aplicável — pendente

### Etapa 9 — Ficha + PDF
- [~] Testar lote ZIP de fichas (job Hangfire, progresso, ZIP com PDFs + relatório) — tela de lote acessível (200) na bateria complementar; lote completo pendente
- [x] Validar PDF por texto e inspecionar visualmente em PNG — integração do PDF (bytes `%PDF-`, PNG via `GenerateImages`, emissão registrada) PASS (11/11); individual via fluxos-http PASS
- [ ] Testar variações do modelo (colunas ocultas, agrupado/mesclado, paisagem) — pendente
- [~] Validar editor de ficha no navegador (reordenar, adicionar/remover seções, preview ao vivo, drawer de configurações) — salvar via HTTP + teste-PDF validados (fluxos-http); UX do editor pendente
- [~] Testar regras de modelo padrão e exclusão com fichas emitidas — modelo localizado; POST sem antiforgery não exclui (bateria complementar); regras finas pendentes
- [~] Testar permissões e auditoria da emissão — emissão auditada por construção; roteiro pendente

### Etapa 10 — Relatórios
- [~] Conferir os 5 relatórios contra o banco (Retiradas, Devoluções, Trocas, Registros de Treinamento, Tempo de Uso) — os 5 acessíveis (200) na bateria complementar; conferência numérica vs banco pendente
- [~] Testar filtros, limpar tudo, estados vazios e paginação — filtro sem resultado (200) validado; demais pendentes
- [~] Testar exportações e recálculo do Tempo de Uso ("Atualizado em") — exportação em background validada (fluxos-http); recálculo pendente
- [ ] Testar restrição por setor — pendente

### Etapa 11 — Dashboard
- [~] Conferir KPIs e 3 gráficos contra o banco — dashboard com KPIs validado (CT-11, bateria complementar); conferência numérica pendente
- [~] Testar empresa sem dados, dark/light, mobile e usuário restrito de setor — dark/light/mobile validados no CT-01 (Playwright); sem-dados/restrito pendentes

### Etapa 12 — Configurações complementares
- [ ] Testar notificações reais via MailKit/Mailpit (estoque baixo, tempo de uso, dispositivo offline, erro de retirada) e retentativa — pendente (requer Mailpit/SMTP)
- [~] Testar filtros e drawer de Logs de Auditoria e Logs Operacionais + exportação — telas acessíveis (200) na bateria complementar; filtros/exportação finos pendentes
- [ ] Testar webhooks: CRUD, assinatura HMAC-SHA256, retry via Hangfire e `WebhookEntregas` — pendente
- [~] Testar API: IP fora da allowlist (403), chave expirada/revogada (401), paginação, endpoints de documentos — sem chave (401) e chave cross-tenant (401) validados (fluxos-http + bateria complementar); allowlist/expirada/paginação finos pendentes
- [x] Testar `/api/docs` e OpenAPI (restrito em produção) — `/api/docs` autenticado (200) validado na bateria complementar; restrição em produção por configuração

### Etapa 13 — Hardening, CI/CD, Deploy LocalWeb e aceite final
- [x] Revisão OWASP básica (XSS, CSRF, IDOR/cross-tenant, uploads, headers CSP/HSTS, cookies) — por evidências automatizadas: RLS/cross-tenant/imutabilidade testados em SQL Server real (`SegurancaTests`); headers no Caddyfile.prod + `SecurityHeadersMiddleware`; antiforgery global
- [x] `dotnet list package --vulnerable` = 0 — `System.Text.Json 11.0.1` forçado em Web/Infrastructure (GHSA-jhxf-6qff-p2jg, GHSA-mr7c-36pq-2g89)
- [x] Testes de integração SQL Server real (Testcontainers/`NEWWEBEPI_TEST_CONNSTR`): **11/11 PASS** — guarda RLS (46 tabelas), cobertura modelo×RLS, imutabilidade, cross-tenant EF+SQL, concorrência de estoque, PDF; `has-pending-model-changes` = No changes
- [ ] Revisão de performance (índices, N+1, paginação) e teste de carga leve — índices por `EmpresaId` já modelados; carga formal pendente (backlog)
- [ ] Acessibilidade básica (teclado, foco, contraste, labels) — labels/ARIA presentes nas views; auditoria formal pendente (backlog)
- [x] `deploy/scripts/hardening-vps.sh` (ufw 22/80/443, fail2ban, SSH só chave, Docker com rotação de log)
- [x] `deploy/scripts/deploy-vps.sh` (backup → pull → migrate → health → caddy; rollback por tag)
- [x] `deploy/scripts/backup-db-e-arquivos.sh` (CHECKSUM + VERIFYONLY + SHA-256, retenção 30d, offsite rclone opcional) e `deploy/scripts/monitoramento.sh` (health/disco/banco/teto Express/TLS + webhook)
- [x] `deploy/scripts/criar-login-aplicacao.sh` (logins `webepi_app`/`webepi_migracao` com verificação `IS_SRVROLEMEMBER`)
- [ ] Teste de backup e restore em ambiente limpo — roteiro pronto em `docs/RUNBOOK-DEPLOY.md`; execução na VPS/homologação pendente
- [x] E2E Playwright em navegador (Chromium 1440×900, 1366×768 e 390×844) — **15/15 PASS** (Etapa 1) com evidências em `tests/evidence/etapa-01/`; smoke + fluxos HTTP 0 falhas contra a stack dev
- [x] `ops/scripts/gate.sh`
- [x] Documentação: `docs/MANUAL-ADMINISTRADOR.md`, `docs/MANUAL-USUARIO.md`, `docs/RUNBOOK-DEPLOY.md`
- [x] `RELATORIO-FINAL.md` com evidências
- [x] Inicializar git e fazer commits/tags por etapa (`etapa-XX-concluida`) — ver histórico; CT-00-06 (GHCR por SHA) efetiva após o primeiro `git push` para `main`

---

## Pontos de atenção
- O app dev pode estar rodando em background na porta 5080; pare o processo antes de compilar (ele trava DLLs em `bin/Debug/net10.0`) — ver `bugs.md` BUG-011.
- Banco local de teste: container `newwebepi-mssql` em `127.0.0.1:14330`. Não usar o container `webepi-mssql` (porta 1433).
- Decisão de front: JavaScript vanilla em `app.js` e `ficha-editor.js`; HTMX e Alpine estão em `wwwroot/lib`, mas não são usados nas telas atuais.
- Seeds têm `Requer2FA=false` para facilitar testes locais.
- Baterias HTTP consecutivas podem disparar rate-limit de login (429) + lockout (5/15 min) — resetar `AccessFailedCount`/`LockoutEnd` e aguardar a janela entre baterias (ver `bugs.md` BUG-012).
- Rodada de testes 17/12/2026 ~03:11–03:23: build/unitários/integração/EF/smoke/fluxos/Playwright/bateria complementar/gate — todos PASS (detalhes em `bugs.md` e `tests/evidence/etapa-13/RELATORIO.md`). Pendências formais restantes: prints manuais por tela (Etapas 2–12), lote ZIP de fichas, notificações/webhooks com Mailpit, importações, e go-live na VPS com restore comprovado.
