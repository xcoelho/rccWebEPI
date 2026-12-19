# Plano de Execução — Sistema Web de Gestão de EPI (`newWebEpi`)

> **Base atualizada a partir de:** prints do concorrente (`newWebEpi\exemplos\concorrente`), layout/login de `newWebEpi\exemplos\index.html` e características técnicas de `D:\Projetos IA\webEPI` (banco SQL Server 2022 Express, multi-tenancy por `EmpresaId` + RLS, stack .NET 10, Docker/Caddy e plano **Locaweb Servidor VPS 8 GB Linux**).
> **Regra de ouro do projeto:** nenhuma etapa inicia antes do Gate da etapa anterior aprovado (build, testes, evidências e revisão visual 100%).

---

## 1. Escopo, referências e premissas

### 1.1 Referências
- **`exemplos\concorrente\**` (96 prints — SmartEPI Console):** referência funcional, telas, campos, filtros, relatórios e UX.
- **`exemplos\index.html`:** aproveitar **somente** o sistema visual — tokens de cor, tema claro/escuro persistido, login em 2 painéis, shell sidebar + topbar, cards/KPIs, tabelas, filtros, modais, drawers, toasts, chips/badges, paginação, responsividade e CSS de impressão. **Descartar** todo o domínio RC Cavalcanti (dados, PGR, ASO, pedidos, matriz, laudos, JS/estado demo, branding, `rc_cavalcanti_tema`, credenciais demo). O markup/CSS é portado para Razor Views/Partials e o JS reescrito com HTMX/Alpine.js (stack travada do `webEPI`).
- **`D:\Projetos IA\webEPI`:** referência obrigatória de banco, tenancy, segurança, Docker e deploy.

### 1.2 Escopo funcional (menu espelhando o concorrente)
- **Dashboard** — KPIs (Retiradas hoje/semana/mês, Funcionários, Máquinas, Produtos) + gráficos (Retiradas por Dia, Produtos Mais Retirados, Resultado das Retiradas).
- **Organização** — Setores, Centros de Custo, Funções, Funcionários.
- **Estoque** — Produtos, Armazéns, Saldos e Movimentações.
- **Operações** — Grupos, Máquinas, Treinamentos. *(“Software” fica fora do MVP: sem prints e sem requisito.)*
- **Relatórios** — Retiradas, Devoluções, Trocas, Registros de Treinamento, Tempo de Uso de EPI.
- **Configurações** — Modelos de Ficha, Níveis de Acesso Web, Integração de API, Notificações, Config. da Empresa, Regras de Negócio, Logs de Auditoria, Logs Operacionais.

### 1.3 Adaptações obrigatórias (não existem nos prints, mas o sistema web precisa)
- Telas de **Registrar Retirada / Devolução / Troca** (no concorrente as transações vêm de máquinas/app desktop).
- **Entrada, ajuste e transferência de estoque** (no concorrente o estoque espelha máquinas).
- **Usuários web**, convite/redefinição de senha e **AdminRC** (onboarding de empresas e primeiro `AdminEmpresa`), herdados do modelo `webEPI`.
- **Máquinas:** cadastro, canais, status e logs operacionais mantidos pela web; telemetria real fica pronta para agente/API futuro. Sem hardware no MVP.
- **Unidades** (existentes no `webEPI`) **não** fazem parte do escopo: o local é `Armazem` (Ponto de Entrega/Estoque), como nos prints.
- PGR, ASO, eSocial, CIPA, Brigada, LTCAT, fornecedores e demais módulos do `webEPI` **não** entram neste produto.

### 1.4 Premissas
- **SaaS multi-tenant por subdomínio** (`{slug}.{dominio_base}`), com `EmpresaId` em toda tabela tenant, Global Query Filters e RLS no SQL Server (igual ao `webEPI`). Host raiz/`admin.` = área `AdminRC` (global).
- **Plano LocalWeb:** **Locaweb — Servidor VPS 8 GB Linux (4 vCPU / 200 GB SSD)**, Ubuntu 24.04 LTS, Docker + Compose v2, DNS raiz + wildcard para os subdomínios de tenant.
- **Idioma:** pt-BR. **Banco:** SQL Server 2022 Express (`MSSQL_PID=Express`, `MSSQL_MEMORY_LIMIT_MB=1800`, teto de 10 GB por banco). **Datas:** UTC no banco, exibição `America/Sao_Paulo` (configurável).

---

## 2. Stack, arquitetura e infraestrutura (herdadas do `webEPI`)

### 2.1 Stack travada
| Camada | Tecnologia | Restrições |
|---|---|---|
| Runtime/Web | .NET 10 LTS (`net10.0`), ASP.NET Core **MVC + Razor Views** | **Proibido Blazor Server**; sem MediatR |
| Interatividade | HTMX + Alpine.js + CSS próprio (tokens do `index.html`) | Bibliotecas em `wwwroot/lib` (sem CDN) |
| ORM/Banco | EF Core 10 + `Microsoft.EntityFrameworkCore.SqlServer` + SQL Server 2022 Express | **Proibido Npgsql e EF InMemory** |
| Validação | FluentValidation | `ProblemDetails` nas respostas |
| PDF | **QuestPDF** (Community) | Ficha de EPI, relatórios em PDF, ZIP em lote |
| Excel/CSV | **ClosedXML** (MIT) + CSV próprio (`;` e `,`, UTF-8 BOM) | **Proibido EPPlus** |
| QR Code | QRCoder | Código de verificação da ficha |
| Jobs | **Hangfire** (SQL Server) dentro do `web` | Dashboard restrito a `AdminRC` + 2FA |
| Logs/Telemetria | Serilog + OpenTelemetry | Zero PII em logs (mascaramento) |
| E-mail | MailKit SMTP autenticado (587 STARTTLS / 465 SSL) | Porta 25 é bloqueada na VPS |
| Auth | ASP.NET Core Identity customizado + 2FA | Lockout e unicidade por tenant |
| Proxy/TLS | Caddy 2 | TLS Let's Encrypt; só 80/443 públicos |
| Testes | xUnit, `Testcontainers.MsSql`, Respawn, Microsoft.Playwright | SQL Server real em container; **proibido InMemory** |
| Imagens/CI | GitHub Actions + GHCR (`ghcr.io/<owner>/newwebepi:<sha>` e `:latest`) | Smoke com SQL Server real + `--migrate` + `/health/ready` |

### 2.2 Containers (produção e teste)
```
caddy (80/443, TLS)  →  web (:8080, .NET 10 + Hangfire)  →  mssql (2022-latest, Express, 1800 MB)
                              migrate (one-shot, --migrate, login DDL)
volumes: mssql-data, storage-data (/var/lib/webepi/storage), keys-data (/var/lib/webepi/keys), web-logs, caddy-data/config
```
- `web` sem portas públicas (apenas rede interna), non-root, `no-new-privileges`, `cap_drop: ALL`, `AllowedHosts` = domínio base + `*.domínio`.
- `migrate` roda com `webepi_migracao` (`db_owner`, só migrations); `web` usa `webepi_app` (`db_datareader` + `db_datawriter` + `EXECUTE`, sem DDL). `MigrarNoStartup=false` em produção; `web` só sobe após `migrate` concluir com sucesso.
- DataProtection em volume nomeado (`keys-data`) — sem isso todo deploy desloga usuários.
- Arquivos (logos, imagens de produto, PDFs de treinamento, fichas, exportações) **nunca** no SQL Server: `IFileStorageService` grava no volume local e espelha opcionalmente para bucket S3 privado (B2/R2), com chaves sem PII: `{empresaId:N}/{ano}/{mes}/{tipo}/{guid:N}.{ext}`; download só por controller autorizado.

### 2.3 Estrutura de solution e pastas
```
NewWebEpi.sln
src/NewWebEpi.Domain/          # Entities, Enums, Rules (ITenantEntity, ISoftDeletable, EntityBase)
src/NewWebEpi.Application/     # Features/*, Abstractions (ITenantContext, ICurrentUser, IFileStorage, IPdfGenerator, IEmailSender), Validators
src/NewWebEpi.Infrastructure/  # Persistence (AppDbContext, Configurations, Interceptors, Migrations, SqlScripts RLS, Seed), Identity, Storage, Pdf (QuestPDF), Excel, Email, Jobs (Hangfire), Logging
src/NewWebEpi.Web/             # Controllers, Areas/AdminRc, Middleware, Views, ViewModels, wwwroot (css/js/lib), Dockerfile, Program.cs
tests/NewWebEpi.Tests.Unit/
tests/NewWebEpi.Tests.Integration/   # Testcontainers.MsSql + Respawn
tests/e2e/                           # Playwright + evidências (prints/PDFs)
deploy/  (docker-compose.dev.yml, docker-compose.prod.yml, Caddyfile.dev/prod, Dockerfile, scripts/)
docs/    (este plano + evidências por etapa)
```
- Áreas: `AdminRc` (global), `Empresa` (tenant). Middleware `TenantResolutionMiddleware` resolve `slug` pelo host e popula `ITenantContext`; `SecurityHeadersMiddleware`; `ExceptionHandlingMiddleware`.

