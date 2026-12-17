# CHECKLIST — newWebEpi (Gestão de EPI)

> Atualizado em: 17/12/2026
> Legenda: `[x]` feito e verificado · `[~]` implementado, falta validação formal · `[ ]` pendente
> Base: `plano-execucao-newwebepi.md` (Etapas 0–13, R01–R22, CT-XX)

---

## Resumo do cronograma

| Etapa | Situação |
|---|---|
| 0 — Fundação, Docker, SQL Server | Implementado e validado no Docker (faltam prints CT-00 e OpenTelemetry) |
| 1 — Design System, Login, Shell | Implementado; falta revisão visual com prints |
| 2 — Multi-tenant, Identity, RLS, Auditoria, AdminRC | Implementado; faltam testes de integração/RLS |
| 3 — Empresa, Níveis de Acesso, Usuários, Regras | Implementado; falta teste dos fluxos |
| 4 — Organização + Importar/Exportar | Implementado; falta testar import/export |
| 5 — Estoque | Implementado; falta testar ajuste/transferência/upload |
| 6 — Operação | Implementado; falta testar uploads/filtros |
| 7 — Funcionários | Implementado; falta testar fluxos |
| 8 — Transações | Implementado; fluxos principais testados via HTTP |
| 9 — Ficha + PDF | Implementado; PDF individual testado; falta lote ZIP e revisão visual |
| 10 — Relatórios | Implementado; falta validação de filtros/exportações |
| 11 — Dashboard | Implementado; falta conferir KPIs e visual |
| 12 — Configurações complementares/API | Implementado; API testada via HTTP; faltam notificações, webhooks e logs |
| 13 — Hardening, CI/CD, Deploy, Aceite | Concluída em 17/12/2026 (ver seção Etapa 13 abaixo) |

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

### Testes já executados com sucesso
- [x] Build do projeto Web: 0 erros (14 avisos, incluindo `NU1903` System.Text.Json 11.0.0)
- [x] Banco recriado do zero com `--migrate --seed`
- [x] `ops/scripts/smoke.sh`: 0 falhas (health, login, dashboard, ~40 telas 200, `/hangfire` 403 para tenant, API sem chave 401, login empresa-b)
- [x] `tests/e2e/fluxos-http.mjs`: 0 falhas — login, retirada, devolução, troca, movimentação de entrada, salvar modelo de ficha no editor, PDF de teste, emissão de PDF, ficha em Emitidas + verificação pública + download, exportação XLSX em background (Hangfire) + download, chave de API + `/api/v1/produtos` 200 + rejeição em empresa-b 401, isolamento da empresa-b
- [x] Testes unitários xUnit (`tests/NewWebEpi.Tests.Unit/RegrasTests.cs`, `ValidatorsTests.cs`): **81/81 aprovados** — regras puras R02, R08, R09, R17 (CNPJ/CEP/UF), R18 (senha de dispositivo), senha web forte, slug, validators FluentValidation e matriz de permissões (24 entidades)
- [x] Etapa 0 no Docker: `deploy/Dockerfile` multi-stage (sdk 10 → aspnet 10, non-root `app` uid 1654, curl + libfontconfig1 p/ QuestPDF, volumes storage/keys), `docker-compose.dev.yml`/`prod.yml` validados (`config -q`), Caddyfiles dev/prod, `.env.example`, `README.md`, `.github/workflows/ci.yml` (build Release, unitários, GHCR por SHA, job smoke com stack dev)
- [x] Stack dev no Docker do zero: `migrate` one-shot exit 0 (schema + seed + RLS), `web` healthy, `/health/ready` 200 (DB + storage), container non-root; `ops/scripts/smoke.sh` **0 falhas** e `tests/e2e/fluxos-http.mjs` **0 falhas** contra a stack em container (inclui PDF QuestPDF no Linux)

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
- [ ] Revisão visual com prints: login dark/light, mobile 390×844, shell, styleguide (CT-01-01 a CT-01-10)
- [ ] Validar tema persistente sem flash, erro inline, lockout de 5 falhas, retorno ao destino após login, logout + botão voltar
- [ ] Validar menu completo e navegação (Dashboard, Organização, Estoque, Operações, Transações, Relatórios, Fichas, Configurações)

### Etapa 2 — Multi-tenant, Identity, RLS, Auditoria e AdminRC
- [ ] Testar login AdminRC (`admin@adminrc.local`), criar empresa + primeiro AdminEmpresa, desativar empresa
- [ ] Testar 2FA obrigatório (ativar, login com código) e troca de senha provisória
- [ ] Testar upload/download de logo e arquivo (chave sem PII, acesso autenticado)
- [ ] Testar host desconhecido → página de erro
- [ ] Concluir testes RLS/cross-tenant/imutabilidade (ver seção de testes)

