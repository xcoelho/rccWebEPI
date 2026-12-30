# Validação da auditoria `plano_auditoria_correcoes.md` — commit `3f52f06`

> **Data:** 2026-12-30
> **Arquivo auditado:** `docs/web IA/plano_auditoria_correcoes.md` (17 itens novos `NEW-01..NEW-17`, 5 bugs já abertos reconfirmados, 8 melhorias).
> **Método:** leitura linha a linha do código no HEAD `3f52f06` (o mesmo commit citado pela auditoria), cruzamento com `bugs.md` e verificação empírica do comportamento de `Uri.Host`/`IPAddress.TryParse`/`IPAddress.IsLoopback` em .NET 10 (para o NEW-03). **Nenhum código de aplicação foi alterado nesta rodada.**
> **Convenção:** cada NEW confirmado foi registrado no `bugs.md` como `BUG-131..BUG-147` (`ABERTO`); o achado adicional da validação ficou como `BUG-148`.

---

## 1. Resumo executivo

| Bloco | Qtd | Veredito |
|---|---|---|
| NEW-01..NEW-05 (Críticos/Altos) | 5 | **5/5 reais** (com uma nuance no NEW-03: `::ffff:127.0.0.1` já é bloqueado; o bypass real é por `::ffff:169.254.169.254`/`::ffff:10.x`, ULA e `::`) |
| NEW-06..NEW-09 (Médios) | 4 | **4/4 reais** |
| NEW-10 (Médio, 6 sub-itens) | 1 | **Parcialmente procedente** — 4 sub-itens reais; 2 improcedentes (SecurityStamp em `RedefinirSenha`/`TrocarSenha`) |
| NEW-11..NEW-14 (Médios) | 4 | **4/4 reais** |
| NEW-15..NEW-17 (Baixos) | 3 | **3/3 reais** (NEW-15: omissão `\t`/`\r` no CSV é inócua por `TrimStart`; NEW-17: 1 subitem sem impacto atual) |
| Bugs já abertos (120/124/125/126/127) | 5 | **5/5 reconfirmados** no código |
| Melhorias (Seção 5) | 8 | **8/8 confirmadas como pendentes** (nenhuma implementada no `3f52f06`) |
| Extra (fora do arquivo) | 1 | **1 real** — autorização R03 da troca (BUG-118) ainda não aparece na ficha nem na exportação de trocas |

Não houve **nenhum falso positivo integral**: os 17 itens foram aceitos (16 reais + 1 parcial). Foram identificadas 4 sub-alegações improcedentes ou sem impacto (detalhadas na §6).

---

## 2. Validação item a item (NEW-01..NEW-17)