### 2.4 Plano LocalWeb (VPS 8 GB Linux — 4 vCPU / 200 GB SSD, Ubuntu 24.04 LTS)
- **Provisionamento:** VPS Locaweb 8 GB; Ubuntu 24.04 LTS; usuário admin; SSH só por chave; DNS `sistema.seudominio.com.br` + `*.sistema.seudominio.com.br` → IP da VPS.
- **Hardening (`deploy/scripts/hardening-vps.sh`):** `ufw` (22/80/443), `fail2ban` SSH (5 tentativas/10 min), `unattended-upgrades`, desliga login por senha/root/X11/agent forwarding, Docker daemon com rotação de log (20 MB × 5) e `live-restore`.
- **Implantação (`deploy/scripts/deploy-vps.sh`):** 1) backup do banco (`BACKUP DATABASE ... WITH CHECKSUM` + `RESTORE VERIFYONLY` + SHA-256) e do volume de arquivos; 2) pull da imagem por tag SHA; 3) `migrate` one-shot; 4) sobe `web` e exige `/health/ready` 200; 5) `caddy --no-deps`; 6) rollback = subir tag anterior.
- **Backup (`backup-db-e-arquivos.sh`):** cron diário 02:00 UTC, lock, retenção local 30 dias, cópia criptografada offsite via `rclone crypt` (B2/R2) obrigatória em produção, webhook de alerta. **RPO 24h / RTO 4h.** Teste de restore mensal em homologação com base anonimizada. Monitorar teto de 10 GB do Express.
- **Monitoramento (`monitoramento.sh`):** uptime `/health/ready`, disco, CPU, RAM, tamanho do banco, validade TLS, alertas por webhook.
- **SMTP:** Locaweb/Brevo 587/465 com SPF/DKIM; caixa de teste Mailpit só em dev/test.
- **Homologação:** VPS/Cloud separada (Locaweb Cloud) com massa fictícia/anonimizada; nunca copiar produção em claro.

---

## 3. Banco de dados — SQL Server 2022 Express (características herdadas do `webEPI`)

### 3.1 Convenções globais (obrigatórias)
1. **PK:** `Id uniqueidentifier NOT NULL` gerado na aplicação com `Guid.CreateVersion7()`.
2. **Tempo:** `DATETIMEOFFSET(7)` em UTC para timestamps operacionais/auditoria; `DATE` para datas civis.
3. **Quantidades:** `DECIMAL(18,4)` em estoque, entregas, devoluções e trocas (aceita frações); exibição inteira quando aplicável.
4. **Tenant:** toda tabela de negócio tem `EmpresaId uniqueidentifier NOT NULL` (FK `Empresas(Id)` `Restrict`); **todo índice e UNIQUE começa por `EmpresaId`** (nunca `Matricula` ou `Codigo` único global). Exceções globais deliberadas e documentadas: `Empresas.Slug`, `Empresas.Cnpj` e hashes de token/chave.
5. **Delete behavior:** padrão `ON DELETE NO ACTION` (`Restrict`); `Cascade` só em filhas puras sem referência externa.
6. **Soft delete:** `ExcluidoEmUtc` + `ExcluidoPorUsuarioId` nos cadastros; entidades com histórico bloqueiam exclusão e orientam inativar.
7. **Concorrência:** `rowversion` em `SaldosEstoque` e `Retiradas`; baixa de estoque atômica com `UPDATE ... WHERE Quantidade >= @qtd` + verificação de linhas afetadas.
8. **Ledger append-only:** `MovimentacoesEstoque` e `AuditLogs` não sofrem UPDATE/DELETE (permissão + trigger/RLS de bloqueio).
9. **RLS:** toda tabela `ITenantEntity` tem `FILTER PREDICATE` + `BLOCK PREDICATE (AFTER INSERT, AFTER UPDATE)` com `SESSION_CONTEXT('EmpresaId')`; teste por reflexão (`AppDbContext.Model.GetEntityTypes()` × `sys.security_predicates`).
10. **Auditoria:** `AuditLogs` append-only com `EmpresaId`, usuário (nome/e-mail snapshot), origem, ação, entidade, `DadosAntes`/`DadosDepois` JSON, IP, user-agent.
11. **Nomes:** tabelas e colunas em PascalCase (padrão `webEPI`), `nvarchar` para texto, `int` para enums de domínio, `char(14)` para CNPJ (somente dígitos).

### 3.2 Tabelas por módulo

**Core, tenancy e identidade**
| Tabela | Colunas principais |
|---|---|
| `Empresas` (raiz, sem `EmpresaId`) | Id, Slug (UX), RazaoSocial, NomeFantasia, Cnpj char(14) (UX), Logradouro, Numero, Complemento, Bairro, Cidade, Estado char(2), Cep char(8), LogoStorageKey, Ativo, CriadoEmUtc, AtualizadoEmUtc |
| `RegrasNegocio` | Id, EmpresaId (UX), RetiradaObrigatoria bit, BloqueioTamanhoPorFuncionario bit, CapturaAutomaticaTamanhos bit, JanelaAvisoVencimentoDias int (30), EstoqueBaixoPadrao decimal(18,4) (10), AtualizadoEmUtc, AtualizadoPorUsuarioId |
| `NiveisAcesso` | Id, EmpresaId, Nome, Descricao, TodosSetores bit, CriadoEmUtc, AtualizadoEmUtc, ExcluidoEmUtc (UX `EmpresaId, Nome` filtrado) |
| `NiveisAcessoSetores` | EmpresaId, NivelAcessoId, SetorId (PK composta) |
| `NiveisAcessoPermissoes` | EmpresaId, NivelAcessoId, Entidade, Visualizar bit, Editar bit (PK composta) |
| `AspNetUsers` (Identity custom) | Campos Identity + TipoEscopo int (1=Empresa, 3=AdminRC), EmpresaId nullable, FuncionarioId nullable, NomeExibicao, Requer2FA bit, DeveTrocarSenha bit, Ativo bit; `UserName` interno `"{EmpresaId:N}:{login}"` ou `"RC:{email}"`; índice único filtrado `(EmpresaId, NormalizedEmail)` |
| `TokensUsuario` | Id, EmpresaId, UsuarioId, Tipo int (convite/redefinição), TokenHash (UX), ExpiraEmUtc, UsadoEmUtc |
| `AuditLogs` (append-only) | Id, EmpresaId nullable, UsuarioId, UsuarioNome, UsuarioEmail, Origem, Acao, Entidade, EntidadeId, Descricao, DadosAntes, DadosDepois, Ip, UserAgent, CriadoEmUtc |
| `Exportacoes` | Id, EmpresaId, Tipo, ParametrosJson, Status, Progresso, Total, StorageKey, MensagemErro, UsuarioId, CriadoEmUtc, IniciadoEmUtc, ConcluidoEmUtc |

**Organização**
| Tabela | Colunas principais |
|---|---|
| `Setores` | Id, EmpresaId, Nome, Ativo, CriadoEmUtc, AtualizadoEmUtc, ExcluidoEmUtc, ExcluidoPorUsuarioId (UX `EmpresaId, Nome` filtrado) |
| `Funcoes` | Id, EmpresaId, Nome (120), timestamps, soft delete (UX `EmpresaId, Nome` filtrado) |
| `CentrosCusto` | Id, EmpresaId, Nome (100), Codigo (50, opcional), timestamps, soft delete (UX `EmpresaId, Nome`; UX `EmpresaId, Codigo` filtrado quando não nulo) |
| `Funcionarios` | Id, EmpresaId, Nome, Matricula, Email, DataAdmissao date, Situacao int (1 Ativo, 2 Inativo, 3 Desligado), SetorId, FuncaoId, CentroCustoId, CentroCusto2Id, GrupoId, TipoAcesso int (1 Funcionario, 2 AdministradorLocal), SenhaDispositivoHash, AcessoWeb bit, timestamps, soft delete (UX `EmpresaId, Matricula` filtrado; índices por Setor/Função/Grupo) |
| `FuncionarioTamanhosFixados` | EmpresaId, FuncionarioId, ProdutoId, TamanhoId nullable, TamanhoSugeridoId nullable, RegraBloqueio int (0 herdar/1 habilitada/2 desabilitada), AtualizadoEmUtc (PK composta) |
| `FuncionarioProdutosBloqueados` | EmpresaId, FuncionarioId, ProdutoId, Bloqueado bit (PK composta) |

**Estoque**
| Tabela | Colunas principais |
|---|---|
| `Produtos` | Id, EmpresaId, Nome, TempoMaximoUsoDias int, RetiradaObrigatoria int (0 herdar/1 habilitada/2 desabilitada), UnidadesPorEmbalagem decimal nullable, UnidadeMedida, PermiteDevolucao bit, EstoqueMinimo decimal nullable, Ativo, ImagemStorageKey, ImagemSha256, ImagemContentType, timestamps, soft delete |
| `ProdutoTamanhos` | Id, EmpresaId, ProdutoId, Nome, Codigo, ExcluidoEmUtc; UX `(EmpresaId, ProdutoId, Nome)` e `(EmpresaId, ProdutoId, Codigo)` filtrados |
| `ProdutoCertificados` | Id, EmpresaId, ProdutoId, Nome, Numero, DataValidade date, ExcluidoEmUtc; UX `(EmpresaId, ProdutoId, Numero)` filtrado |
| `Armazens` | Id, EmpresaId, Nome, Tipo int (1 Ponto de Entrega, 2 Estoque), Ativo, timestamps, soft delete (UX `EmpresaId, Nome` filtrado) |
| `SaldosEstoque` | Id, EmpresaId, ArmazemId, ProdutoId, TamanhoId, CertificadoId nullable, Quantidade decimal(18,4) CHECK ≥ 0, EstoqueMinimo decimal nullable, RowVersion; UX por `(EmpresaId, ArmazemId, ProdutoId, TamanhoId, CertificadoId)` tratando NULL com índice filtrado |
| `MovimentacoesEstoque` (append-only) | Id, EmpresaId, ArmazemId, ProdutoId, TamanhoId, CertificadoId, Tipo int (entrada/ajuste/saída/transferência-saída/transferência-entrada/devolução/troca-saída/troca-entrada/estorno), Quantidade (delta), QuantidadeAnterior, QuantidadePosterior, Origem int (manual/retirada/devolução/troca/importação), OrigemId, Motivo, UsuarioId, CriadoEmUtc |

