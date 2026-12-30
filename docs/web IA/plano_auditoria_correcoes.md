# Auditoria de Código e Plano de Correção — NewWebEpi

> **Escopo analisado:** commit `3f52f06` (`src/NewWebEpi.{Domain,Application,Infrastructure,Web}`, `wwwroot/js/*`, `deploy/face-engine/main.py`, `deploy/Caddyfile.prod`, `deploy/docker-compose.prod.yml`, `deploy/Dockerfile`, `ops/teste-remoto/`).  
> **Nota sobre build:** a execução local de `dotnet build` no ambiente sandbox retornou código 1 com `0 Aviso(s) / 0 Erro(s)` (sem saída detalhada de falha de compilação); todos os achados abaixo foram verificados diretamente no código-fonte.

---

## 1. Resumo Executivo

A base está madura e já passou por 5 rodadas de correções (`BUG-001..130`), com boas práticas em RLS, `sp_getapplock`, `RowVersion`, HMAC com timestamp/nonce, CSP e Data Protection. Mesmo assim, foram identificados:

- **5 bugs já abertos no `bugs.md`** (confirmados no código): `BUG-120`, `BUG-124`, `BUG-125`, `BUG-126` e `BUG-127`.
- **17 novos bugs / fragilidades** (5 Críticos/Altos, 12 Médios/Baixos), incluindo falhas reais de 2FA do AdminRC, SSRF IPv6, quebra de restrição de setores (IDOR intra-tenant), bloqueio de formulários parciais de Troca/Retirada, divergência entre UI e regras de servidor (R03 e R05/troca) e hardening do `face-engine` Python.
- **8 melhorias estruturais e operacionais** recomendadas para pós-correção.

---

## 2. Bugs Críticos e Altos (Novos)