| ID | Veredito | BUG | Evidência no código (`3f52f06`) | Nuances |
|---|---|---|---|---|
| **NEW-01** | REAL · Alta | BUG-131 | `AdminController.cs:99-124`: no POST `TwoFactor`, `var pendente = await _users.GetUserAsync(User);` (`:110`). No desafio 2FA o `HttpContext.User` não está autenticado (o cookie é `Identity.TwoFactorUserId`, scheme separado; `AddIdentity`/`ConfigureApplicationCookie` em `Program.cs:67-97` não mapeia nada para `User`). `GetUserAsync` retorna `null`; os blocos de lockout/auditoria (`:111-121`) nunca executam. `TwoFactorAuthenticatorSignInAsync` não incrementa `AccessFailedCount`. | A auditoria de falhas/bloqueio 2FA do AdminRC (BUG-104) é código morto. |
| **NEW-02** | REAL (lacuna latente) · Baixa/Média | BUG-132 | `Middlewares.cs:99-120`: os flags `DeveTrocarSenha`/`Requer2FA` só são aplicados dentro de `if (slug != null && empresa != null && user != null)`; no host admin (`isAdminHost`, slug null) não valem. `AdminController.cs:57-87` (`Login`) não verifica os flags (só `AccountController.Login` `:93-94` verifica). | Sem gatilho atual: o seed cria AdminRC com `Requer2FA=false`/`DeveTrocarSenha=false` (`SeedService.cs:54-59`) e o único fluxo que seta os dois é a criação de **AdminEmpresa** (`AdminController.cs:191`, usuário de tenant). É defesa em profundidade/futuro. |
| **NEW-03** | REAL · Alta | BUG-133 | `WebhookSeguranca.cs:43-59`: `EhPrivadoOuProibido` no IPv6 só checa LinkLocal/Multicast/SiteLocal — não normaliza `IsIPv4MappedToIPv6` nem bloqueia ULA `fc00::/7` nem `::`. `ConfigControllers.cs:741`: `CriarWebhook` chama só `UrlPermitida` (comentário diz "literal + DNS", mas `HostPermitidoAsync` não é chamado). `NotificacaoService.cs:163-185`: resolve DNS e depois abre `HttpClient` novo (TOCTOU/DNS rebinding); `var resp = await http.SendAsync(...)` (`:185`) sem `using`. | Verificação empírica em .NET 10: `http://[::ffff:127.0.0.1]/` é **bloqueado** (`IPAddress.IsLoopback` reconhece IPv4-mapeado); porém `[::ffff:169.254.169.254]`, `[::ffff:10.x]`, `[fc00::1]` e `[::]` **passam** (`UrlPermitida` e `HostPermitidoAsync` retornam permitido). Bypass real de anti-SSRF em entrega. |
| **NEW-04** | REAL · Alta | BUG-134 | `PontoEntregaController.cs:125-145` (`Index`) e `:42-54` (`CarregarPendenteAsync` usado por Confirmar/Facial/Fallback/Comprovante): filtram só por `EmpresaId`/`PontoEntregaId`, sem `SetoresPermitidos` nem `FuncionarioNoEscopoAsync`. `Cancelar` (`:586-607`) idem. `FichasControllers.cs:277`: `ViewBag.Emitidas` sem filtro de setor (o `Emitidas` GET `:357-362` e `Download` `:394` filtram). `OperacaoControllers.cs:241-242`: `ViewBag.Registros` sem filtro; `:400-411` (`ExcluirRegistro`) sem checagem de setor. | `Preparar` GET/POST e `Detalhe` já checam setor (BUG-110 aplicado nesses pontos); o IDOR intra-tenant é real nos pontos citados. |
| **NEW-05** | REAL · Alta | BUG-135 | `Trocas/Nova.cshtml:109-118`: `novoProduto_@i`/`novoTamanho_@i` têm `required` fixo, mesmo com o checkbox `sel` desmarcado (e em linha com `PermiteDevolucao=false`, o checkbox é `disabled`, mas os selects continuam obrigatórios). `Retiradas/Nova.cshtml:117`: `tamanho_@pid` com `required` fixo por linha. `app.js:158-178`: `data-validar-devolucao` valida todos os `quantidade_*` do form sem olhar o checkbox `sel`, e `inp.max` vazio viraria `Number("")===0`. | A parte do `max=""` é latente: em `Devolucoes/Nova.cshtml:99` o `max` é sempre preenchido (`Fmt.Num(Disponivel)`). O bloqueio por `required` é o efeito real e reprodutível (submit parcial bloqueado pelo navegador). |
| **NEW-06** | REAL · Média | BUG-136 | `RetiradaPreparoService.cs:57-60`: `hist` só lê `Retiradas` — não inclui `Trocas` (`ProdutoNovoId`), ao contrário de `TransacaoService.cs:115-126` (BUG-055). | Residual do BUG-055: a tela da retirada/Ponto de Entrega mostra status de uso/R05 divergente do servidor após troca. |
| **NEW-07** | REAL · Média | BUG-137 | `RetiradaPreparoService.cs:27-32` e `TransacoesControllers.cs:529-534` (trecho novo da troca, BUG-118): dropdown lista qualquer usuário com `p.Editar` em qualquer entidade. `TransacaoService.cs:73-75` (BUG-105) exige `p.Entidade == "ponto_entrega" && p.Editar`. | Residual do BUG-105: o dropdown oferece supervisores que a validação rejeita. |
| **NEW-08** | REAL · Média | BUG-138 | `TransacoesControllers.cs:553-559` (`Nova` GET) não verifica `ExigirConfirmacao`; o POST (`:568-572`) bloqueia. | Residual do BUG-106: o usuário preenche a troca inteira só para ser recusado no submit. |
| **NEW-09** | REAL · Média | BUG-139 | `FuncionariosController.cs:362`: `filtro.Tipo = funcaoId.ToString()` — `RelatorioFiltro` (`RelatorioDtos.cs:6-34`) não tem `FuncaoId` e `ExportacaoDadosService.QueryFuncionarios` (`:60-74`) não lê `Tipo`. | Filtro de função da listagem é silenciosamente ignorado ao exportar. |
| **NEW-10** | PARCIAL · Média | BUG-140 | **Reais:** (a) `AccountController.cs:340-342` `POST /redefinir-senha` sem `[EnableRateLimiting]` (e `POST /convite` `:389-391` idem); (b) `RedefinirSenha` (`:356-374`) não recheca `user.Ativo` (token emitido com conta ativa pode ser usado depois de desativada); (d) `ConfigControllers.cs:377-393` `AlternarAtivo` não gira `SecurityStamp`; (e) `FuncionariosController.AplicarDesligamentoAsync` (`:206+`) não seta `func.AcessoWeb = false`; (f) `AccountController.TwoFactor` (`:106-127`) não audita falhas nem chama `AccessFailedAsync`. | **Improcedentes:** "`RedefinirSenha` não gira `SecurityStamp`" — `UserManager.ResetPasswordAsync` → `UpdatePasswordHash` → `UpdateSecurityStampInternal` (gira sim); "`TrocarSenha` não invalida outras sessões" — `ChangePasswordAsync` gira o stamp e `RefreshSignInAsync` renova a sessão atual; as demais sessões são invalidadas pelo `SecurityStampValidator` (intervalo padrão de 30 min, `Program.cs:67-97` não altera). Impacto do (d) é baixo porque o middleware já consulta `u.Ativo` em cada request (`Middlewares.cs:85-97`). |
| **NEW-11** | REAL · Média | BUG-141 | `deploy/face-engine/main.py`: `verificar_chave` (`:65-67`) usa `!=` e é fail-open com `API_KEY` vazia; `_check_liveness` (`:316`) usa `f.get("is_real", True)` (fail-open) e não tem fallback `opencv`; `_try_init_deepface` (`:158-190`) faz warm-up com `img_path=[[255,255,255]]*1` inválido e `_ensure_initialized` (`:193-195`) não tem lock; `verificar_real` (`:357-358`) usa `max(sims)`; `EnrollRequest`/`VerifyRequest` (`:54-62`) sem teto de quantidade/tamanho de frames. | Fail-open da API key é o contrato documentado (`:20`) e em prod a chave é configurada (compose); ainda assim é hardening válido. `max(sims)` é escolha de produto (decisão). |
| **NEW-12** | REAL · Média | BUG-142 | `Rules.cs:31-32`: `SomenteAlfanumerico` usa `char.IsLetterOrDigit` (aceita `Ç`, `É`, `Á` e dígitos não-ASCII); `CnpjValido` (`:11-21`) usa `char.IsDigit` para os DVs. | Deve restringir a ASCII `[0-9A-Z]` (teste atual em `CnpjAlfanumericoTests.cs` não cobre Unicode). |
| **NEW-13** | REAL · Média/Baixa | BUG-143 | `Interceptors.cs:142`: lista de omissão do `Snapshot` tem `RowVersion, SenhaDispositivoHash, ImagemSha256, TemplateProtegido, TokenHash, CodigoPareamentoHash, ChaveHash` — **falta `SegredoCriptografado`** (Webhook, `ConfigControllers.cs:748`). | O que vaza é o ciphertext (Data Protection, truncado em 300 chars), não o segredo em claro. |
| **NEW-14** | REAL · Média/Baixa | BUG-144 | `ponto-entrega.js:153-155`: se `POST /desafio` falhar, `catch (_) { /* segue sem desafio */ }`; `PontoEntregaController.cs:317-341`: sem `DesafioId` válido, cria `VerificacaoFacial` on-the-fly. | Enfraquece o fluxo de desafio explícito (BUG-087); sem impacto direto na identidade (o motor ainda decide). |
| **NEW-15** | REAL (parcial) · Baixa | BUG-145 | `ExportImportEmail.cs:104-114`: `CsvCampo` checa `= + - @` após `TrimStart()` — **não** lista `\t`/`\r`, mas `TrimStart()` já remove esses brancos antes da checagem (não explorável). `ImportService.LerAsync` (`:152-160`): faz `Split('\n')` antes de tratar aspas → campos multilinha entre aspas quebram. | Real: parser CSV multilinha. Improcedente na prática: `\t`/`\r` iniciais. |
| **NEW-16** | REAL · Baixa | BUG-146 | `EstoqueControllers.cs:177-180` (`ExcluirTamanho`): só checa `SaldosEstoque`, `RetiradaItens`, `MovimentacoesEstoque` — faltam `DevolucaoItens`, `TrocaItens`, `MaquinaCanais`, `FuncionarioTamanhosFixados`. `:219` (`ExcluirCertificado`): só `SaldosEstoque`/`RetiradaItens`. `:416-418` (`ArmazensController.Excluir`): não checa `PontosEntrega`/`EntregasPendentes`. `:271-326` (`ProdutosController.Importar`): não roda `ProdutoValidator`, não audita e sobrescreve campos ausentes no modo atualizar (`:306-307`; `PermiteDevolucao` ausente vira `true`). | FKs de Tamanho/Certificado são `NoAction` (`AppDbContext.cs:251-252,327,354-355,371,522-523`): exclusão referenciada gera `DbUpdateException` → **500**, não mensagem amigável. |
| **NEW-17** | REAL (agrupado) · Baixa | BUG-147 | Confirmados: (1) `ConfigControllers.cs:695` aceita prefixo até 128 para IPv4 (`/99` salvo; `IpRules.cs:33` depois nunca casa); (2) `ExportacaoDadosService.cs:522-572` — `File.Delete(caminhoTemp)` fora de `finally` e com o `FileStream ms` (`using var`) ainda aberto (no Windows o delete falha silenciosamente e o `.zip` vaza; no Linux o unlink funciona); (3) `NotificacaoService.cs:117-128` — falha no 2º e-mail marca `Falha` e o retry reenvia ao 1º; (4) `ConfigControllers.cs:555-563` — disparo manual chama `DispararAsync(EmpresaId, alerta.Tipo)` (dispara todos os alertas ativos do tipo) e cai no dedup de 6h (`NotificacaoService.cs:104-108`); (5) `NotificacaoService.cs:185` — `HttpResponseMessage` sem `using`; (6) `TransacaoService.cs:779` e `:966` — catch `DbUpdateException` de devolução/troca não reconsulta `ChaveIdempotencia` (a retirada reconsulta em `:587-590`); (7) `FichaService.cs:173` e `:197` — consulta `ProdutoCertificados` duas vezes (duas queries); (8) `Jobs.cs:72-74` — `EntregarWebhook` retorna com `Bypass=true` se `empresaId==null`; (9) `TokenService.cs:44-48` — `MarcarUsadoAsync` sem chamadores e incompatível com `AsNoTracking` (`ValidarAsync` `:38`). | Subitem não filtrar `Status == Entregue` em devoluções/trocas na ficha (`FichaService.cs:170-172,193-195`): factual, mas **sem impacto hoje** — nenhum fluxo grava `Devolucao`/`Troca` com status ≠ `Entregue` (só `Retirada` recebe `Cancelada`, `PontoEntregaController.cs:65`). |