**Operação**
| Tabela | Colunas principais |
|---|---|
| `Grupos` | Id, EmpresaId, Nome (100), timestamps, soft delete (UX `EmpresaId, Nome` filtrado) |
| `GrupoProdutos` | EmpresaId, GrupoId, ProdutoId, Quantidade decimal(18,4) ≥ 1, PeriodoDias int ≥ 1 (PK composta) |
| `Treinamentos` | Id, EmpresaId, Nome, Descricao (1000), timestamps, soft delete |
| `TreinamentoArquivos` | Id, EmpresaId, TreinamentoId, NomeOriginal, StorageKey, ContentType, TamanhoBytes, CriadoEmUtc (PDF) |
| `TreinamentoVideos` | Id, EmpresaId, TreinamentoId, NomeOriginal, StorageKey, ContentType, TamanhoBytes, CriadoEmUtc (MP4/WebM) |
| `GrupoTreinamentos` | EmpresaId, GrupoId, TreinamentoId, Obrigatorio bit, ValidadeDias int nullable (PK composta) |
| `TreinamentoRegistros` | Id, EmpresaId, TreinamentoId, FuncionarioId, Status int, Origem int (web/importação/máquina), DataHora, DuracaoSegundos, CriadoPorUsuarioId, CriadoEmUtc |
| `Maquinas` | Id, EmpresaId, Nome, Codigo (4 dígitos), VersaoApp, Status int (online/offline), UltimaSincronizacaoEmUtc, EnviosPendentes int, Saude int, UltimoHealthCheckEmUtc, ConfiguracaoJson, timestamps, soft delete (UX `EmpresaId, Codigo` filtrado) |
| `MaquinaCanais` | Id, EmpresaId, MaquinaId, NumeroCanal int, ProdutoId, TamanhoId, CertificadoId nullable, Quantidade decimal(18,4), Ativo; UX `(EmpresaId, MaquinaId, NumeroCanal)` |
| `LogsOperacionais` | Id, EmpresaId, MaquinaId nullable, Categoria, Acao, Titulo, Descricao, Origem int (sistema/usuário/máquina), UsuarioId nullable, DetalhesJson, CriadoEmUtc |

**Transações**
| Tabela | Colunas principais |
|---|---|
| `Retiradas` | Id, EmpresaId, FuncionarioId, ArmazemId, Status int (1 Entregue, 2 Cancelada), TipoEntrega, StatusAprovacao, Origem int (web/máquina/API), MaquinaId nullable, DispositivoApelido, DispositivoNome, UnidadeMaquina, AcessoInicial, AcessoConfirmacao, CanalMaquina, ModoEntrega, StatusEntrega int (sucesso/falha), DataEntrega, Observacao, UsuarioRegistroId, CriadoEmUtc, RowVersion |
| `RetiradaItens` | Id, EmpresaId, RetiradaId, ProdutoId, TamanhoId, CertificadoId nullable, Quantidade, TotalUnidades, TempoMaxUsoDias (snapshot), CodigoTamanho (snapshot), CaNumero (snapshot), TamanhoAutorizado bit, AutorizadoPor, MotivoAutorizacao |
| `Devolucoes` / `DevolucaoItens` | Cabeçalho (FuncionarioId, ArmazemId, Status, Origem, DataHora, Observacao, UsuarioId) + itens (RetiradaItemId nullable, ProdutoId, TamanhoId, CertificadoId, Quantidade, TotalUnidades) |
| `Trocas` / `TrocaItens` | Cabeçalho (FuncionarioId, ArmazemId, Status, DataHora, Observacao, UsuarioId) + itens (ProdutoDevolvidoId/Tamanho/Certificado, ProdutoNovoId/Tamanho/Certificado, Quantidade, TotalUnidades) |
| `TempoUsoEpiSnapshots` | Id, EmpresaId, FuncionarioId, ProdutoId, Status int (vencido/a vencer/ok), DataVencimento date, DiasRestantes, UltimaRetiradaProdutoEmUtc, UltimaRetiradaEmUtc, CalculadoEmUtc; UX `(EmpresaId, FuncionarioId, ProdutoId)` |

**Ficha, notificações e API**
| Tabela | Colunas principais |
|---|---|
| `ModelosFicha` | Id, EmpresaId, Nome, Titulo, Padrao bit (UX filtrado: 1 padrão por empresa), ConfiguracaoJson (página, orientação, margens pt, logo, cores, fonte), timestamps, soft delete |
| `ModeloFichaSecoes` | Id, EmpresaId, ModeloId, Ordem int, Tipo int (cabeçalho/dados do funcionário/quebra de página/texto livre/tabela de transações/assinatura), OpcoesJson; UX `(EmpresaId, ModeloId, Ordem)` |
| `FichasEmitidas` | Id, EmpresaId, FuncionarioId, ModeloId, ModeloSnapshotJson, CodigoVerificacao (UX), PeriodoInicio, PeriodoFim, StorageKey, HashSha256, EmitidoPorUsuarioId, EmitidoEmUtc |
| `AlertasNotificacao` | Id, EmpresaId, Nome, Tipo int (estoque baixo/dispositivo offline/erro de retirada/tempo máximo de uso), Ativo, timestamps, soft delete |
| `AlertaNotificacaoProdutos` / `AlertaNotificacaoDestinatarios` | EmpresaId, AlertaId, ProdutoId / Email |
| `NotificacaoEnvios` | Id, EmpresaId, AlertaId, Tipo, Assunto, Destinatarios, Status, Erro, PayloadJson, CriadoEmUtc |
| `ApiChaves` | Id, EmpresaId, Nome, Prefixo, ChaveHash (UX), UltimoUsoEmUtc, ExpiraEm, IpsPermitidos, Ativo, CriadoPorUsuarioId, CriadoEmUtc, RevogadaEmUtc |
| `Webhooks` | Id, EmpresaId, Nome, Url, Eventos, SegredoCriptografado, Ativo, CriadoEmUtc |
| `WebhookEntregas` | Id, EmpresaId, WebhookId, Evento, PayloadJson, Status, Tentativas, RespostaHttp, CriadoEmUtc, ConcluidoEmUtc |

### 3.3 Testes de banco (padrão `webEPI`)
- **Unitários:** regras puras (R01–R22 abaixo), validadores, cálculos de vencimento/período.
- **Integração:** `Testcontainers.MsSql` com `mcr.microsoft.com/mssql/server:2022-latest` + **Respawn**; migrations reais; teste-guarda de RLS por reflexão; `dotnet ef migrations has-pending-model-changes` = “No changes”.
- **Proibido** `IgnoreQueryFilters()`/SQL raw sem `// AUDIT-TENANT-BYPASS: <motivo>` e escopo explícito.

---

## 4. Permissões e regras de negócio

### 4.1 Níveis de Acesso Web (por empresa)
- Entidades da matriz: `funcionarios, retiradas, devolucoes, trocas, setores, centros_custo, funcoes, produtos, armazens, estoque, movimentacoes, maquinas, treinamentos, grupos, modelos_ficha, alertas_notificacao, relatorios, logs_auditoria, logs_operacionais, usuarios, niveis_acesso, empresa, integracao_api, regras_negocio`.
- `TodosSetores` ou lista de setores; restrição aplicada a funcionários, transações, relatórios e dashboard; menu/botões ocultos sem permissão; URL direta ou POST sem permissão → 403; isolamento entre tenants garantido por filtro global + RLS (teste cross-tenant obrigatório).
- `AdminRC` global: cria empresa + primeiro `AdminEmpresa` com senha provisória (`DeveTrocarSenha`), ativa/desativa empresa, 2FA obrigatório, onboarding por feature flag. Impersonação auditada (opcional/P1).
- Senhas: mínimo 10 caracteres com maiúscula, minúscula, dígito e especial; lockout 5 tentativas / 15 min por tenant+usuário; rate limit de login por tenant+IP.

### 4.2 Regras de negócio (R01–R22)
- **R01** Grupo do funcionário define produtos previstos, quantidade e período (dias); funcionário inativo/desligado não participa de retiradas nem do relatório de tempo de uso.
- **R02** Retirada obrigatória global (exceção por produto): EPI vencido exige a reposição na mesma retirada; sistema destaca e bloqueia a finalização sem ela.
- **R03** Bloqueio de tamanho: tamanho fixado limita opções; outro tamanho exige autorização de supervisor + motivo registrado.
- **R04** Captura automática de tamanhos: primeira retirada de produto com múltiplos tamanhos grava o tamanho fixado quando a regra está ativa; tamanho autorizado excepcionalmente não é capturado.
- **R05** Produtos bloqueados e fora do grupo não ficam disponíveis na retirada (limite de 10 bloqueados por funcionário).
- **R06** Estoque: retirada/troca-novo baixam saldo atomicamente; saldo insuficiente bloqueia; toda variação gera `MovimentacoesEstoque`.
- **R07** Devolução/troca-devolvido só dão entrada em estoque se `Produto.PermiteDevolucao`; quantidade devolvida ≤ quantidade retirada.
- **R08** Estoque baixo = `Quantidade ≤ EstoqueMinimo` (produto ou `EstoqueBaixoPadrao`).
- **R09** Tempo de Uso: job diário 03:00 e sob demanda gera `TempoUsoEpiSnapshots` (funcionários ativos, produtos do grupo atual, **histórico completo** de retiradas — sem corte de 6 meses, BUG-034); vencimento = última entrega (retiradas ∪ trocas-novo, BUG-055) do produto + `PeriodoDias`; `A vencer` = dias restantes ≤ `JanelaAvisoVencimentoDias`.
- **R10** Ficha: código de verificação único por emissão; snapshot do modelo em `FichaEmitida` garante reprodutibilidade; emissão auditada.
- **R11** Notificações: gatilhos disparam e-mail aos destinatários (SMTP 587/465); falhas registradas com retentativa via Hangfire.
- **R12** Auditoria: login/logout, CRUD, importação/exportação, emissão de ficha, revogação de chave e ações AdminRC geram `AuditLogs`.
- **R13** Importação: modos Criar/Atualizar/Criar-Atualizar, validação dry-run antes de gravar, relatório de erros por linha; limite 10 MB.
- **R14** Exportação: respeita filtros, limites 10.000 (cadastros/relatórios) e 50.000 (transações), formatos xlsx/CSV `;`/CSV `,`; Retiradas com CSV Legado e exportação em background quando grande.
- **R15** Transações `Entregue/Sucesso` contam como sucesso no dashboard; canceladas como falha.
- **R16** Exclusão de cadastro só sem vínculos; produtos/funcionários com histórico bloqueiam exclusão e orientam inativar.
- **R17** CNPJ (raiz e filial), CEP e UF validados; matrícula única por empresa; nomes únicos por empresa (case-insensitive).
- **R18** Senha de dispositivo (campo do funcionário): 6–10 caracteres, letras sem acento e números, sem sequências proibidas (123456, 000000, password).
- **R19** RLS/tenant: nenhuma consulta cruza empresas; `AuditLogs` e `MovimentacoesEstoque` imutáveis.
- **R20** Uploads: whitelist de extensão + magic bytes + tamanho máximo; PDFs/imagens fora do banco.
- **R21** Jobs críticos (ZIP de fichas, exportações pesadas, notificações, snapshot, webhooks) via Hangfire com idempotência e registro em `Exportacoes`.
- **R22** PII mínima: sem CPF biométrico/exames; matrícula como identificador; mascaramento em logs.