| ID | Severidade | Localização | Problema | Impacto |
|---|---|---|---|---|
| **NEW-01** | Crítica | [AdminController.cs](file:///d:/Projetos%20IA/newWebEpi/src/NewWebEpi.Web/Controllers/AdminController.cs#L105-L120) | `TwoFactor` POST chama `_users.GetUserAsync(User)`. Durante o desafio 2FA o principal está no cookie `Identity.TwoFactorUserId`, não no cookie de sessão — logo `pendente` é **sempre `null`**. | A auditoria de falhas/bloqueio 2FA do AdminRC e a mensagem explícita de lockout (BUG-104) nunca executam. |
| **NEW-02** | Alta | [AdminController.cs](file:///d:/Projetos%20IA/newWebEpi/src/NewWebEpi.Web/Controllers/AdminController.cs#L77-L86), [Middlewares.cs](file:///d:/Projetos%20IA/newWebEpi/src/NewWebEpi.Web/Middleware/Middlewares.cs#L95-L119) | `TenantResolutionMiddleware` só impõe `DeveTrocarSenha` e `Requer2FA` dentro de `if (slug != null && empresa != null && user != null)`, e `AdminController.Login` não verifica nenhum dos dois flags. | AdminRC com senha provisória ou `Requer2FA = true` sem 2FA ativo acessa `/admin` diretamente. |
| **NEW-03** | Alta | [WebhookSeguranca.cs](file:///d:/Projetos%20IA/newWebEpi/src/NewWebEpi.Infrastructure/Services/WebhookSeguranca.cs#L42-L59), [ConfigControllers.cs](file:///d:/Projetos%20IA/newWebEpi/src/NewWebEpi.Web/Controllers/ConfigControllers.cs#L741-L744) | (1) `EhPrivadoOuProibido` não normaliza `IsIPv4MappedToIPv6` (ao contrário de [IpRules.cs](file:///d:/Projetos%20IA/newWebEpi/src/NewWebEpi.Application/IpRules.cs#L8)) e não bloqueia IPv6 ULA (`fc00::/7`) nem `::`. (2) `CriarWebhook` chama só `UrlPermitida` (não chama `HostPermitidoAsync` apesar do comentário). (3) `WebhookService` resolve DNS e depois abre `HttpClient` separado (*DNS rebinding* / TOCTOU). | Possível bypass de anti-SSRF em webhooks para `::ffff:127.0.0.1`, `::ffff:169.254.169.254` ou rede interna. |
| **NEW-04** | Alta | [PontoEntregaController.cs](file:///d:/Projetos%20IA/newWebEpi/src/NewWebEpi.Web/Controllers/PontoEntregaController.cs#L42-L53), [L129-L135](file:///d:/Projetos%20IA/newWebEpi/src/NewWebEpi.Web/Controllers/PontoEntregaController.cs#L129-L135), [FichasControllers.cs](file:///d:/Projetos%20IA/newWebEpi/src/NewWebEpi.Web/Controllers/FichasControllers.cs#L313), [OperacaoControllers.cs](file:///d:/Projetos%20IA/newWebEpi/src/NewWebEpi.Web/Controllers/OperacaoControllers.cs#L251-L253), [L399-L407](file:///d:/Projetos%20IA/newWebEpi/src/NewWebEpi.Web/Controllers/OperacaoControllers.cs#L399-L407) | Restrição de setores (`Tenant.SetoresPermitidos`) não é aplicada em: (a) `PontoEntregaController.Index` e `CarregarPendenteAsync`; (b) `FichasController.Emitir` GET (`ViewBag.Emitidas`); (c) `TreinamentosController.Detalhe` (`ViewBag.Registros`) e `ExcluirRegistro`. | IDOR intra-tenant: operador restrito ao Setor B visualiza/confirma/cancela entregas, vê fichas emitidas e vê/apaga registros de treinamento do Setor A. |
| **NEW-05** | Alta | [Trocas/Nova.cshtml](file:///d:/Projetos%20IA/newWebEpi/src/NewWebEpi.Web/Views/Trocas/Nova.cshtml#L105-L115), [Retiradas/Nova.cshtml](file:///d:/Projetos%20IA/newWebEpi/src/NewWebEpi.Web/Views/Retiradas/Nova.cshtml#L113), [app.js](file:///d:/Projetos%20IA/newWebEpi/src/NewWebEpi.Web/wwwroot/js/app.js#L155-L169) | Atributo `required` fixo em `novoProduto_@i`/`novoTamanho_@i` (Troca) e `tamanho_@pid` (Retirada) bloqueia o submit mesmo quando as linhas estão **desmarcadas**. Em `app.js`, `data-validar-devolucao` valida linhas desmarcadas e trata `inp.max === ""` como `Number("") === 0`. | Usuário não consegue registrar troca/retirada parcial sem preencher todos os itens não selecionados. |

---

## 3. Bugs Médios e Baixos (Novos)

| ID | Severidade | Localização | Problema |
|---|---|---|---|
| **NEW-06** | Média | [RetiradaPreparoService.cs](file:///d:/Projetos%20IA/newWebEpi/src/NewWebEpi.Infrastructure/Services/RetiradaPreparoService.cs#L57-L60) | Histórico para status de uso/R05 ignora `Trocas` (`ProdutoNovoId`), divergindo de `TransacaoService` (BUG-055). Tela exibe EPI recém-trocado como vencido. |
| **NEW-07** | Média | [RetiradaPreparoService.cs](file:///d:/Projetos%20IA/newWebEpi/src/NewWebEpi.Infrastructure/Services/RetiradaPreparoService.cs#L25-L31), [TransacoesControllers.cs](file:///d:/Projetos%20IA/newWebEpi/src/NewWebEpi.Web/Controllers/TransacoesControllers.cs#L517-L523) | Dropdown de supervisores (R03) lista qualquer usuário com `p.Editar` em qualquer entidade, mas `ValidarSupervisorR03Async` exige `p.Entidade == "ponto_entrega" && p.Editar` (BUG-105). |
| **NEW-08** | Média | [TransacoesControllers.cs](file:///d:/Projetos%20IA/newWebEpi/src/NewWebEpi.Web/Controllers/TransacoesControllers.cs#L539-L545) | `TrocasController.Nova` GET não verifica `ConfiguracoesBiometria.ExigirConfirmacao` (o POST bloqueia depois que o usuário preenche tudo). |
| **NEW-09** | Média | [FuncionariosController.cs](file:///d:/Projetos%20IA/newWebEpi/src/NewWebEpi.Web/Controllers/FuncionariosController.cs#L341), [ExportacaoDadosService.cs](file:///d:/Projetos%20IA/newWebEpi/src/NewWebEpi.Infrastructure/Services/ExportacaoDadosService.cs#L61-L74) | `FuncionariosController.Exportar` envia `funcaoId` em `filtro.Tipo`, que `QueryFuncionarios` nunca lê. Filtro de função é silenciosamente ignorado na exportação. |
| **NEW-10** | Média | [AccountController.cs](file:///d:/Projetos%20IA/newWebEpi/src/NewWebEpi.Web/Controllers/AccountController.cs#L105-L126), [L316-L349](file:///d:/Projetos%20IA/newWebEpi/src/NewWebEpi.Web/Controllers/AccountController.cs#L316-L349), [ConfigControllers.cs](file:///d:/Projetos%20IA/newWebEpi/src/NewWebEpi.Web/Controllers/ConfigControllers.cs#L379-L392), [FuncionariosController.cs](file:///d:/Projetos%20IA/newWebEpi/src/NewWebEpi.Web/Controllers/FuncionariosController.cs#L204-L234) | (a) `POST /redefinir-senha` sem `[EnableRateLimiting]`; (b) `RedefinirSenha` altera senha de conta inativa (`!user.Ativo`) e não gira `SecurityStamp`; (c) `TrocarSenha` não invalida outras sessões; (d) `UsuariosController.AlternarAtivo` não gira `SecurityStamp` ao desativar; (e) `AplicarDesligamentoAsync` não seta `func.AcessoWeb = false`; (f) `AccountController.TwoFactor` não audita falhas/lockout de 2FA. |
| **NEW-11** | Média | [deploy/face-engine/main.py](file:///d:/Projetos%20IA/newWebEpi/deploy/face-engine/main.py#L65-L67), [L156-L185](file:///d:/Projetos%20IA/newWebEpi/deploy/face-engine/main.py#L156-L185), [L303-L318](file:///d:/Projetos%20IA/newWebEpi/deploy/face-engine/main.py#L303-L318), [L347-L348](file:///d:/Projetos%20IA/newWebEpi/deploy/face-engine/main.py#L347-L348) | (a) `verificar_chave` usa `!=` (timing) e é *fail-open* se `FACE_ENGINE_API_KEY` vier vazia; (b) `_check_liveness` usa `f.get("is_real", True)` (*fail-open*) e não tem fallback `opencv`; (c) `_try_init_deepface` tem warm-up quebrado (`img_path=[[255,255,255]]*1`) e não usa lock na inicialização; (d) `verificar_real` usa `max(sims)` (1 frame parecido entre 3 aprova); (e) sem teto de quantidade de frames em `EnrollRequest`/`VerifyRequest`. |
| **NEW-12** | Média | [Rules.cs](file:///d:/Projetos%20IA/newWebEpi/src/NewWebEpi.Application/Rules.cs#L11-L32) | `CnpjValido` usa `char.IsLetterOrDigit`, que aceita caracteres Unicode acentuados (`Ç`, `É`, `Á`). Deve aceitar apenas ASCII `[0-9A-Z]`. |
| **NEW-13** | Média | [Interceptors.cs](file:///d:/Projetos%20IA/newWebEpi/src/NewWebEpi.Infrastructure/Persistence/Interceptors.cs#L148) | `Webhook.SegredoCriptografado` não está na lista de campos sensíveis omitidos no `Snapshot` da auditoria (grava prefixo do ciphertext em `AuditLogs`). |
| **NEW-14** | Média | [PontoEntregaController.cs](file:///d:/Projetos%20IA/newWebEpi/src/NewWebEpi.Web/Controllers/PontoEntregaController.cs#L343-L353), [ponto-entrega.js](file:///d:/Projetos%20IA/newWebEpi/src/NewWebEpi.Web/wwwroot/js/ponto-entrega.js#L141-L143) | Se `POST /desafio` falhar, o JS ignora o erro e envia `desafioId: null`; o controller aceita e cria um desafio on-the-fly, burlando o fluxo de desafio explícito. |
| **NEW-15** | Baixa | [ExportImportEmail.cs](file:///d:/Projetos%20IA/newWebEpi/src/NewWebEpi.Infrastructure/Services/ExportImportEmail.cs#L101-L109), [L142-L157](file:///d:/Projetos%20IA/newWebEpi/src/NewWebEpi.Infrastructure/Services/ExportImportEmail.cs#L142-L157) | Proteção contra CSV Injection omite `\t` e `\r` iniciais; parser CSV faz `Split('\n')` antes de tratar aspas, quebrando campos multilinhas entre aspas. |
| **NEW-16** | Baixa | [EstoqueControllers.cs](file:///d:/Projetos%20IA/newWebEpi/src/NewWebEpi.Web/Controllers/EstoqueControllers.cs#L186-L197), [L229-L237](file:///d:/Projetos%20IA/newWebEpi/src/NewWebEpi.Web/Controllers/EstoqueControllers.cs#L229-L237), [L277-L315](file:///d:/Projetos%20IA/newWebEpi/src/NewWebEpi.Web/Controllers/EstoqueControllers.cs#L277-L315), [L412-L422](file:///d:/Projetos%20IA/newWebEpi/src/NewWebEpi.Web/Controllers/EstoqueControllers.cs#L412-L422) | `ExcluirTamanho` não checa `DevolucaoItens`/`TrocaItens`/`MaquinaCanais`/`FuncionarioTamanhosFixados`; `ExcluirCertificado` não checa `MovimentacoesEstoque`/`DevolucaoItens`/`TrocaItens`/`MaquinaCanais`; `ArmazensController.Excluir` não checa `PontosEntrega`/`EntregasPendentes`; `ProdutosController.Importar` não roda `ProdutoValidator`, não audita e sobrescreve campos ausentes no modo `atualizar`. |
| **NEW-17** | Baixa | [ConfigControllers.cs](file:///d:/Projetos%20IA/newWebEpi/src/NewWebEpi.Web/Controllers/ConfigControllers.cs#L555-L563), [L696](file:///d:/Projetos%20IA/newWebEpi/src/NewWebEpi.Web/Controllers/ConfigControllers.cs#L696), [ExportacaoDadosService.cs](file:///d:/Projetos%20IA/newWebEpi/src/NewWebEpi.Infrastructure/Services/ExportacaoDadosService.cs#L473-L515), [NotificacaoService.cs](file:///d:/Projetos%20IA/newWebEpi/src/NewWebEpi.Infrastructure/Services/NotificacaoService.cs#L116-L127), [L168-L185](file:///d:/Projetos%20IA/newWebEpi/src/NewWebEpi.Infrastructure/Services/NotificacaoService.cs#L168-L185), [TransacaoService.cs](file:///d:/Projetos%20IA/newWebEpi/src/NewWebEpi.Infrastructure/Services/TransacaoService.cs#L778), [FichaService.cs](file:///d:/Projetos%20IA/newWebEpi/src/NewWebEpi.Infrastructure/Services/FichaService.cs#L168-L215), [Jobs.cs](file:///d:/Projetos%20IA/newWebEpi/src/NewWebEpi.Infrastructure/Jobs/Jobs.cs#L68-L76), [TokenService.cs](file:///d:/Projetos%20IA/newWebEpi/src/NewWebEpi.Infrastructure/Services/TokenService.cs#L44-L48) | Pequenas inconsistências: CIDR IPv4 aceita `/99`; `caminhoTemp` do ZIP só é removido fora de `finally`; falha no 2º e-mail de alerta reenvia ao 1º no retry; disparo manual de alerta cai no dedup de 6h e dispara o tipo inteiro; `HttpResponseMessage` não sofre `using` em `WebhookService`; `RegistrarDevolucaoAsync`/`RegistrarTrocaAsync` não checam `ChaveIdempotencia` no `catch (DbUpdateException)`; `FichaService` consulta `ProdutoCertificados` duas vezes e não filtra `Status == Entregue` em devoluções/trocas; `EntregarWebhook` retorna com `Bypass = true` se `empresaId == null`; `TokenService.MarcarUsadoAsync` é código morto incompatível com `AsNoTracking`. |

---

## 4. Bugs Já Abertos em `bugs.md` (Confirmados)

| ID | Severidade | Status | Detalhe adicional desta auditoria |
|---|---|---|---|
| **BUG-120** | Crítica | ABERTO | `git ls-files` confirmou `ops/teste-remoto/gerar-link-acesso.mjs`, `ops/teste-remoto/ultimo-link.txt` e `exemplos/concorrente/**` ainda versionados. |
| **BUG-124** | Média | ABERTO | Confirmado em [Jobs.cs](file:///d:/Projetos%20IA/newWebEpi/src/NewWebEpi.Infrastructure/Jobs/Jobs.cs#L50-L58): `RecalcularTempoUso` chama `_notificacoes.DispararAsync(empresaId, TipoAlerta.TempoMaximoUso)`. |
| **BUG-125** | Média | ABERTO | Confirmado em [TransacoesControllers.cs](file:///d:/Projetos%20IA/newWebEpi/src/NewWebEpi.Web/Controllers/TransacoesControllers.cs#L201) (e `:384`, `:552`). **Atenção:** em [Program.cs](file:///d:/Projetos%20IA/newWebEpi/src/NewWebEpi.Web/Program.cs#L251-L252), `app.UseRateLimiter()` roda **antes** de `app.UseAuthentication()`, então uma política particionada por usuário autenticado exige inverter essa ordem. |
| **BUG-126** | Média | ABERTO | Confirmado em [TransacaoService.cs](file:///d:/Projetos%20IA/newWebEpi/src/NewWebEpi.Infrastructure/Services/TransacaoService.cs#L395-L435): validação R05 ocorre antes do `BeginTransactionAsync` e falta `AppLock.RecursoFuncionario`. |
| **BUG-127** | Média | ABERTO | Confirmado em `FiltrosHelper.OpcoesAsync`, `DevolucoesController.MontarNovaAsync`, `TrocasController.MontarNovaAsync` e `FichasController.Emitir`/`Lote`. |

---

## 5. Melhorias Recomendadas

1. **HttpClient / DNS:** migrar `HttpFaceBiometriaService` e `WebhookService` para `IHttpClientFactory` / `SocketsHttpHandler` com `PooledConnectionLifetime = 2min` (evita IP obsoleto após restart do `face-engine` e exaustão de sockets em webhooks) e `ConnectCallback` com validação de IP (elimina *DNS rebinding*).
2. **Desacoplar `AuditService` do interceptor:** injetar `ITenantContext` em `AuditService` (não depender de `AuditSaveChangesInterceptor` corrigir `Guid.Empty`).
3. **API v1:** adicionar escopos/permissões por `ApiChave`, filtros `inicio`/`fim` em `/devolucoes`, `/trocas` e `/treinamentos/registros`, e campos `tamanho`/`certificadoNumero` nas respostas.
4. **Separar tentativas recusadas da tabela `Retiradas`:** atualmente falhas de confirmação no Ponto de Entrega criam `Retirada` com `Status = Cancelada`, inflando o card "Falha" no Dashboard e poluindo consultas históricas/API. Uma tabela/entidade própria (ou filtro explícito no Dashboard/API) evita ambiguidade.
5. **Segurança de deploy e SMTP:**
   - Adicionar `read_only: true` + `tmpfs: /tmp` no serviço `web` em `docker-compose.prod.yml`.
   - Configurar `DataProtection:CertificateThumbprint` (ou mecanismo equivalente Linux/PFX) para cifrar o key-ring em produção.
   - Tornar TLS obrigatório no SMTP (`SecureSocketOptions.StartTls`) quando credenciais estiverem definidas (flag `Email:RequireTls`).
   - Expandir `Regras.SlugsReservados` (`api`, `hangfire`, `health`, `static`, `cdn`, `mail`, `smtp`).
6. **Healthcheck `/health/ready`:** evitar gravar/apagar arquivo em disco a cada probe (ex.: testar permissão/espaço ou fazer cache de 60s do teste de escrita).
7. **Middleware de tenant:** aplicar `.TrimEnd('.')` no `Host` e liberar `/manifest.webmanifest`, `/sw.js`, `/img` dos redirecionamentos de `DeveTrocarSenha`/`Requer2FA`.
8. **Manutenibilidade:** quebrar `TransacaoService.cs` (1062 linhas), `ConfigControllers.cs` (796 linhas) e `TransacoesControllers.cs` (643 linhas) em arquivos menores por módulo após estabilizar as correções; investigar e zerar os ~15 avisos de compilação pré-existentes.

---

## 6. Plano de Correção e Implementação

### Fase 1 — Segurança Crítica e Operacional (prioridade imediata)
1. **BUG-120 (operacional):** parar túnel, tornar repositório privado, remover `ops/teste-remoto/ultimo-link.txt` e `exemplos/concorrente/**`, ler credenciais de `gerar-link-acesso.mjs` via variável de ambiente e rotacionar senhas expostas.
2. **NEW-01 & NEW-02 (AdminRC):** trocar `_users.GetUserAsync(User)` por `_signIn.GetTwoFactorAuthenticationUserAsync()` em `AdminController.TwoFactor`; exigir `DeveTrocarSenha` e `Requer2FA` para AdminRC no login/middleware.
3. **NEW-03 (SSRF Webhooks):** em `WebhookSeguranca.EhPrivadoOuProibido`, normalizar `IsIPv4MappedToIPv6` e bloquear `fc00::/7` e `::`; chamar `HostPermitidoAsync` em `CriarWebhook`; usar `SocketsHttpHandler.ConnectCallback` + `using var resp` em `WebhookService`.
4. **NEW-04 (IDOR intra-tenant por setor):** aplicar `Tenant.SetoresPermitidos` / `FuncionarioNoEscopoAsync` em `PontoEntregaController` (`Index` e `CarregarPendenteAsync`), `FichasController.Emitir` (`ViewBag.Emitidas`) e `TreinamentosController` (`Detalhe` e `ExcluirRegistro`).
5. **NEW-10 & NEW-13 (Contas e auditoria):** rate-limit em `POST /redefinir-senha`; bloquear reset de usuário inativo; girar `SecurityStamp` em `RedefinirSenha`, `TrocarSenha` e `AlternarAtivo`; setar `func.AcessoWeb = false` em `AplicarDesligamentoAsync`; auditar falhas 2FA no `AccountController`; adicionar `SegredoCriptografado` em `AuditSaveChangesInterceptor.Snapshot`.

### Fase 2 — Regras de Negócio, Concorrência e Fluxos Operacionais
6. **BUG-126 (concorrência na retirada):** mover `AppLock.RecursoFuncionario` para o início da transação em `ExecutarRetiradaAsync` e revalidar R05/R02/R04 dentro da transação.
7. **BUG-124 (e-mails duplicados):** remover `_notificacoes.DispararAsync(..., TipoAlerta.TempoMaximoUso)` de `ExportacaoJobs.RecalcularTempoUso` (manter apenas no job diário).
8. **BUG-125 (rate-limit):** mover `app.UseRateLimiter()` para **depois** de `app.UseAuthentication()` em `Program.cs`; criar política dedicada `transacoes` (ex.: 60/min por usuário autenticado) para `Retiradas`/`Devolucoes`/`Trocas`, mantendo `login` exclusivo para autenticação e um contador separado para tentativas de senha de supervisor R03.
9. **BUG-127 (desligados):** incluir funcionários `Desligado` (com rótulo visual `[Desligado]`) nos filtros de relatórios, devoluções e emissão/lote de fichas, mantendo bloqueio para novas retiradas/trocas.
10. **NEW-06, NEW-07, NEW-08 (consistência R03/R05/biometria):** incluir `Trocas` (`ProdutoNovoId`) em `RetiradaPreparoService`; filtrar supervisores por `p.Entidade == "ponto_entrega" && p.Editar` em `RetiradaPreparoService` e `TrocasController.MontarNovaAsync`; checar `ExigirConfirmacao` em `TrocasController.Nova` GET.

### Fase 3 — Frontend, Relatórios, Validações e Motor Facial
11. **NEW-05 (formulários parciais):** remover `required` estático em linhas desmarcadas de `Trocas/Nova.cshtml` e `Retiradas/Nova.cshtml` (ou alternar `required`/`disabled` via JS conforme o checkbox); corrigir `data-validar-devolucao` em `app.js` para validar apenas linhas marcadas e checar `inp.max !== ''`.
12. **NEW-09 (exportação funcionários):** adicionar `FuncaoId` em `RelatorioFiltro`, passar de `FuncionariosController.Exportar` e filtrar em `ExportacaoDadosService.QueryFuncionarios`.
13. **NEW-12, NEW-14, NEW-15, NEW-16, NEW-17:** corrigir `CnpjValido` para ASCII; exigir `desafioId` válido em `PontoEntregaController.Facial` e tratar erro de `POST /desafio` no JS; endurecer `CsvCampo` (`\t`, `\r`) e parser CSV; completar checagens de exclusão (`Tamanho`, `Certificado`, `Armazem`), `ProdutoValidator`/`FuncionarioValidator` + auditoria nas importações; corrigir CIDR IPv4, `finally` do ZIP temporário, `ChaveIdempotencia` em `Devolucao`/`Troca`, filtro `Status == Entregue` em devoluções/trocas na ficha, `Bypass` em `EntregarWebhook`, remover `MarcarUsadoAsync` e ajustar disparo manual de alertas.
14. **NEW-11 (`face-engine` Python + `HttpFaceBiometriaService`):** usar `hmac.compare_digest` e falhar fechado se `API_KEY` vazia em produção; corrigir `_check_liveness` (`is_real is True` + fallback `opencv`); adicionar lock e warm-up real em `_try_init_deepface`; trocar `max(sims)` por mediana/maioria; limitar tamanho/quantidade de frames; migrar `HttpFaceBiometriaService` para `SocketsHttpHandler` com `PooledConnectionLifetime`.

### Fase 4 — Melhorias Estruturais (pós-estabilização)
15. Implementar melhorias da Seção 5 conforme priorização de roadmap (escopos de API, separação de tentativas recusadas de `Retiradas`, hardening do container `web`/DP keys, decomposição de arquivos grandes).

---

## 7. Estratégia de Verificação e Testes

| Fase | Testes automatizados a adicionar / executar | Critério de aceite |
|---|---|---|
| Fase 1 | Unitários: `WebhookSegurancaTests` (IPv6 mapeado, ULA, `::`), `AuditSaveChangesInterceptor` (omite `SegredoCriptografado`). Integração: `AdminController.TwoFactor`, `AdminRC` com `DeveTrocarSenha`/`Requer2FA`, IDOR de setor em `PontoEntrega`, `Fichas/Emitir` e `Treinamentos`, `RedefinirSenha` em usuário inativo. | 0 falhas; nenhum vazamento entre setores ou bypass de SSRF/2FA. |
| Fase 2 | Integração: 2 retiradas simultâneas do mesmo funcionário (R05 sob `RecursoFuncionario`), `RecalcularTempoUso` não dispara e-mail, `Retiradas` não colide com `login` (rate-limit), `Desligado` aparece em devolução/filtros, `RetiradaPreparoService` reflete troca e lista só supervisores com `ponto_entrega`. | 0 falhas; E2E rodam em sequência sem 429 indevido. |
| Fase 3 | Unitários: `CnpjAlfanumericoTests` (rejeita `Ç`/`É`), `CsvInjectionTests` (`\t`/`\r`). Integração: `Funcionarios/Exportar?funcaoId=...`, `ChaveIdempotencia` em devolução/troca, `DesafioId` obrigatório em `Facial`. `pytest` / smoke no `face-engine`. Node/Playwright para troca/retirada/devolução parcial. | 100% dos testes unitários, integração e E2E verdes; `dotnet ef migrations has-pending-model-changes` = `No changes`. |