---

## 3. Bugs já abertos no `bugs.md` (Seção 4 da auditoria)

| ID | Status em `bugs.md` | Confirmação no código (`3f52f06`) |
|---|---|---|
| **BUG-120** | ABERTO | `git ls-files` confirma versionados `ops/teste-remoto/gerar-link-acesso.mjs`, `ops/teste-remoto/ultimo-link.txt` e todo `exemplos/concorrente/**`. |
| **BUG-124** | ABERTO | `Jobs.cs:55` (`ExportacaoJobs.RecalcularTempoUso`) chama `_notificacoes.DispararAsync(empresaId, TipoAlerta.TempoMaximoUso)`; job é enfileirado em toda retirada/devolução/troca. |
| **BUG-125** | ABERTO | `TransacoesControllers.cs:200, 382, 563` com `[EnableRateLimiting("login")]` (mesma política do login, 10/min por host/IP). **Nota da auditoria confirmada:** `Program.cs:259` `app.UseRateLimiter()` vem **antes** de `:260` `app.UseAuthentication()` — política por usuário autenticado exige inverter. (Reproduzido no gate de 2026-12-30: baterias E2E seguidas tomaram 429.) |
| **BUG-126** | ABERTO | `TransacaoService.cs:400` valida (`ConstruirValidarAsync`) antes de `BeginTransactionAsync` (`:423`); locks `:428-440` só de saldo, sem `AppLock.RecursoFuncionario`. |
| **BUG-127** | ABERTO | Confirmado na rodada 3 (filtros/relatórios/fichas; inalterado no `3f52f06`). |