---

## 5. Processo de Gate, evidências e estratégia de testes

### 5.1 Gate (regra “só avança se a etapa anterior estiver sem erros e testada”)
Uma etapa só é encerrada quando **todos** forem verdadeiros; caso contrário é reaberta e a próxima não inicia:
1. Build Release sem erros/avisos novos; migrations aplicam do zero (`down -v && up`) e sobre banco existente; `has-pending-model-changes` = No changes.
2. Unitários + integração (Testcontainers SQL Server) + E2E Playwright da etapa **e regressão das anteriores** 100% verdes, rodando em **containers Linux** (Docker Desktop no Windows = mesmo runtime da VPS).
3. Roteiro de teste humano executado na UI real, com **print de cada tela/estado** (antes/depois, sucesso/erro, vazio, dark/light, desktop 1440×900 e mobile 390×844) em `tests/evidence/etapa-XX/`.
4. PDFs: gerados, validados por texto (`pdftotext`/`pdfinfo`/QuestPDF) e **inspecionados visualmente** em PNG (`GenerateImages` do QuestPDF ou `pdftoppm`).
5. Revisão visual dos prints + checklist da etapa por revisor independente (subagente reviewer).
6. Zero bugs abertos de severidade Alta/Crítica; Baixos só com aceite escrito no relatório.
7. `RELATORIO.md` da etapa preenchido, commit e tag `etapa-XX-concluida`.

### 5.2 Evidências e comandos
```
tests/e2e/                        # specs Playwright por etapa + helpers (login, tenant, screenshot, pdf)
tests/evidence/etapa-01/          # PNGs + RELATORIO.md
tests/evidence/etapa-09/pdf/*.pdf + png/*.png
deploy/scripts/                   # deploy-vps.sh, hardening-vps.sh, backup-db-e-arquivos.sh, monitoramento.sh, criar-login-aplicacao.sh
ops/scripts/gate.sh etapa-04      # sobe stack de teste, migra, roda unit+integração+E2E, gera relatório
```
- Stack de teste: compose com `mssql` (Express), `web`, `caddy` + perfil `test` com `e2e` (Playwright) e `mailpit`; banco descartável por execução.
- **Categorias em toda etapa:** unitário de regra; integração com SQL Server real; E2E clicando botões; roteiro humano guiado; estados de erro/limite/duplicidade/permissão/cross-tenant; visual dos prints e PDFs; acessibilidade básica (teclado, foco, labels).
- **Matriz de navegadores:** Chromium 1440×900, 1366×768 e 390×844; dark/light onde houver tema.

## 6. Etapas detalhadas (0 a 13)

### Etapa 0 — Fundação, repositório, Docker/SQL Server e walking skeleton (~3 dias)
**Entregas**
- Solution `NewWebEpi.sln` (`Domain`, `Application`, `Infrastructure`, `Web`, `Tests.Unit`, `Tests.Integration`), `Directory.Build.props`, `.editorconfig`, `.dockerignore` (exclui `.env`, `bin/obj`, storage, docs), `.env.example`, README.
- `deploy/Dockerfile` multi-stage (`sdk:10.0` → `aspnet:10.0`, usuário non-root, curl, `/var/lib/webepi/storage` e `/keys`).
- `deploy/docker-compose.dev.yml` e `docker-compose.prod.yml`: `mssql` (`mcr.microsoft.com/mssql/server:2022-latest`, `MSSQL_PID=Express`, `MSSQL_MEMORY_LIMIT_MB=1800`, healthcheck `sqlcmd SELECT 1`, volume), `migrate` one-shot (`--migrate`), `web` (health `/health/live` e `/health/ready` = `SELECT 1` + escrita/leitura no storage), `caddy` (Caddyfile dev/prod com headers de segurança). Perfil `test` com `e2e` + `mailpit`.
- Serilog (JSON, mascaramento de PII) + OpenTelemetry opcional; `Program.cs` com `--migrate`.
- `.github/workflows/ci.yml`: build Release, `dotnet test`, `dotnet list package --vulnerable`, build/push GHCR por SHA + `latest` no `main`, smoke com SQL Server real.
**Aceite:** `docker compose up -d --build` sobe `migrate` (exit 0), `web`, `mssql` e `caddy` saudáveis; `/health/ready` 200; dados persistem em restart; banco não exposto; container non-root; schema recriado em `down -v`.
**Testes**
| ID | Ação humana | Esperado | Evidência |
|---|---|---|---|
| CT-00-01 | `up -d --build` e abrir `/health/live` e `/health/ready` | Ambos 200; `ready` com DB + storage OK | print terminal + navegador |
| CT-00-02 | Reiniciar sem apagar volumes | Dados de teste permanecem | print + log |
| CT-00-03 | `down -v` e subir | `migrate` aplica do zero e encerra 0; `web` sobe depois | log |
| CT-00-04 | `docker exec web id`; `docker compose ps` | non-root; `mssql` sem porta pública | prints |
| CT-00-05 | Teste de integração exemplo via Testcontainers + Respawn | Verde no container | log |
| CT-00-06 | Workflow CI (build/test/vulneráveis/smoke) | 0 vulnerabilidades; smoke `/health/ready` 200 | log CI |

---

### Etapa 1 — Design System, Login e Shell (~4–5 dias)
**Entregas**
- `wwwroot/css/tokens.css`, `base.css`, `components.css` portados do `index.html`: tema escuro + claro, `localStorage` `epi_tema` (sem flash, chave renomeada), marca própria (shield/logo, textos substituídos, **sem dica de credenciais em produção**).
- Login em 2 painéis responsivo (marca + features + formulário com usuário/e-mail, senha, erro inline, botão, tema), layout `_AuthLayout.cshtml`; shell `_Layout.cshtml` (sidebar 264 px com grupos colapsáveis, topbar título/subtítulo/ações/tema/sino/usuário, overlay mobile), view `max-width 1440px`.
- Componentes (Razor partials + Alpine/HTMX): botões (primary/ghost/danger/disabled), inputs/selects/contadores, cards/KPIs, chips/badges, tabelas, filtros, paginação 20/página, modais, drawers laterais direitos, toasts, dropdown, confirm, abas, switch, segmentado, tooltip, dropzone, empty state, print CSS.
- Página `/styleguide` (somente Development/Test) com todos os componentes.
**Aceite:** login e shell visualmente aprovados nos 2 temas e mobile; componentes disponíveis para as etapas seguintes.
**Testes**
| ID | Ação humana | Esperado | Evidência |
|---|---|---|---|
| CT-01-01 | Abrir login dark/light | Fiel ao layout do `index.html` | 2 PNGs |
| CT-01-02 | Alternar tema e recarregar | Persiste sem flash | PNGs |
| CT-01-03 | Mobile 390×844 | Card empilhado, sem overflow | PNG |
| CT-01-04 | Login válido (seed) | Redireciona ao shell, avatar/usuário | PNG |
| CT-01-05 | Senha errada / campos vazios | Erro inline sem revelar qual dado | PNGs |
| CT-01-06 | 5 falhas seguidas | Lockout temporário | PNG |
| CT-01-07 | URL protegida deslogado | Redireciona ao login e retorna ao destino | PNG |
| CT-01-08 | Logout e botão voltar | Sessão inválida, não exibe app | PNG |
| CT-01-09 | Sidebar grupos, hamburger mobile, ESC em modal/drawer, foco | Tudo funcional | PNGs |
| CT-01-10 | `/styleguide` dark/light | Todos os componentes renderizam | PNGs |

---

### Etapa 2 — Fundação Multi-Tenant, Identity, RLS, Auditoria e AdminRC (~5–6 dias)
**Entregas**
- Tabelas `Empresas`, `AspNetUsers` custom, `TokensUsuario`, `AuditLogs`, `Exportacoes` + `ITenantEntity`, `EntityBase`, `ISoftDeletable`, `ITenantContext`.
- `TenantResolutionMiddleware` (subdomínio `{slug}.{dominio_base}`; host base = `AdminRC`), Global Query Filters, `SESSION_CONTEXT('EmpresaId')` por request, **RLS SQL Server** (FILTER + BLOCK INSERT/UPDATE em todas as tabelas tenant) via migration/script + teste-guarda por reflexão; `AuditSaveChangesInterceptor` + trigger anti-tamper de `AuditLogs`; `SoftDeleteInterceptor`.
- ASP.NET Core Identity custom: `UserName` composto `EmpresaId:login`/`RC:email`, validador de unicidade por tenant, política de senha forte (10+, 4 classes), lockout 5/15 min, rate limit de login, 2FA obrigatório (`Requer2FA`) para `AdminRC`/`AdminEmpresa`, `DeveTrocarSenha`.
- Área `AdminRC`: login no host base, criação de empresa (slug, CNPJ, dados) + primeiro `AdminEmpresa` com senha provisória, ativar/desativar empresa, listagem; feature flag de onboarding; impersonação auditada (P1, se habilitada).
- `IFileStorageService` local + espelho S3 opcional; `ICurrentUserService`, `IDateTimeProvider`, `IEmailSenderService` (MailKit 587/465), `IPdfGenerator` (QuestPDF), `FileStorageHealthCheck` e `SqlServerHealthCheck`.
**Aceite:** isolamento absoluto entre tenants (app + RLS), auditoria imutável, onboarding AdminRC funcional, 2FA forçado para admins.
**Testes**
| ID | Ação humana | Esperado | Evidência |
|---|---|---|---|
| CT-02-01 | Acessar `empresa-a.lvh.me` e `empresa-b.lvh.me` | Cada host resolve seu tenant; host desconhecido → página de erro | PNGs |
| CT-02-02 | AdminRC cria empresa + AdminEmpresa com senha provisória | Empresa criada; primeiro login obriga troca de senha | PNGs |
| CT-02-03 | AdminRC desativa empresa | Login/rotas da empresa bloqueados | PNG |
| CT-02-04 | Usuário A tenta abrir ID da empresa B (lista, URL direta, POST) | 404/403; RLS bloqueia até SQL direto | PNG + teste integração |
| CT-02-05 | Guarda de RLS: refletir entidades × `sys.security_predicates` | 100% das tabelas tenant com FILTER + BLOCK | log teste |
| CT-02-06 | `UPDATE`/`DELETE` em `AuditLogs` e `MovimentacoesEstoque` | Negado pelo banco | log teste |
| CT-02-07 | Login com 5 falhas; senha fraca na troca | Lockout 15 min; política rejeita fraca | PNGs |
| CT-02-08 | AdminEmpresa sem 2FA | Redirecionado ao cadastro de autenticador | PNG |
| CT-02-09 | Ações CRUD e login | `AuditLogs` com usuário, entidade, antes/depois, IP | print consulta |
| CT-02-10 | Upload de logo/arquivo e download por URL direta | Storage fora do banco, chave sem PII, download autenticado | PNG + log |