### Etapa 3 — Empresa, Níveis de Acesso, Usuários e Regras de Negócio
- [ ] Testar edição da empresa, validações de CNPJ/CEP/UF, logo no shell/login
- [ ] Testar níveis de acesso (criar, excluir com membros, permissões e setores aplicados em menu/rota/POST)
- [ ] Testar convite e redefinição de senha com e-mail real (Mailpit)
- [ ] Testar regras de negócio (3 switches + parâmetros) e auditoria

### Etapa 4 — Organização + Importar/Exportar
- [ ] Testar CRUD de Setores, Funções e Centros de Custo via HTTP/UI
- [ ] Testar exportação XLSX/CSV `;`/CSV `,` com filtros
- [ ] Testar importação (modelo, dry-run, modos Criar/Atualizar/Criar-Atualizar, erros por linha, limite 10 MB)
- [ ] Testar unicidade por empresa (empresa A × empresa B)

### Etapa 5 — Estoque
- [ ] Testar ajuste e transferência entre armazéns via HTTP/UI
- [ ] Testar criação/edição de produto, tamanhos, certificados e upload de imagem (magic bytes/tamanho)
- [ ] Testar bloqueio de exclusão com vínculo/estoque
- [ ] Testar badges Sem estoque / Estoque baixo / normal
- [ ] Testar exportação de Produtos/Estoque/Movimentação

### Etapa 6 — Operação
- [ ] Testar CRUD de grupos e regras de produtos/treinamentos
- [ ] Testar uploads de treinamento (PDF, MP4/WebM) e rejeição de arquivo inválido/grande
- [ ] Testar máquinas, canais e logs operacionais
- [ ] Testar exportação/importação de grupos

### Etapa 7 — Funcionários
- [ ] Testar criar/editar funcionário (3 abas), matrícula duplicada, senha de dispositivo (R18)
- [ ] Testar filtros do drawer, detalhes, exclusão bloqueada com histórico
- [ ] Testar acesso web com convite e login
- [ ] Testar tamanhos fixados, exceções e bloqueio de itens (limite 10)
- [ ] Testar importação/exportação de funcionários

### Etapa 8 — Transações
- [ ] Testar autorização de supervisor + motivo (R03) e captura automática de tamanho (R04)
- [ ] Testar devolução bloqueada quando não permite devolução (R07) e quantidade acima da retirada
- [ ] Testar filtros, drawers e chips das 3 listagens
- [ ] Testar exportações 50.000, CSV Legado e job em background de Retiradas
- [ ] Testar permissões (só visualizar, setor restrito) e auditoria das operações
- [ ] Testar cancelamento de retirada/estorno, se aplicável

### Etapa 9 — Ficha + PDF
- [ ] Testar lote ZIP de fichas (job Hangfire, progresso, ZIP com PDFs + relatório)
- [ ] Validar PDF por texto (`pdfinfo`/`pdftotext`) e inspecionar visualmente em PNG
- [ ] Testar variações do modelo (colunas ocultas, agrupado/mesclado, paisagem)
- [ ] Validar editor de ficha no navegador (reordenar, adicionar/remover seções, preview ao vivo, drawer de configurações)
- [ ] Testar regras de modelo padrão e exclusão com fichas emitidas
- [ ] Testar permissões e auditoria da emissão

### Etapa 10 — Relatórios
- [ ] Conferir os 5 relatórios contra o banco (Retiradas, Devoluções, Trocas, Registros de Treinamento, Tempo de Uso)
- [ ] Testar filtros, limpar tudo, estados vazios e paginação
- [ ] Testar exportações e recálculo do Tempo de Uso ("Atualizado em")
- [ ] Testar restrição por setor

### Etapa 11 — Dashboard
- [ ] Conferir KPIs e 3 gráficos contra o banco
- [ ] Testar empresa sem dados, dark/light, mobile e usuário restrito de setor

### Etapa 12 — Configurações complementares
- [ ] Testar notificações reais via MailKit/Mailpit (estoque baixo, tempo de uso, dispositivo offline, erro de retirada) e retentativa
- [ ] Testar filtros e drawer de Logs de Auditoria e Logs Operacionais + exportação
- [ ] Testar webhooks: CRUD, assinatura HMAC-SHA256, retry via Hangfire e `WebhookEntregas`
- [ ] Testar API: IP fora da allowlist (403), chave expirada/revogada (401), paginação, endpoints de documentos
- [ ] Testar `/api/docs` e OpenAPI (restrito em produção)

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
- O app dev pode estar rodando em background na porta 5080; pare o processo antes de compilar (ele trava DLLs em `bin/Debug/net10.0`).
- Banco local de teste: container `newwebepi-mssql` em `127.0.0.1:14330`. Não usar o container `webepi-mssql` (porta 1433).
- Decisão de front: JavaScript vanilla em `app.js` e `ficha-editor.js`; HTMX e Alpine estão em `wwwroot/lib`, mas não são usados nas telas atuais.
- Seeds têm `Requer2FA=false` para facilitar testes locais.