---

## 4. Melhorias recomendadas (Seção 5) — verificação

| # | Veredito | Evidência |
|---|---|---|
| 1 | Confirmada | `NotificacaoService.cs:173-174` cria `HttpClientHandler` + `HttpClient` novos a cada entrega; `HttpFaceBiometriaService` (singleton, `DependencyInjection.cs:31`) cria um `HttpClient` no ctor (`FaceBiometriaServices.cs:217`) sem `PooledConnectionLifetime`; DNS rebinding do webhook já em BUG-133. |
| 2 | Confirmada | `CoreServices.cs:127` grava `EmpresaId = empresaId ?? Guid.Empty` e depende de o interceptor preencher via `ITenantEntity` (`Interceptors.cs:89-90`); `AuditLog` é `ITenantEntity` (`Core.cs:74`). |
| 3 | Confirmada | `ApiV1Controller.cs:141-186`: `/devolucoes`, `/trocas`, `/treinamentos/registros` sem filtros `inicio`/`fim`, sem `tamanho`/`certificadoNumero`; `ApiChave` (`Configuracoes.cs:45-53`) não tem escopos (só `IpsPermitidos`/`ExpiraEm`). |
| 4 | Confirmada | `PontoEntregaController.cs:62-79` grava `Retirada` `Cancelada` com itens em cada falha; `HomeController.cs:43` conta `Status == Cancelada` como `Falha` no Dashboard; `NotificacaoService.cs:90` também as trata como falha. |
| 5 | Confirmada | `deploy/docker-compose.prod.yml` sem `read_only`/`tmpfs`; `DataProtection:CertificateThumbprint` opcional (só warning, `Program.cs:60-63`); SMTP usa `StartTlsWhenAvailable` (`ExportImportEmail.cs:245`) — não obrigatório; `Rules.cs:109` `SlugsReservados` = só `admin`, `www`. |
| 6 | Confirmada | `CoreServices.cs:92-102` `TestarEscritaAsync` grava, checa e apaga arquivo a cada `/health/ready` (`Program.cs:283-297`). |
| 7 | Confirmada | `Middlewares.cs:30` sem `TrimEnd('.')` no Host; o bypass antecipado (`:24`) só cobre `/health,/internal/caddy,/css,/js,/lib,/favicon` — `/manifest.webmanifest`, `/sw.js`, `/img` passam pelos redirecionamentos de `DeveTrocarSenha`/`Requer2FA` (`:108-119`). |
| 8 | Confirmada | `TransacaoService.cs` 1062 linhas, `ConfigControllers.cs` 796, `TransacoesControllers.cs` 643; build Release com 15 avisos pré-existentes (CS0618/CS860x/ASP0026). |