---

### Etapa 3 — Config. da Empresa, Níveis de Acesso Web, Usuários e Regras de Negócio (~4–5 dias)
**Entregas**
- **Config. da Empresa:** logo (preview, upload, remover), Nome Fantasia*, CNPJ*, Razão Social, endereço (logradouro*, número, complemento, bairro, cidade*, estado*, CEP*), validações; Salvar; propagação do logo/nome no shell/login.
- **Níveis de Acesso Web:** listagem (Nome, Setores badges, Permissões, Membros, Atualizado, ações ver/editar/excluir, paginação); modal criar/editar com Nome*, Descrição, "Todos os Setores" ou seleção por setor, matriz entidade × Visualizar/Extrair × Editar; exclusão bloqueada com membros.
- **Usuários:** listagem, criar/editar (nome, login, e-mail, nível de acesso, ativo), convite por e-mail, redefinir senha (token), trocar própria senha; vínculo opcional a funcionário.
- **Regras de Negócio:** 3 switches (retirada obrigatória, bloqueio de tamanho, captura automática) + janela de aviso de vencimento e estoque baixo padrão; efeito auditado.
- Tabelas `RegrasNegocio`, `NiveisAcesso`, `NiveisAcessoSetores`, `NiveisAcessoPermissoes` + autorização por entidade/permissão e filtro por setor (base para todas as telas).
**Aceite:** permissões valem em menu, rota e POST; restrição de setor isola dados; convite/redefinição funcionam.
**Testes**
| ID | Ação humana | Esperado | Evidência |
|---|---|---|---|
| CT-03-01 | Editar empresa, salvar, recarregar | Dados mantidos, toast, auditoria | PNGs |
| CT-03-02 | Upload/remoção de logo | Preview, sidebar e login atualizam | PNGs |
| CT-03-03 | CNPJ inválido / obrigatório vazio | Erro no campo, não salva | PNGs |
| CT-03-04 | Alternar 3 regras + parâmetros e salvar | Persiste e audita | PNG |
| CT-03-05 | Criar nível "Supervisores" (setor A, permissões parciais) | Lista mostra membros/contagens | PNGs |
| CT-03-06 | Excluir nível com membro | Bloqueado com motivo | PNG |
| CT-03-07 | Convidar usuário → Mailpit → definir senha → login | Convite entregue, senha criada, login ok | PNG e-mail + telas |
| CT-03-08 | Login como supervisor: menu e dados do setor B | Menu reduzido; setor B invisível; rota direta 403 | PNGs |
| CT-03-09 | Enviar POST manual sem permissão/CSRF | 403/400 | log teste |
| CT-03-10 | Redefinição de senha e expiração de token | Fluxo completo e token inválido após uso | PNGs |

---

### Etapa 4 — Organização: Setores, Funções, Centros de Custo + motor Importar/Exportar (~4–5 dias)
**Entregas**
- **Setores, Funções e Centros de Custo:** listagem (Atualizar, Exportar, Importar, + Adicionar; busca; tabela; ações ver/editar/excluir; paginação), modais com contadores (0/100, 0/50), Centro de Custo com Código opcional, exclusão restrita a vínculos.
- **Motor de Exportação** reutilizável: modal "Formato de exportação" (Excel `.xlsx` recomendado, CSV `;`, CSV `,`), respeita filtros, limite 10.000, UTF-8 BOM/acentos, auditoria.
- **Motor de Importação** reutilizável: tela com Voltar, modos **Criar / Atualizar / Criar/Atualizar**, dropzone CSV/XLSX até 10 MB, "Baixar Modelo", validação *dry-run* linha a linha, relatório de erros por linha e importação atômica.
- Tabelas `Setores`, `Funcoes`, `CentrosCusto` (com `EmpresaId`, soft delete, UX filtradas).
**Aceite:** CRUD completo + exportação/importação validadas nos 3 catálogos, isolados por tenant.
**Testes**
| ID | Ação humana | Esperado | Evidência |
|---|---|---|---|
| CT-04-01 | Criar setor/função/CC; vazio e duplicado | Erros claros; válidos criados | PNGs |
| CT-04-02 | Editar, ver drawer, excluir sem vínculo | Fluxo com confirmação e toast | PNGs |
| CT-04-03 | Excluir setor com funcionário | Bloqueado com motivo | PNG |
| CT-04-04 | Busca, limpar e paginar (25 registros) | Filtra e pagina 20/pág. | PNGs |
| CT-04-05 | Exportar nos 3 formatos (com e sem filtro) | Modal + arquivo válido com só registros filtrados | PNG + asserts |
| CT-04-06 | Baixar modelo; importar CSV e XLSX válidos (modo Criar) | Registros criados | PNGs |
| CT-04-07 | Importar duplicatas e linha inválida | Relatório linha/motivo; nada parcial | PNGs |
| CT-04-08 | Modos Atualizar e Criar/Atualizar | Atualiza existentes, cria novos | PNGs |
| CT-04-09 | Arquivo >10 MB ou extensão errada | Rejeitado com aviso | PNGs |
| CT-04-10 | Tenant B cria setor com mesmo nome do tenant A | Permitido (unicidade por empresa) | log teste |

### Etapa 5 — Estoque: Produtos, Armazéns, Saldos e Movimentações (~5–6 dias)
**Entregas**
- **Produtos:** listagem (Atualizar, Exportar, Importar, + Adicionar Produto; busca; Nome com miniatura, Tempo máximo de uso (dias), Tamanhos/Certificados badges, ações olho/lixeira). Modal Criar (Nome*, Tempo máximo de uso* padrão 30, Retirada obrigatória [Herdar/Habilitada/Desabilitada], Unidades por embalagem, Unidade de medida, Permite Devolução; aviso de complementos após criar). Detalhe com abas **Informações Básicas** (campos + imagem Substituir/Remover, badge Ativo, Excluir, Salvar/Redefinir), **Tamanhos** (Nome, Código, editar/excluir, + Adicionar Tamanho), **Certificados** (Nome, Número, Data de Validade, ações, + Adicionar Certificado).
- **Armazéns:** listagem (Atualizar, + Novo Armazém, busca, Nome, Tipo badge "Ponto de Entrega"/"Estoque", olho, paginação); modal Criar (nome); detalhe com botões Relatório de Estoque e Relatório de Movimentação, busca por produto, tabela Produto/Tamanho/Certificado/Estoque com badges **Sem estoque** (0), **Estoque baixo** (≤ mínimo) e normal.
- **Movimentações** (tela nova): entrada, ajuste e transferência entre armazéns com motivo + histórico filtrável (ledger append-only).
- Exports de Produtos, Estoque e Movimentação (modal xlsx/CSV, limites 10.000, caixa "Os filtros aplicados serão usados na exportação").
- Tabelas `Produtos`, `ProdutoTamanhos`, `ProdutoCertificados`, `Armazens`, `SaldosEstoque` (rowversion, CHECK ≥ 0), `MovimentacoesEstoque` (append-only + RLS).
**Aceite:** CRUD completo, saldos íntegros sob concorrência, relatórios exportáveis, imagens no storage (fora do banco).
**Testes**
| ID | Ação humana | Esperado | Evidência |
|---|---|---|---|
| CT-05-01 | Criar produto com defaults; testar vazio/duplicado | Defaults 30/herdar; erros claros | PNGs |
| CT-05-02 | Editar produto; upload PNG/JPG; remover imagem | Preview atualiza; tipo/tamanho inválido rejeitado; arquivo no storage | PNGs |
| CT-05-03 | CRUD de tamanhos e certificados | Código/número duplicado bloqueia | PNGs |
| CT-05-04 | Excluir produto com estoque/movimentação e sem vínculo | Bloqueia / exclui com confirmação | PNGs |
| CT-05-05 | Criar armazéns (`Ponto de Entrega` e `Estoque`) e abrir detalhe vazio | Lista, badge e detalhe corretos | PNGs |
| CT-05-06 | Entrada inicial em armazém | Saldo e movimentação gravados | PNGs |
| CT-05-07 | Ajuste e transferência entre armazéns | Saldos origem/destino corretos; 2 movimentações | PNGs |
| CT-05-08 | Saldo negativo/transferir acima do saldo; teste de concorrência | Bloqueado; integração garante sem saldo negativo | PNG + log |
| CT-05-09 | Conferir badges com 0, ≤ mínimo e > mínimo; alterar mínimo | Badges corretos | PNGs |
| CT-05-10 | Exportar Produtos/Estoque/Movimentação nos 3 formatos | Arquivos válidos, filtrados, limite respeitado | PNGs + asserts |