---

## 5. Achado adicional (fora do arquivo auditado)

- **BUG-148 (Baixa, aberto):** a autorização R03 da troca, adicionada no BUG-118 (`TrocaItem.TamanhoAutorizado/AutorizadoPor/MotivoAutorizacao`), ainda não é exibida/exportada: `FichaService.cs:212` grava `Autorizacao = "-"` para trocas e `ExportacaoDadosService.TabelaTrocas` (`:344-369`) não tem colunas de autorização. Não é regressão — é uma pendência da correção do BUG-118.

---

## 6. O que NÃO se confirmou (improcedências / sem impacto)

1. **NEW-03 · `::ffff:127.0.0.1`:** em .NET 10 `IPAddress.IsLoopback(::ffff:127.0.0.1)` retorna `true` — esse endereço específico já é bloqueado. O bypass é real para `::ffff:169.254.169.254`, `::ffff:10.x/8`, ULA `fc00::/7` e `::` (verificado empiricamente). A conclusão do item permanece: **real**, com o exemplo corrigido.
2. **NEW-10 · "`RedefinirSenha` não gira `SecurityStamp`":** improcedente. `UserManager.ResetPasswordAsync` chama `UpdatePasswordHash`, que chama `UpdateSecurityStampInternal` (gira o stamp).
3. **NEW-10 · "`TrocarSenha` não invalida outras sessões":** improcedente. `ChangePasswordAsync` gira o stamp; `RefreshSignInAsync` renova a sessão atual; as demais são invalidadas pelo `SecurityStampValidator` (intervalo padrão 30 min — não alterado em `Program.cs`).
4. **NEW-15 · CSV injection `\t`/`\r`:** inócuo. `CsvCampo` faz `TrimStart()` antes de checar o primeiro caractere, e `TrimStart()` remove `\t`/`\r` (e espaços), então `= + - @` precedidos por tab/CR já são neutralizados.
5. **NEW-17 · filtro `Status == Entregue` em devoluções/trocas na ficha:** factual (não filtra), mas sem impacto atual — não existe fluxo que grave `Devolucao`/`Troca` com status diferente de `Entregue` (só `Retirada` é gravada como `Cancelada`).

Itens já mapeados que a auditoria reforça (não são novos): `BUG-055` (NEW-06), `BUG-104` (NEW-01), `BUG-105` (NEW-07), `BUG-106` (NEW-08), `BUG-110` (NEW-04), `BUG-058` (NEW-03), `BUG-070` (NEW-15), `BUG-087` (NEW-14), `BUG-090` (NEW-12), `BUG-101`/`BUG-103` (NEW-10). Em todos os casos são **residuais/lacunas da correção anterior**, não regressões do `3f52f06`.

---

## 7. Plano de ação sugerido (aguardando aprovação — nada corrigido ainda)

**Fase 1 — Segurança (prioridade imediata)**
1. BUG-131 (NEW-01): trocar `GetUserAsync(User)` por `_signIn.GetTwoFactorAuthenticationUserAsync()` no `AdminController.TwoFactor`; incluir auditoria/lockout no `AccountController.TwoFactor` (parte do BUG-140).
2. BUG-133 (NEW-03): normalizar `IsIPv4MappedToIPv6` + bloquear `fc00::/7` e `::`; chamar `HostPermitidoAsync` em `CriarWebhook`; `SocketsHttpHandler.ConnectCallback` + `using var resp`.
3. BUG-134 (NEW-04): aplicar `SetoresPermitidos`/`FuncionarioNoEscopoAsync` em `PontoEntregaController` (`Index`, `CarregarPendenteAsync`, `Cancelar`), `FichasController.Emitir` (`ViewBag.Emitidas`) e `TreinamentosController` (`Detalhe`, `ExcluirRegistro`).
4. BUG-140 (NEW-10, partes reais): rate-limit em `POST /redefinir-senha` e `/convite`; checar `user.Ativo` antes de resetar; girar stamp em `AlternarAtivo`; `func.AcessoWeb = false` no `AplicarDesligamentoAsync`; auditoria/`AccessFailed` no 2FA do tenant.
5. BUG-132 (NEW-02): estender `DeveTrocarSenha`/`Requer2FA` ao host AdminRC (login/middleware) e BUG-143 (NEW-13): omitir `SegredoCriptografado` no `Snapshot`.
6. BUG-120: operacional (repo privado, remover `ops/teste-remoto/ultimo-link.txt`, `exemplos/concorrente/**`, senha via env, rotacionar credenciais).