---

### Etapa 6 — Operação: Grupos, Treinamentos e Máquinas (~5–7 dias)
**Entregas**
- **Grupos:** listagem (Atualizar, Exportar, Importar, + Adicionar Grupo, busca, Nome, badges N produtos/N treinamentos, ver/excluir, paginação); modal Criar (Nome* 100 + seção Produtos); detalhe com abas **Geral** (Nome, Excluir, Salvar/Redefinir), **Regras de Produtos** (select pesquisável, tabela Produto/Quantidade/Período em dias/lixeira), **Regras de Treinamento** (select, lista, estado vazio).
- **Treinamentos:** listagem (Atualizar, + Adicionar Treinamento, busca, Nome, badges N arquivos/N vídeos, ver/excluir); modal Criar (Nome*, Descrição 0/1000); detalhe abas **Geral**, **Arquivos** (dropzone PDF), **Vídeos** (dropzone MP4/WebM), Excluir.
- **Máquinas:** listagem (Atualizar, Nome + código + editar, Última Sincronização + badge envios pendentes, Versão, olho, paginação); detalhe (status Online/Offline, Logs operacionais/Exportar/Atualizar, Informações Básicas, Conectividade, Saúde, Configuração lida, Eventos recentes, Lista de canais nº/produto/tamanho/código/CA/quantidade/editar). Logs operacionais gerados pelas ações web; telemetria externa futura via API.
- Tabelas `Grupos`, `GrupoProdutos`, `Treinamentos`, `TreinamentoArquivos`, `TreinamentoVideos`, `GrupoTreinamentos`, `Maquinas`, `MaquinaCanais`, `LogsOperacionais`.
**Aceite:** regras de grupo, conteúdos de treinamento e cadastro/canais de máquinas funcionais com uploads validados (magic bytes, tamanho, whitelist).
**Testes**
| ID | Ação humana | Esperado | Evidência |
|---|---|---|---|
| CT-06-01 | Criar grupo, adicionar 3 produtos com qtd/período, salvar e reabrir | Regras persistidas | PNGs |
| CT-06-02 | Qtd/período 0 e produto duplicado | Validação bloqueia | PNG |
| CT-06-03 | Excluir grupo com funcionário vinculado / sem vínculo | Bloqueia / exclui | PNGs |
| CT-06-04 | Exportar e importar grupos | Arquivo válido / relatório de erros | PNGs + asserts |
| CT-06-05 | Criar treinamento; upload PDF válido; arquivo falso/ inválido/>limite | Aceita PDF real; rejeita falsificado e grande | PNGs |
| CT-06-06 | Upload vídeo MP4/WebM, remover, conferir contadores | Contadores e estado vazio corretos | PNGs |
| CT-06-07 | Editar nome da máquina, detalhe, adicionar/editar canais | Dados e canais refletidos | PNGs |
| CT-06-08 | Conferir logs operacionais das ações em drawer/filtro | Eventos com origem, data e detalhes | PNGs |

---

### Etapa 7 — Funcionários (~5–6 dias)
**Entregas**
- Listagem: Atualizar, Exportar, Importar Funcionários, + Adicionar Funcionário (botão "Fichas de EPI (todos)" entra na E9), filtro em drawer (Nome, Matrícula, Situação, Setor, Função, Centro de Custo, Grupo; Limpar Tudo/Cancelar/Aplicar; chips de filtros ativos), tabela Nome/Matrícula/Situação/Tipo de Acesso/Ações menu ⋮ (Editar, Redefinir Senha, Exportar Ficha de EPI [E9], Excluir), paginação.
- Drawer Detalhes (Informações Pessoais, Organização, Regras de Retirada, Acesso e Autenticação, Registro; ícones editar/excluir).
- Modal Adicionar com seções colapsáveis: Informações Básicas (Nome*, Matrícula*, Data de Admissão, Situação* = Ativo), Organização (Setor, Função, CC, CC2), Acesso à máquina/desktop (Tipo de Acesso*, Grupo, Senha + Confirmar com regra R18), Acesso ao console web (toggle + convite).
- Editar em página com abas: Dados gerais, Acessos (credenciais atuais, senha, Acesso Web), Regras de retirada (Grupo + aviso de itens fora do grupo; Tamanhos fixados com regra de exceção e tabela Produto/Tamanho fixado/Sugestão/Estado/Ações; Bloqueio de itens com contador X de 10 e toggle); Cancelar/Salvar/Salvar e voltar.
- Importar/Exportar funcionários.
- Tabelas `Funcionarios`, `FuncionarioTamanhosFixados`, `FuncionarioProdutosBloqueados` (+ vínculo `AspNetUsers.FuncionarioId` e `TokensUsuario` para convite).
**Aceite:** CRUD rico, convite/acesso web, regras de retirada e importação/exportação no padrão do concorrente; restrição de setor do nível de acesso ativa.
**Testes**
| ID | Ação humana | Esperado | Evidência |
|---|---|---|---|
| CT-07-01 | Criar funcionário completo; matrícula duplicada; senha inválida | Cria; duplicidade e senha bloqueiam | PNGs |
| CT-07-02 | Filtros drawer combinados, limpar, paginar | Lista e chips corretos | PNGs |
| CT-07-03 | Abrir drawer detalhes | Todos os blocos preenchidos | PNG |
| CT-07-04 | Editar nas 3 abas e "Salvar e voltar" | Alterações refletidas | PNGs |
| CT-07-05 | Habilitar Acesso Web → Mailpit → definir senha → login | Convite entregue e login funciona | PNG e-mail + tela |
| CT-07-06 | Grupo → fixar tamanho, exceção, bloquear itens (limite 10) | Persiste; 11º bloqueado | PNGs |
| CT-07-07 | Trocar grupo com regras existentes | Itens fora do grupo marcados e desativados | PNG |
| CT-07-08 | Excluir funcionário com histórico / inativar | Bloqueia exclusão; inativação ok | PNGs |
| CT-07-09 | Exportar e importar funcionários (válido/erros) | Arquivos e relatório corretos | PNGs + asserts |
| CT-07-10 | Usuário restrito de setor A | Não vê funcionários do setor B | PNG |

---

### Etapa 8 — Transações: Retiradas, Devoluções e Trocas (~6–8 dias)
**Entregas**
- **Registrar Retirada** (nova): funcionário ativo, cartão resumo (setor/função/CC/grupo), pendências de EPI vencido, armazém, itens do grupo com tamanho (bloqueio de tamanho/itens bloqueados; autorização de supervisor + motivo quando divergente), validação de estoque e retirada obrigatória, confirmação → retirada `Entregue` + baixa atômica de estoque + movimentações + captura automática de tamanho + evento para notificações.
- **Registrar Devolução** (nova): itens retirados elegíveis (qtd ≤ retirada), armazém, observação; entrada de estoque somente se `PermiteDevolucao`.
- **Registrar Troca** (nova): produto devolvido + produto novo com tamanhos; movimentos de saída/entrada; registro da troca.
- **Listagens** (padrão print, filtros em drawer, chips, paginação, estados vazios):
  - **Retiradas:** Funcionário+matrícula, Produto+tamanho/código, Ponto de Entrega, Qtd, Total de unidades, Status badge, Tipo de Entrega, Data/Hora, olho; filtros Período/Status/Status Aprovação/Tipo de entrega + Funcionário/Setor/CC/CC2 + Produto/Ponto; Exportar xlsx/CSV `;`/CSV `,`/CSV Legado e exportação em background via `Exportacoes`+Hangfire.
  - **Devoluções:** Funcionário, Produto, Ponto de Devolução, Qtd, Total, Data/Hora, Ações; filtros e exportação (50.000).
  - **Trocas:** Funcionário, Produto Devolvido, Novo Produto, Total de unidades, Ponto de Troca, Data/Hora, Ações; filtros e exportação (50.000).
- Drawer Detalhes da Retirada: Informações Básicas, Funcionário, Produto (tempo máximo, tamanho, código, CA), Entrega (origem, apelido/nome/unidade do dispositivo), Acesso (inicial/confirmação), Detalhes da Entrega (canal, modo, status) + dados web (usuário registrador, autorização).
- Tabelas `Retiradas`, `RetiradaItens`, `Devolucoes`, `DevolucaoItens`, `Trocas`, `TrocaItens`, `TempoUsoEpiSnapshots`.
**Aceite:** ciclo completo funcionando com estoque, regras R01–R09, filtros, exportações e permissões; concorrência segura.
**Testes (ciclo humano completo)**
| ID | Ação humana | Esperado | Evidência |
|---|---|---|---|
| CT-08-01 | Abrir Registrar Retirada para funcionário com grupo | Produtos do grupo e pendências exibidos | PNG |
| CT-08-02 | Retirar 2 itens válidos | Lista, detalhes drawer, saldo baixado e movimentações | PNGs |
| CT-08-03 | Produto bloqueado e tamanho divergente sem/com autorização | Bloqueia / libera com motivo registrado | PNGs |
| CT-08-04 | Captura automática ativa, 1ª retirada de produto mult tamanho | Tamanho fixado gravado no funcionário | PNGs |
| CT-08-05 | EPI vencido com retirada obrigatória | Bloqueia sem reposição; conclui com ela | PNGs |
| CT-08-06 | Estoque insuficiente; concorrência da última unidade | Bloqueia; integração garante 1 sucesso/1 erro | PNG + log |
| CT-08-07 | Devolução parcial/total (permite e não permite) | Saldo sobe ou bloqueio explicado | PNGs |
| CT-08-08 | Troca A→B | Saldos corretos; listagem Trocas | PNGs |
| CT-08-09 | Todos os filtros das 3 listagens, chips, limpar | Resultados corretos | PNGs |
| CT-08-10 | Exportações xlsx/CSV/legado; job em background com progresso | Arquivos válidos e download | PNGs + asserts |
| CT-08-11 | Usuário só-visualizar e restrito de setor | Sem botão/ação; 403; dados isolados | PNGs |
| CT-08-12 | Auditoria e movimentações de cada operação | Trilha completa e imutável | print consulta |

---

### Etapa 9 — Modelo de Ficha (builder) + Fichas PDF (QuestPDF) (~8–10 dias)
**Entregas**
- Listagem de Modelos (Atualizar, + Criar Modelo; Nome, Título, Página, Marca com cores/fonte, Padrão, lápis/lixeira, paginação).
- Editor em 2 painéis: barra Configurações do documento/Cancelar/Salvar/Salvar e fechar; Nome + toggle "Definir como modelo padrão"; seções padrão reordenáveis (↑↓/arrastar), adicionáveis e removíveis:
  - **Cabeçalho** (título, mostrar logo, mostrar código de verificação);
  - **Dados do Funcionário** (campos com checkbox/ordem: Nome, Matrícula, Função, Setor, Centro de custo, Data de admissão + "Mostrar 2 colunas ocultas": CC2 e Grupo);
  - **Quebra de Página**;
  - **Texto Livre** (título, texto com chips de placeholders: Nome/Matrícula/Setor/Função do funcionário, Nome do cliente, Data; alinhamento; tamanho da fonte; iniciar em nova página);
  - **Tabela de Transações** (Retirada travada, Devolução, Troca; Agrupado/Mesclado; ordenação; mostrar horário; mostrar rótulos; colunas ordenáveis: Produto, Código, Tamanho, Certificado, Data de entrega, Tempo máx. de uso, Local de solicitação, Autorização + "Mostrar 5 colunas ocultas": Qtd, Total, Tipo de entrega, Status, Observação);
  - **Assinatura** (assinantes Funcionário/Supervisor com rótulos editáveis, mostrar linha de data, iniciar em nova página).
- Drawer Configurações do documento: A4, retrato/paisagem, margens superior/inferior/laterais em pt, logo (upload), cor primária/secundária, família da fonte.
- **Pré-visualização paginada A4** em HTML/CSS (espelho fiel do layout) em tempo real com miniaturas, zoom, abrir em nova aba, baixar PDF.
- **Renderer QuestPDF** no `IPdfGenerator`: compõe o documento a partir de `ModeloFicha` + `ModeloFichaSecoes` (snapshot JSON) — cabeçalho/rodapé fixos, "Página X de Y", código de verificação/QR (QRCoder), fonte e cores configuradas.
- **Ficha individual** (ação no funcionário): gera PDF, grava `FichasEmitidas` com snapshot do modelo, código de verificação único e hash.
- **Fichas de EPI (todos)** na listagem de funcionários: modal (modelo*, período, incluir inativos/desligados, gerar para sem movimentações) → job Hangfire com progresso (SignalR/polling HTMX) → ZIP (System.IO.Compression) com 1 PDF por funcionário + relatório de motivos.
- Tabelas `ModelosFicha`, `ModeloFichaSecoes`, `FichasEmitidas`.
**Aceite:** modelos configuráveis com preview fiel ao PDF; PDFs validados por texto e visualmente; lote ZIP íntegro.
**Testes**
| ID | Ação humana | Esperado | Evidência |
|---|---|---|---|
| CT-09-01 | Criar modelo, reordenar/remover/adicionar cada tipo de seção, configurar opções, salvar e reabrir | Estrutura persistida e renderizada | PNGs |
| CT-09-02 | Definir padrão; excluir padrão / com fichas emitidas | Regras claras de bloqueio | PNGs |
| CT-09-03 | Alterar orientação, cores, fonte, margens e colunas no preview | Preview atualiza ao vivo | PNGs |
| CT-09-04 | Gerar PDF individual com retiradas | `pdfinfo`/`pdftotext` corretos (A4, páginas, nome, matrícula, placeholders substituídos, tabela, assinaturas, código); **PNG do PDF sem cortes/sobreposição** | `pdf/*.pdf` + `png/*.png` |
| CT-09-05 | Variações: colunas ocultas, agrupado vs mesclado, devolução/troca, paisagem | Diferenças esperadas no PDF | PDF + PNGs |
| CT-09-06 | Funcionário sem retiradas | Ficha vazia/motivo conforme definido | PNG |
| CT-09-07 | Lote com 3 funcionários (1 sem movimentações) | Job com progresso; ZIP = 2 PDFs + relatório de motivo; códigos únicos | ZIP + PNGs |
| CT-09-08 | Permissões e auditoria de emissão | Acesso controlado; `FichasEmitidas` e `AuditLogs` completos | PNGs + consulta |
| CT-09-09 | Comparar visualmente preview HTML × PNG do PDF | Layout, seções e colunas equivalentes | 2 PNGs lado a lado |

**Automação:** `e09-fichas` + teste de integração do `IPdfGenerator` (gera PDF, valida páginas/texto via leitura do PDF e imagens via `GenerateImages` para `tests/evidence`).

### Etapa 10 — Relatórios (~6–8 dias)
**Entregas**
- 5 telas no padrão do concorrente (cabeçalho com Atualizar/Exportar, filtros em drawer, paginação 20/pág., estados vazios ilustrados, ações de detalhe):
  - **Retiradas:** Funcionário+matrícula, Produto+tamanho/código, Ponto de Entrega, Qtd, Total de unidades, Status, Tipo de Entrega, Data/Hora, olho (drawer com todas as seções); filtros Período/Status/Status Aprovação/Tipo + Funcionário/Setor/CC/CC2 + Produto/Ponto; exportação xlsx/CSV `;`/CSV `,`/CSV Legado (colunas fixas) com job em background e progresso.
  - **Devoluções:** Funcionário, Produto, Ponto de Devolução, Qtd, Total, Data/Hora, Ações; filtros Período/Status + Pessoas/Organização + Produto; exportação limitada a 50.000.
  - **Trocas:** Funcionário, Produto Devolvido, Novo Produto, Total de unidades, Ponto de Troca, Data/Hora, Ações; filtros Período/Status + Pessoas/Organização + Produto Devolvido; exportação 50.000.
  - **Registros de Treinamento:** Treinamento, Funcionário, Status, Origem, Data/Hora, Duração, Ações; filtros Período/Status de Conclusão + Funcionário/Treinamento/Grupo; exportação 50.000.
  - **Tempo de Uso de EPI:** subtítulo com a regra dos 6 meses; indicadores **Vencidos** e **A vencer** + "Atualizado em"; filtros inline Status/Funcionário/Aplicar; colunas Funcionário+matrícula, Setor, Produto, Status ("A vencer (N dias)"), Vencimento (data + dias restantes), Última retirada deste EPI, Última retirada (qualquer EPI); exportação xlsx/CSV.
- Job Hangfire diário 03:00 + ação "Recalcular" (permissão) para gerar `TempoUsoEpiSnapshots`; endpoint de status do job de exportação.
- PDF opcional de relatórios (reuso do `IPdfGenerator`, se aprovado como melhoria).
**Aceite:** cada relatório bate com o banco; filtros, exportações e permissões corretos.
**Testes**
| ID | Ação humana | Esperado | Evidência |
|---|---|---|---|
| CT-10-01 | Massa com retiradas, devoluções, trocas e treinamentos; abrir cada relatório | Linhas e totais conferem com o banco | PNGs |
| CT-10-02 | Aplicar filtros (período, status, setor, produto, ponto) e Limpar Tudo | Resultados e chips corretos | PNGs |
| CT-10-03 | Exportar xlsx e CSVs; abrir/validar conteúdo | Colunas, linhas, acentos e limite corretos | PNGs + asserts |
| CT-10-04 | Retiradas grande → job em background | Progresso e download; CSV Legado com colunas fixas | PNGs + asserts |
| CT-10-05 | Tempo de Uso: vencido, a vencer e ok; funcionário inativo e retirada > 6 meses | Regras R09 aplicadas; indicadores corretos | PNGs |
| CT-10-06 | Rodar recálculo e conferir "Atualizado em" | Timestamp e snapshot atualizados | PNG |
| CT-10-07 | Estado vazio em cada relatório | Ilustração + mensagem padrão | PNGs |
| CT-10-08 | Usuário restrito de setor/pesquisa | Só vê registros permitidos | PNG |

---

### Etapa 11 — Dashboard (~3–4 dias)
**Entregas**
- KPIs: Retiradas Hoje, Esta Semana, Este Mês; Funcionários (ativos); Máquinas; Produtos.
- Gráficos com Chart.js local (em `wwwroot/lib`): **Retiradas por Dia** (linha/área), **Produtos Mais Retirados** (barras top 5), **Resultado das Retiradas** (pizza sucesso × falha — R15).
- Consultas otimizadas com índices por `EmpresaId` + data; filtro de setor do nível de acesso; cards responsivos e tema claro/escuro.
**Aceite:** números conferidos contra o banco; carregamento rápido; responsivo.
**Testes**
| ID | Ação humana | Esperado | Evidência |
|---|---|---|---|
| CT-11-01 | Conferir cada KPI contra queries no banco | Valores idênticos | PNG + consulta |
| CT-11-02 | Conferir os 3 gráficos com dados reais | Séries, legendas e totais corretos | PNGs |
| CT-11-03 | Empresa nova sem dados | KPIs zerados e gráficos vazios sem erro | PNG |
| CT-11-04 | Dark/light e mobile | Layout íntegro | PNGs |
| CT-11-05 | Usuário restrito de setor | KPIs/gráficos filtrados pelo setor | PNG |

---