**Fase 2 — Regras de negócio e concorrência**
7. BUG-126 e BUG-124 (já abertos, confirmados): lock por funcionário + revalidação dentro da transação; remover disparo de alerta do job `RecalcularTempoUso`.
8. BUG-125: inverter `UseAuthentication`/`UseRateLimiter` e criar política `transacoes` por usuário + contador separado de senha R03.
9. BUG-127 (já aberto): incluir `Desligado` nos filtros/relatórios/fichas.
10. BUG-136/137/138 (NEW-06/07/08): incluir trocas no `RetiradaPreparoService`; filtrar supervisores por `ponto_entrega`; checar `ExigirConfirmacao` no GET da troca.
11. BUG-139 (NEW-09): `FuncaoId` no `RelatorioFiltro`/`QueryFuncionarios`.

**Fase 3 — Frontend, validações e motor facial**
12. BUG-135 (NEW-05): alternar `required`/`disabled` via JS (ou remover) em `Trocas/Nova`/`Retiradas/Nova`; `data-validar-devolucao` só em linhas marcadas e `max !== ""`.
13. BUG-141 (NEW-11): `hmac.compare_digest`, fail-closed da API key em prod, `is_real is True` + fallback `opencv`, lock + warm-up real, mediana/maioria no `score`, teto de frames.
14. BUG-142 (NEW-12), BUG-144 (NEW-14), BUG-145 (NEW-15), BUG-146 (NEW-16), BUG-147 (NEW-17), BUG-148 (extra): conforme detalhado nas tabelas.

**Fase 4 — Melhorias estruturais (Seção 5)**
15. Itens 1–8 da §4 (IHttpClientFactory/ConnectCallback, AuditService×ITenantContext, API v1 scopes/filtros, separar falhas de `Retiradas`, hardening de deploy/SMTP/slugs, healthcheck sem escrita, middleware trim/manifest/sw/img, decomposição de arquivos).

---

## 8. Estado do repositório

- Nenhum arquivo de código-fonte alterado nesta rodada.
- `bugs.md`: BUG-131..148 registrados como `ABERTO` (tabela-resumo, bloco detalhado e registro de rodada).
- Nota: a auditoria citou `dotnet build` com código 1 e 0 erros no sandbox dela; neste host o build Release do `3f52f06` compila com 0 erros (15 avisos pré-existentes) — não há evidência de problema de build.