### Etapa 12 — Configurações complementares: Notificações, Logs, Integração de API (~6–8 dias)
**Entregas**
- **Notificações (Alertas):** listagem (busca por nome, tipo, status, Aplicar; Nome, Produtos Monitorados, Destinatários, Status, Ações; paginação; estado vazio); modal Adicionar (Nome*, Tipo* [Estoque Baixo, Dispositivo Offline, Erro de Retirada, Tempo Máximo de Uso], destinatários e-mail em tags com validação, Ativo); disparo real via MailKit/Mailpit: R08 estoque baixo, job tempo de uso, máquina offline, erro de retirada; `NotificacaoEnvios` com status/erro/retry.
- **Logs de Auditoria (UI):** listagem Evento (relativo + absoluto, cores por tipo), Data/Hora, olho; filtros em drawer; drawer Detalhes (tipo do evento, entidade, usuário/e-mail/origem, ALTERAÇÕES com snapshot em exclusões, aviso de registro removido, ID); Exportar xlsx/CSV (10.000).
- **Logs Operacionais (UI):** listagem Evento/Data/Ações; drawer filtros (Período, Tipo de App, Dispositivo, Categoria, Ação, Realizado Por; Limpar Tudo/Cancelar/Aplicar + chips); drawer Detalhes (badges, origem, realizado por, chave–valor, ID).
- **Integração de API:** tela com URL base copiável, abas **Chaves de API** (criar chave: Nome*, Expira em, IPs permitidos CIDR; exibir chave completa só na criação; listar Nome/Chave mascarada/Último uso/Expira em/Status/Ações; revogar) e **Webhooks** (CRUD URL/eventos/segredo); API `/api/v1` somente leitura para entidades e transações com Bearer + allowlist de IP + rate limit + paginação; webhooks assinados HMAC-SHA256 com retry via Hangfire e `WebhookEntregas`; página de documentação (`/api/docs`, OpenAPI somente em Development/Test ou protegida).
**Aceite:** notificações disparam de verdade, logs auditáveis na UI, API e webhooks validados por testes HTTP reais.
**Testes**
| ID | Ação humana | Esperado | Evidência |
|---|---|---|---|
| CT-12-01 | Criar alerta de estoque baixo com 2 destinatários; baixar estoque até o mínimo | E-mail chega no Mailpit; `NotificacaoEnvios` = enviado | PNG e-mail + tela |
| CT-12-02 | Alertas de tempo máximo de uso, dispositivo offline e erro de retirada | Cada gatilho dispara e registra | PNGs + logs |
| CT-12-03 | E-mail inválido, alerta inativo, filtros e estado vazio | Validações e filtros corretos | PNGs |
| CT-12-04 | Logs de Auditoria: filtrar, abrir detalhes de exclusão, exportar | Snapshot, usuário/origem/ID e arquivo corretos | PNGs + asserts |
| CT-12-05 | Logs Operacionais: filtrar por dispositivo/período, chips, detalhes | Filtros e drawer corretos | PNGs |
| CT-12-06 | Criar chave, copiar, usar via `curl` com Bearer | Chave exibida uma vez; API 200; 401 sem chave; 403 IP fora; 401 expirada/revogada | prints terminal |
| CT-12-07 | Webhook para endpoint de eco no compose | Entrega assinada HMAC válida; retry e log em falha | log + consulta |
| CT-12-08 | Exportar Logs de Auditoria nos 3 formatos | Arquivo válido com filtros | PNG + asserts |

---

### Etapa 13 — Hardening, CI/CD, Deploy LocalWeb (VPS 8 GB) e aceite final (~5–7 dias)
**Entregas**
- Revisão de segurança: OWASP básico (XSS, CSRF/antiforgery, IDOR/cross-tenant, uploads, headers CSP/HSTS, cookies Secure/HttpOnly/SameSite), rate limits, segredos fora do repositório, `dotnet list package --vulnerable` = 0, containers non-root/`cap_drop`, logs sem PII.
- Performance: índices e consultas (sem N+1), paginação, teste de carga leve (k6 ou script) nas telas principais; acessibilidade básica (teclado, foco, contraste, labels).
- **CI/CD final:** GitHub Actions (build, unit, integração Testcontainers, E2E, vulneráveis, build/push GHCR por SHA + `latest` no `main`), smoke com SQL Server real + `migrate` + `/health/ready`.
- **Produção LocalWeb (Locaweb VPS 8 GB Linux — 4 vCPU / 200 GB SSD, Ubuntu 24.04):** `hardening-vps.sh`; Docker + Compose; `/opt/newwebepi` com `.env` (chmod 600); `criar-login-aplicacao.sh` (`webepi_app`/`webepi_migracao`); DNS raiz + wildcard; `deploy-vps.sh` (backup → pull → migrate → health → caddy); rollback por tag; Caddyfile.prod com HSTS/headers; SMTP 587/465.
- **Backup/restore:** cron diário 02:00 UTC (`backup-db-e-arquivos.sh`), rclone crypt offsite B2/R2, retenção 30 dias, alerta por webhook; **teste de restore completo** em ambiente limpo (homologação) documentado.
- **Monitoramento:** `monitoramento.sh` (uptime `/health/ready`, disco, CPU, RAM, tamanho do DB vs teto 10 GB, TLS) + webhook.
- **Documentação:** README, manual do administrador/usuário, runbook de deploy/rollback/backup, `RELATORIO-FINAL.md` com evidências.
**Aceite final:** suíte completa verde no CI; deploy HTTPS funcional no VPS com subdomínios de tenant; backup e restore comprovados; E2E completo contra o ambiente HTTPS; checklist de go-live assinado.
**Testes**
| ID | Ação humana | Esperado | Evidência |
|---|---|---|---|
| CT-13-01 | Rodar suíte completa no CI e localmente em container | 100% verde, 0 vulnerabilidades | log CI |
| CT-13-02 | `hardening-vps.sh` + checagens (`ufw`, `fail2ban`, SSH senha negado) | Portas 22/80/443 apenas; SSH só chave | prints terminal |
| CT-13-03 | `criar-login-aplicacao.sh`; conferir `IS_SRVROLEMEMBER` | Logins sem sysadmin; app sem DDL | print SQL |
| CT-13-04 | Primeiro deploy `deploy-vps.sh <sha>` | Migrate 0, `/health/ready` 200, HTTPS válido, wildcard tenant ok | prints + browser |
| CT-13-05 | Novo deploy com tag nova e rollback para tag anterior | Sem perda de dados; rollback funcional | logs |
| CT-13-06 | Backup manual + restauração em container limpo | Dados e arquivos íntegros (contagem/checksum) | log + print |
| CT-13-07 | Simular queda do `mssql`/disco cheio | Health falha, alerta dispara, recuperação documentada | log + print alerta |
| CT-13-08 | Rodar E2E completo contra a URL HTTPS de homologação/produção | Fluxo ponta a ponta aprovado | prints + relatório |
| CT-13-09 | Revisão de logs e headers da resposta | Sem PII; CSP/HSTS/cookies corretos | prints |

---

## 7. Cronograma estimado (1 dev + IA, com todos os gates)

| Etapa | Estimativa |
|---|---|
| 0 — Fundação/Docker/SQL Server | 3 dias |
| 1 — Design System/Login/Shell | 4–5 dias |
| 2 — Multi-tenant/Identity/RLS/Auditoria/AdminRC | 5–6 dias |
| 3 — Empresa/Níveis/Usuários/Regras | 4–5 dias |
| 4 — Organização + Import/Export | 4–5 dias |
| 5 — Estoque | 5–6 dias |
| 6 — Operação | 5–7 dias |
| 7 — Funcionários | 5–6 dias |
| 8 — Transações | 6–8 dias |
| 9 — Modelo de Ficha + PDFs | 8–10 dias |
| 10 — Relatórios | 6–8 dias |
| 11 — Dashboard | 3–4 dias |
| 12 — Configurações complementares/API | 6–8 dias |
| 13 — Hardening/Deploy LocalWeb | 5–7 dias |
| **Total** | **~69–91 dias úteis** |

---

## 8. Decisões para confirmar antes da Etapa 0
1. **Nome/branding** do produto e slug da solution (sugestão: `NewWebEpi` / marca "Gestão de EPI", logo shield do layout).
2. **Domínio base** de produção + e-mail para TLS (`CADDY_EMAIL`) e provedor SMTP (Locaweb/Brevo).
3. **AdminRC + impersonação:** o plano inclui onboarding AdminRC; impersonação auditada fica como P1 (confirmar se entra no MVP).
4. **Escopo da API:** chaves + API `/api/v1` somente leitura + webhooks (recomendado) ou adiar webhooks para pós-MVP.
5. **Parâmetros padrão:** janela de aviso "A vencer" = 30 dias; estoque baixo padrão = 10; confirmar.
6. **PDF de relatórios** (além da Ficha de EPI): incluir ou deixar como melhoria futura.
7. **Offsite de backup:** provedor (Backblaze B2 ou Cloudflare R2) + bucket/remote `rclone crypt`.

---

## 9. Referências consultadas
- `D:\Projetos IA\newWebEpi\exemplos\index.html` — layout, login, tokens de tema e componentes visuais.
- `D:\Projetos IA\newWebEpi\exemplos\concorrente\**` — 96 prints SmartEPI Console (Organização, Estoque, Operação, Relatórios, Configurações, Dashboard).
- `D:\Projetos IA\webEPI\docs\01-ARQUITETURA-E-TENANCY.md` — stack, tenancy, RLS, Identity/2FA, storage, Docker/VPS, backup.
- `D:\Projetos IA\webEPI\docs\02-BANCO-DE-DADOS.md` — convenções SQL Server 2022 Express, tipos, FKs, índices por `EmpresaId`, RLS.
- `D:\Projetos IA\webEPI\AGENTS.md` — regras de ouro, stack travada, ordem de execução.
- `D:\Projetos IA\webEPI\docs\ops\HARDENING-VPS.md` — plano Locaweb VPS 8 GB Linux (4 vCPU / 200 GB SSD), Ubuntu 24.04, Docker, hardening, logins de banco, migrations.
- `D:\Projetos IA\webEPI\deploy\docker-compose.prod.yml`, `deploy\Caddyfile.prod`, `deploy\scripts\deploy-vps.sh`, `backup-db-e-arquivos.sh`, `.env.example`.
- `D:\Projetos IA\webEPI\bugs.md` (Rodada 7 — verificação fina de subida na LocalWeb) — lições de CI/smoke, `.dockerignore`, `AllowedHosts`, deployment por SHA.

