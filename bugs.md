# bugs.md — Registro de bugs e correções (newWebEpi)

> Finalidade: documentar **todos** os bugs encontrados durante a execução/validação do sistema, com data/hora (America/Sao_Paulo), descrição, causa raiz, correção implementada e reteste — para avaliar no futuro se cada bug foi realmente resolvido.
> Regra: um bug só é marcado **RESOLVIDO** após reteste automatizado/manual que comprove a correção. Bugs históricos (sessões anteriores) estão resumidos na seção "Histórico" com a data em que foram corrigidos.
> Última atualização: 2026-12-30 (correção do lote da auditoria "Fase 6": BUG-120/124/125/126/127 + BUG-131..148 corrigidos — unitários 216/216, integração 71/71, E2E/simulações verdes; pendência operacional única: repo privado + rotação de senhas do BUG-120; ver `docs/web IA/VALIDACAO-AUDITORIA-2026-12-30.md`) · 2026-12-30 (validação da auditoria `plano_auditoria_correcoes.md`: NEW-01..17 → 16 reais + 1 parcial, registrados BUG-131..148 ABERTOS; 120/124/125/126/127 reconfirmados) · 2026-12-30 (validação round 3: BUG-117..130 14/14 REAIS + correção do lote aprovado 117/118/119/121/122/123/128/129/130 — unitários 191/191, integração 50/50, E2E/simulações verdes; 120/124/125/126/127 seguem ABERTOS) · 2026-12-30 (validação da análise web IA round 3, sem correção) · 2026-12-25 (análises Qwen 4 Max + Sonnet validadas e corrigidas em Fases 0–4 — BUG-099..116: unitários 190/190, integração 41/41, E2E/simulações verdes; VPS pendente p/ 032/033/044/048/054/076/085/091 e smoke-prod) · 2026-12-19 (verificação computer use + correções BUG-093..098: unitários 190/190, integração 39/39, baterias E2E verdes) · 2026-12-19 (Ondas 1–4 validadas localmente) · 2026-12-18 (validação das análises web IA round 2 + Sonnet)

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
| BUG-048 | Guarda do motor facial em Production contornável por nome configurável (stub aprova qualquer rosto) | Crítica | VALIDADO local (VPS pendente) | 2026-12-18 (validação web IA round 2) | 2026-12-18 (onda 2) | sonda comportamental no boot; stub com identidade fixa; prod sem build:; unitários sonda PASS; VPS pendente |
| BUG-049 | Elegibilidade/R07 de devolução e troca agrupam sem CA (crédito no certificado errado) | Alta | VALIDADO local (integração 38/38) | 2026-12-18 (validação web IA round 2) | 2026-12-18 (onda 2) | R07+elegibilidade por (produto,tamanho,CA); integração PASS 2026-12-19 |
| BUG-050 | Produto inativo ainda entregue (preparo e serviço não checam `Ativo`); validade do CA não validada | Alta | VALIDADO local (integração 38/38) | 2026-12-18 (validação web IA round 2) | 2026-12-18 (onda 1) | preparo filtra `Ativo`; serviço rejeita inativo/CA vencido; integração PASS 2026-12-19 |
| BUG-051 | Autorização de supervisor da R03 é texto livre sem autenticação | Média | VALIDADO local (integração 38/38) | 2026-12-18 (validação web IA round 2) | 2026-12-18 (onda 3, D3=autenticada) | supervisor conta+senha+permissão ≠ operador; integração PASS 2026-12-19 |
| BUG-052 | Devoluções e trocas sem chave de idempotência (duplo envio registra duas vezes) | Média | VALIDADO local (integração 38/38) | 2026-12-18 (validação web IA round 2) | 2026-12-18 (onda 2) | `ChaveIdempotencia` + UX filtrado + hidden; migration `Onda2Correcoes`; integração PASS 2026-12-19 |
| BUG-053 | Saldo sem CA pode duplicar (`UX_SaldosEstoque_Chave` filtrado; `EntrarAsync` não enxerga saldo pendente) | Média | VALIDADO local (integração 38/38) | 2026-12-18 (validação web IA round 2) | 2026-12-18 (onda 3) | `EntrarAsync` soma no saldo pendente do tracker; duplicata com CA vira erro de negócio |
| BUG-054 | Compose de produção conecta como `sa` (`Encrypt=False`) em vez de logins dedicados | Alta | VALIDADO local (VPS pendente) | 2026-12-18 (validação web IA round 2) | 2026-12-18 (onda 3) | web=`webepi_app`, migrate=`webepi_migracao`; etapa no deploy; `docker compose config` OK; VPS pendente |
| BUG-055 | Troca não reinicia tempo de uso; R02 continua cobrando o item devolvido (decisão de negócio) | Alta | VALIDADO local (integração 38/38) | 2026-12-18 (validação web IA round 2) | 2026-12-18 (onda 2, D1=sim) | última entrega = retiradas ∪ trocas-novo (R02+snapshot); integração PASS 2026-12-19 |
| BUG-056 | (incorporado ao BUG-076) | — | — | — | — | — |
| BUG-057 | Permissão só-leitura (`PodeVer`) emite ficha/lote e dispara webhook externo | Média | VALIDADO local (E2E) | 2026-12-18 (validação web IA round 2) | 2026-12-18 (onda 1) | POSTs Emitir/Lote exigem `PodeEditar`; E2E PASS 2026-12-19 |
| BUG-058 | Webhook SSRF (URL interna/loopback/metadata aceita; redirects seguidos) | Média | CORRIGIDO | 2026-12-18 (validação web IA round 2) | 2026-12-18 (onda 3) | anti-SSRF cadastro+entrega (DNS), sem redirects, HMAC ts+nonce; unitários PASS |
| BUG-059 | Job diário e e-mails de convite/reset engolem falhas sem log (sucesso indevido) | Média | CORRIGIDO | 2026-12-18 (validação web IA round 2) | 2026-12-18 (onda 3) | `ILogger`+`Clear()` por empresa; e-mail só anuncia sucesso com envio confirmado |
| BUG-060 | EPI recebido por troca nunca fica elegível para devolução/troca (R07 ignora o lado novo) | Alta | VALIDADO local (integração 38/38) | 2026-12-18 (validação web IA round 2) | 2026-12-18 (onda 2) | lado novo soma no disponível e na elegibilidade; integração PASS 2026-12-19 |
| BUG-061 | Ficha PDF: devolução/troca sem CA e sem tempo máximo de uso ("-") | Alta | VALIDADO local (integração 38/38) | 2026-12-18 (validação web IA round 2) | 2026-12-18 (onda 1) | CA resolvido dos dicionários; tempo do produto; integração PASS 2026-12-19 |
| BUG-062 | Higiene do motor de estoque: `Guid.Empty` em qtd<0, fallback via tracker, switch sem `default`, sem RowVersion, prefixo de storage | Baixa | VALIDADO local (integração 38/38) | 2026-12-18 (validação web IA round 2) | 2026-12-18 (onda 4) | qtd>0; EmpresaId do tenant; `default` fail-closed; RowVersion Dev/Troca; separador no storage |
| BUG-063 | Flags/campos decorativos: `Armazem.Ativo` morto, alerta `ErroRetirada` inalcançável, `SaldoEstoque.EstoqueMinimo` ignorado | Baixa | VALIDADO local (integração 38/38) | 2026-12-18 (validação web IA round 2) | 2026-12-18 (onda 4) | Ativo funcional; retirada falhada gravada; mínimo saldo>produto>padrão unificado |
| BUG-064 | Exportações: período filtrado **depois** do `Take` (arquivo vazio/truncado silencioso, diverge da tela) | Alta | VALIDADO local (integração 38/38) | 2026-12-18 (validação web IA round 2) | 2026-12-18 (onda 2) | período no SQL antes do Take (7 pontos) + sufixo `-truncado`; integração PASS 2026-12-19 |
| BUG-065 | Devoluções somem de todas as fichas PDF (cedilha × singular no `Inclui`) | Alta | VALIDADO local (integração 38/38) | 2026-12-18 (validação web IA round 2) | 2026-12-18 (onda 1) | tipo grava sem cedilha; `IncluiTipo` aceita as 4 formas; integração PASS 2026-12-19 |
| BUG-066 | QR das fichas em lote sem URL de verificação (e URL nunca impressa no PDF) | Alta | VALIDADO local (integração 38/38) | 2026-12-18 (validação web IA round 2) | 2026-12-18 (onda 1) | job usa `App:BaseUrl`/domínio+slug; URL impressa no cabeçalho; integração PASS 2026-12-19 |
| BUG-067 | Detalhes de retiradas/devoluções/trocas sem filtro de setor (incompletude do BUG-020) | Alta | VALIDADO local (E2E) | 2026-12-18 (validação web IA round 2) | 2026-12-18 (onda 1) | `SetorPermitido` nos 3 `Detalhes`; A3 estendido; E2E PASS 2026-12-19 |
| BUG-068 | `/relatorios/agendar` ignora a permissão do tipo exportado (ex.: `logs_auditoria`) | Média | CORRIGIDO | 2026-12-18 (validação web IA round 2) | 2026-12-18 (onda 3) | mapa `tipo→permissão` com `PodeVer` antes de enfileirar |
| BUG-069 | Timeout de lock/deadlock vira HTTP 500 genérico (troca sem ordenação determinística) | Média | VALIDADO local (integração 38/38) | 2026-12-18 (validação web IA round 2) | 2026-12-18 (onda 3) | `OperacaoBloqueadaException`+1205/1222→erro de negócio; locks da troca ordenados |
| BUG-070 | CSV injection (fórmula em campos de texto exportados) | Média | CORRIGIDO | 2026-12-18 (validação web IA round 2) | 2026-12-18 (onda 1) | `CsvCampo` prefixa `'`; unitários `CsvInjectionTests` PASS (153/153) |
| BUG-071 | Alerta de tempo máximo de uso ignora os Produtos Monitorados | Média | CORRIGIDO | 2026-12-18 (validação web IA round 2) | 2026-12-18 (onda 3) | filtro `alerta.Produtos` no caso `TempoMaximoUso` |
| BUG-072 | Lote de fichas: ZIP inteiro em RAM (`ToArray()`) + O(N) consultas sequenciais | Média | VALIDADO local (integração 38/38) | 2026-12-18 (validação web IA round 2) | 2026-12-18 (onda 3) | ZIP em arquivo temp em disco (streaming), sem `ToArray()` |
| BUG-073 | Versão do consentimento LGPD aceita do cliente (forjável) | Média | CORRIGIDO | 2026-12-18 (validação web IA round 2) | 2026-12-18 (onda 3) | `ConsentimentoVersao` fixada no servidor (`VersaoConsentimentoAtual`) |
| BUG-074 | Guardas de Production leem fontes diferentes (`ASPNETCORE_ENVIRONMENT` × host) | Média | CORRIGIDO | 2026-12-18 (validação web IA round 2) | 2026-12-18 (onda 3) | `IHostEnvironment.EnvironmentName` no DI (fallback cfg) |
| BUG-075 | API v1: `page` sem teto → overflow → HTTP 500 | Baixa | CORRIGIDO | 2026-12-18 (validação web IA round 2) | 2026-12-18 (onda 4) | clamp page 1..10000 + offset em long (`SkipDe`) |
| BUG-076 | Chaves Data Protection sem proteção; backup empacota storage+keys em claro no mesmo tar | Baixa | VALIDADO local (VPS pendente) | 2026-12-18 (validação web IA round 2) | 2026-12-18 (onda 4) | key-ring com certificado (config); tars separados; `.bak` ENCRYPTION quando configurado; offsite obrigatório |
| BUG-077 | Freios faciais por sessão e consumo indevido de tentativas (expirado/método inválido) | Baixa | CORRIGIDO (incorporado ao BUG-087) | 2026-12-18 (validação web IA round 2) | 2026-12-18 (onda 3) | contador func/ponto sem infra (BUG-087); integração PASS 2026-12-19 |
| BUG-078 | NRE latente no interceptor, sync-over-async no login e avisos de build | Baixa | CORRIGIDO | 2026-12-18 (validação web IA round 2) | 2026-12-18 (onda 4) | `Equals` null-safe (CS8602 some); `TrocarSenha` GET async |
| BUG-079 | XSS armazenado via `innerHTML` (nome de tamanho/CA) + CSP `unsafe-inline` | Alta | CORRIGIDO | 2026-12-18 (validação web IA round 2) | 2026-12-18 (onda 1) | opções via `Option`/`textContent`; `bug079-xss-unit.mjs` 4/4; CSP endurecimento pendente |
| BUG-080 | Auditoria duplicada (interceptor + registro manual na mesma operação) | Média | VALIDADO local (integração 38/38) | 2026-12-18 (validação web IA round 2) | 2026-12-18 (onda 3) | interceptor ignora Retirada/Devolucao/Troca (fonte manual única); 1/operação |
| BUG-081 | Recálculo de tempo de uso sem transação nem lock por empresa | Média | VALIDADO local (integração 38/38) | 2026-12-18 (validação web IA round 2) | 2026-12-18 (onda 3) | delete+insert em tx com applock por empresa |
| BUG-082 | Tokens de convite/reset: sem revogação de anteriores, consumo não atômico, reset reativa conta | Média | VALIDADO local (integração 38/38) | 2026-12-18 (validação web IA round 2) | 2026-12-18 (onda 2) | revoga anteriores; `ConsumirAsync` atômico; reset não reativa; integração PASS 2026-12-19 |
| BUG-083 | (incorporado ao BUG-059) | — | — | — | — | — |
| BUG-084 | Entrada inválida derruba o facial de todos os tenants por 30s (503 conta no breaker global) | Alta | VALIDADO local (E2E) | 2026-12-18 (análise Sonnet) | 2026-12-18 (onda 2) | engine 422 p/ entrada; controller valida base64/tamanho antes; E2E PASS 2026-12-19 |
| BUG-085 | `/internal/caddy/ask` público permite enumerar slugs de empresas ativas | Média | VALIDADO local (VPS pendente) | 2026-12-18 (análise Sonnet) | 2026-12-18 (onda 3) | Caddy público responde 404 p/ `/internal/*` (ask segue na rede interna) |
| BUG-086 | RLS fail-open com `SESSION_CONTEXT` NULL; `ApiV1`/serviços dependem só disso (sem predicado explícito) | Alta | VALIDADO local (integração 38/38) | 2026-12-18 (análise Sonnet) | 2026-12-18 (onda 2) | predicado `EmpresaId` na ApiV1; RLS fail-closed + `PermitirBypassTenant`; integração PASS 2026-12-19 |
| BUG-087 | Desafio facial: janela de 60s desde o GET, linha por F5, freios por sessão, lockout do supervisor por terceiros | Média | VALIDADO local (E2E) | 2026-12-18 (análise Sonnet) | 2026-12-18 (onda 3) | prazo desde `ConcluidaEmUtc`; desafio por POST; contagem func/ponto sem infra; sem `AccessFailed` do supervisor |
| BUG-088 | Alerta de estoque baixo síncrono dentro da retirada, sem deduplicação (carrega todos os saldos) | Média | VALIDADO local (integração 38/38) | 2026-12-18 (análise Sonnet) | 2026-12-18 (onda 3) | enfileira Hangfire; dedup 6h por (alerta,tipo) em `NotificacaoEnvios` |
| BUG-089 | Vídeo de treinamento lido inteiro em memória a cada request Range (até 110MB) | Média | CORRIGIDO | 2026-12-18 (análise Sonnet) | 2026-12-18 (onda 3) | `AbrirLeituraAsync` (stream) com range processing |
| BUG-090 | CNPJ alfanumérico (Receita, desde jul/2026) rejeitado pelo validador | Média | CORRIGIDO | 2026-12-18 (análise Sonnet) | 2026-12-18 (onda 2) | validador alfanumérico RFB + normalização; unitários PASS (167/167) |
| BUG-091 | Scripts de operação: backup frágil (pasta/erro escondido) e hardening tranca SSH sem chave | Média | VALIDADO local (VPS pendente) | 2026-12-18 (análise Sonnet) | 2026-12-18 (onda 3) | `mkdir -p` do `.bak`; tar sem erro escondido; SSH só sem senha com chave presente |
| BUG-092 | Baixas do Sonnet: parse "1,5"→15, pareamento 32 bits/formatado, código da ficha 60 bits, rótulos R06/R09, Hangfire desligado quebra DI, enumeração por lockout, 2FA sem reauth, GHCR divergente, rollback sem migrations | Baixa | CORRIGIDO | 2026-12-18 (análise Sonnet) | 2026-12-18 (onda 4) | parse pt-BR; pareamento 64 bits normalizado; ficha 64 bits reais; R09 no plano; no-op Hangfire; lockout uniforme; reauth 2FA; GHCR obrigatório + rollback doc |
| BUG-093 | Validade do CA (pt-BR) descartada em silêncio pelo binding `DateOnly?` — `DataValidade` NULL | Média | RESOLVIDO | 2026-12-19 (verificação computer use, ACH-01) | 2026-12-19 | `AdicionarCertificado` aceita ISO e pt-BR com erro visível; reteste: `31/12/2028` gravado no banco |
| BUG-094 | Feedback silencioso: devolução acima do disponível e limiar facial fora de 70–95 barrados pela validação nativa do navegador, sem mensagem | Baixa | RESOLVIDO | 2026-12-19 (ACH-04) | 2026-12-19 | forms com `novalidate` + toast R07/limiar via `mostrarToast` em `app.js`; servidor segue autoridade |
| BUG-095 | Data de admissão (pt-BR) do modal de funcionário descartada em silêncio (mesma causa do BUG-093) | Baixa | RESOLVIDO | 2026-12-19 (ACH-05) | 2026-12-19 | `TentarData` ISO+pt-BR em `Criar`/`SalvarBasico`; reteste: `15/03/2024` persistido |
| BUG-096 | R05 não bloqueava repetição imediata dentro do período mínimo do grupo | Baixa | RESOLVIDO | 2026-12-19 (ACH-06) | 2026-12-19 | bloqueio por status Ok (fora da janela) no `ConstruirValidarAsync`; teste dedicado `R05_periodo_minimo_do_grupo_bloqueia_repeticao_imediata` PASS; suíte 39/39 |
| BUG-097 | Importação de funcionários rejeitava cabeçalhos com acento da exportação CSV (`Matrícula` etc.) | Baixa | RESOLVIDO | 2026-12-19 (ACH-07) | 2026-12-19 | `Val` aceita modelo (sem acento) e exportação (com acento); reteste: CSV acentuado importou |
| BUG-098 | Baterias E2E divergentes do produto: regex do código de pareamento (12 chars vs 16 hex), assert `sw.js` (literal `ESTATICOS` removido no BUG-042), CT-08 dependente de estado, stub do compose não parametrizável | Baixa | RESOLVIDO | 2026-12-19 (ACH-02/08) | 2026-12-19 | regex/asserts atualizados; `FACE_ENGINE_USE_STUB` no compose dev; CT-08/fluxos/webhooks autossuficientes (funcionário temporário); baterias verdes |
| BUG-099 | `AllowedHosts` do compose de produção usa vírgulas (ASP.NET separa por `;`) → todo request 400 em produção | Alta | CORRIGIDO | 2026-12-25 (análise Qwen 4 Max, validada) | 2026-12-25 (Fase 1) | `docker compose config` prod OK com `;`; smoke prod com Host real pendente na VPS |
| BUG-100 | Jobs Hangfire sem contexto de tenant: `EntregarWebhook` nunca entrega (RLS fail-closed sem bypass); + filtro global EF fail-open sem contexto (Sonnet #7) | Alta | CORRIGIDO | 2026-12-25 (Qwen A + Sonnet #7, validados c/ escopo ajustado) | 2026-12-25 (Fase 1) | `JobsTenantTests` 2/2 PASS (escopo sem tenant); integração 41/41; webhooks E2E 10/10 |
| BUG-101 | R03 autorizada “trava” no Ponto de Entrega: item pendente não grava supervisor e a confirmação sempre falha; `AutorizadoPor` persiste o texto do formulário | Crítica | CORRIGIDO | 2026-12-25 (análise Sonnet #1, validada) | 2026-12-25 (Fase 1) | migration `Fase1R03Supervisor`; simulação `simulacao-fase1-r03.mjs` 0 falhas (preparar R03 → confirmar sem nova senha) |
| BUG-102 | Retirada sem tratamento de `OperacaoBloqueadaException`/1205/1222 e locks de saldo fora de ordem → HTTP 500 em disputa/deadlock (residual do BUG-069) | Alta | CORRIGIDO | 2026-12-25 (Qwen E + Sonnet #2, validados) | 2026-12-25 (Fase 1) | pré-lock ordenado + catches espelhados; integração 41/41; fluxos E2E 0 falhas |
| BUG-103 | Reset de senha/convite consome o token **depois** do `ResetPasswordAsync` (corrida com o mesmo token; comentário diz o contrário) | Média | CORRIGIDO | 2026-12-25 (Qwen C, validado) | 2026-12-25 (Fase 2) | `ConsumirAsync` antes do reset; simulação `simulacao-fase2-seguranca.mjs` 0 falhas (1º uso redefine, 2º recusado) |
| BUG-104 | 2FA do AdminRC (`POST /admin/entrar/2fa`) sem rate limit nem contador de falhas por usuário | Média | CORRIGIDO | 2026-12-25 (Qwen D, validado) | 2026-12-25 (Fase 2) | `[EnableRateLimiting("login")]` + `AccessFailedAsync`/auditoria; simulação Fase 2 (código errado recusado) |
| BUG-105 | Supervisor da R03 aceito com **qualquer** permissão de edição, não uma específica | Alta | CORRIGIDO | 2026-12-25 (Sonnet #4, validado) | 2026-12-25 (Fase 2; decisão: `ponto_entrega`) | exige `ponto_entrega` Editar; sem `AccessFailed` (rate-limit nas rotas); integração 41/41 (cenário “só produtos” rejeitado) |
| BUG-106 | Troca contorna a confirmação obrigatória (`ExigirConfirmacao`): item novo entregue sem face/senha/supervisor | Alta | CORRIGIDO | 2026-12-25 (Sonnet #3, validado) | 2026-12-25 (Fase 2; decisão: bloquear) | controller + `RegistrarTrocaAsync` bloqueiam; simulação Fase 2 (bloqueia ligada / libera desligada) |
| BUG-107 | `EsqueciSenha` engole falha de e-mail com `catch { }` sem log | Baixa | CORRIGIDO | 2026-12-25 (Qwen I, validado) | 2026-12-25 (Fase 2) | `ILogger` no `catch`; resposta neutra mantida (simulação Fase 2) |
| BUG-108 | `UX_SaldosEstoque_Chave` filtrado exclui saldos sem CA (banco não impede duplicado sem CA) | Média | CORRIGIDO | 2026-12-25 (Qwen F, validado; mitigado por applock) | 2026-12-25 (Fase 3) | migration `Fase3SaldoUnicoSemCa` (índice sem filtro; dedup prévio = 0); integração 41/41 |
| BUG-109 | `EstoqueService.AjustarAsync` sem catch de concorrência/deadlock → 500 (residual do BUG-069) | Média | CORRIGIDO | 2026-12-25 (Qwen E, validado) | 2026-12-25 (Fase 3) | try/catch espelhado (bloqueio/1205/1222 → erro de negócio); integração 41/41 |
| BUG-110 | Restrição por setor ignorada em Grupos/Treinamentos (listas de funcionários e registro de treinamento) | Média | CORRIGIDO | 2026-12-25 (Sonnet #5, validado) | 2026-12-25 (Fase 3) | listas filtradas por `SetoresPermitidos` + `FuncionarioNoEscopoAsync` no registro; simulação `simulacao-fase3-integridade.mjs` 0 falhas |
| BUG-111 | `AgendarCalculoUso` nunca é chamado: tempo de uso só recalcula às 03:00/manual (EPI reposto no dia aparece vencido) | Média | CORRIGIDO | 2026-12-25 (Sonnet #6, validado) | 2026-12-25 (Fase 3) | agendamento pós-retirada/devolução/troca (+ alerta na troca); integração 41/41 |
| BUG-112 | `RecalcularTempoUsoAsync` lê histórico antes do applock → snapshot pode nascer desatualizado | Baixa | CORRIGIDO | 2026-12-25 (Qwen J, parcial/plausível) | 2026-12-25 (Fase 3) | leituras dentro da tx após o applock; integração 41/41 |
| BUG-113 | Snapshot de auditoria trunca JSON em 8000 chars no meio → JSON inválido em `DadosAntes/Depois` | Baixa | CORRIGIDO | 2026-12-25 (Qwen H, validado) | 2026-12-25 (Fase 3) | invólucro JSON válido (`_truncado/amostra`) em vez de corte seco; integração 41/41 |
| BUG-114 | Caddy de produção sem redirect HTTP→HTTPS (bloco `https://` on-demand não redireciona a porta 80) | Baixa | CORRIGIDO | 2026-12-25 (Qwen G, validado) | 2026-12-25 (Fase 4) | bloco `http://` com 308 (ACME preservado); `caddy validate` OK; smoke-prod no CI |
| BUG-115 | `ValidarTokenDispositivoAsync` faz `ExecuteUpdate` de `UltimoAcessoEmUtc` a cada request do tablet (write amplification) | Baixa | CORRIGIDO | 2026-12-25 (Qwen K, plausível; confirmar ponto) | 2026-12-25 (Fase 4) | throttle 60s no `UltimoAcessoEmUtc`; integração 41/41 |
| BUG-116 | `Encrypt=False` nas connection strings de produção (rede interna; endurecível) + HSTS/CSP a alinhar | Baixa | CORRIGIDO | 2026-12-25 (Qwen L, parcial) | 2026-12-25 (Fase 4) | `Encrypt=True` (app+migrate); HSTS único no Caddy; CSP `unsafe-inline` mantida como pendência conhecida (scripts inline) |
| BUG-117 | Ficha de EPI lista retiradas canceladas (tentativas recusadas no Ponto de Entrega) como entregas | Crítica | CORRIGIDO | 2026-12-29 (análise web IA, validada) | 2026-12-30 | `FichaService` filtra `Status == Entregue`; integração `Ficha_nao_lista_retirada_cancelada_como_entrega` PASS (50/50). Reemitir fichas já geradas = procedimento operacional pendente |
| BUG-118 | Troca é recusada pela R05 (período mínimo) no item novo; R03 de tamanho fica impossível na troca (sem supervisor no formulário) | Crítica | CORRIGIDO | 2026-12-29 (análise web IA, validada) | 2026-12-30 | R05 isenta só mesmo produto (`IsencaoR05Troca` definido no serviço); troca com R03 (supervisor/senha/motivo) e "fixar novo tamanho"; migration `Fase5TrocaR03Desligado` (colunas R03 em `TrocaItens`); integração `Troca_mesmo_produto_*` e `Troca_para_outro_produto_*` PASS |
| BUG-119 | Caddy de produção: `reverse_proxy caddy:80` no bloco `@acme` → loop infinito na rota ACME | Crítica | CORRIGIDO | 2026-12-29 (análise web IA, validada) | 2026-12-30 | bloco `@acme` removido do `deploy/Caddyfile.prod` (mantido `redir https://{host}{uri} 308`); sem binário `caddy` neste host — validar no deploy (CI `caddy validate`/smoke-prod) |
| BUG-120 | Repositório público expõe scripts de túnel com senha `admin` hard-coded e `ultimo-link.txt` com token de reset | Crítica | CORRIGIDO (código); operacional pendente | 2026-12-29 (análise web IA, validada) | 2026-12-30 | removidos do git `ops/teste-remoto/ultimo-link.txt` e `exemplos/concorrente/**`; `gerar-link-acesso.mjs` lê `EPI_ADMIN_USER`/`EPI_ADMIN_PASS` do ambiente. Pendente no GitHub: tornar repo privado e rotacionar as senhas expostas |
| BUG-121 | Importação de funcionários (modo atualizar) apaga campos ausentes e reativa desligados (`Situacao` vazia → Ativo) | Alta | CORRIGIDO | 2026-12-29 (análise web IA, validada) | 2026-12-30 | import só altera colunas presentes no arquivo; situação vazia mantém a atual; integração `Importacao_atualizar_preserva_campos_ausentes_e_situacao_vazia_mantem` PASS |
| BUG-122 | Funcionário `Desligado` mantém usuário web ativo, biometria ativa e pode autorizar R03 | Alta | CORRIGIDO | 2026-12-29 (análise web IA, validada) | 2026-12-30 | desligar (tela/importação) desativa usuário + renova security stamp, revoga biometria (apaga template) e remove senha do dispositivo; limpeza única dos já desligados na migration `Fase5TrocaR03Desligado`; integração `Desligar_*` e `Importacao_desligado_*` PASS |
| BUG-123 | R02 com EPI obrigatório vencido e produto inativo (ou sem estoque/CA válido) trava todas as retiradas do funcionário | Alta | CORRIGIDO (inativo) | 2026-12-29 (análise web IA, validada) | 2026-12-30 | R02 ignora produto inativo (`TransacaoService`); integração `Retirada_nao_trava_quando_produto_obrigatorio_vencido_esta_inativo` PASS. Restante (sem estoque/CA → liberar com justificativa) = decisão de negócio em aberto |
| BUG-124 | Job `RecalcularTempoUso` (agendado a cada movimentação) também envia alerta de tempo de uso → até 4 e-mails iguais/dia (dedup 6h) | Média | CORRIGIDO | 2026-12-29 (análise web IA, validada) | 2026-12-30 | `ExportacaoJobs.RecalcularTempoUso` só recalcula snapshots (alerta fica no job diário `ManutencaoJobs.ExecutarDiario`); integração `Job_recalcular_tempo_uso_nao_dispara_alerta_e_diario_dispara` PASS |
| BUG-125 | Política de rate limit `login` (10/min por host/IP) compartilhada entre login e retirada/devolução/troca | Média | CORRIGIDO | 2026-12-29 (análise web IA, validada) | 2026-12-30 | `UseRateLimiter` depois de `UseAuthentication`; política `transacoes` (60/min por usuário) nas 3 ações; contador próprio de senha de supervisor R03 (`LimiteTentativasSupervisorR03`, 10/min por operador); unit/integração + E2E em lote sem 429 nas transações |
| BUG-126 | Retirada não adquire `RecursoFuncionario` e valida R05 antes da transação → duas retiradas simultâneas furam a R05 | Média | CORRIGIDO | 2026-12-29 (análise web IA, validada) | 2026-12-30 | `ExecutarRetiradaAsync` adquire `AppLock.RecursoFuncionario` e revalida R01–R06 dentro da transação; integração concorrente `Retiradas_simultaneas_do_mesmo_funcionario_respeitam_R05` PASS |
| BUG-127 | Listas/filtros de devolução e relatórios excluem funcionários desligados; fichas só listam ativos | Média | CORRIGIDO | 2026-12-29 (análise web IA, validada) | 2026-12-30 | Desligado incluído em filtros/relatórios, devolução e fichas (Emitir/Lote) com rótulo `[Desligado]`; retirada/troca seguem bloqueadas; testes de controller + smoke de interface PASS |
| BUG-128 | `ManutencaoJobs.ExecutarDiario` roda o laço por empresa com bypass de tenant ligado (vindo de `LimparEntregasExpiradas`) | Baixa | CORRIGIDO | 2026-12-29 (análise web IA, validada) | 2026-12-30 | `DefinirBypass(false)` antes do laço por empresa; integração `Diario_desliga_bypass_antes_do_laco_por_empresa` PASS |
| BUG-129 | Entrega preparada grava o supervisor digitado no formulário (nome autenticado só na confirmação) — residual do BUG-101 | Baixa | CORRIGIDO | 2026-12-29 (análise web IA, validada) | 2026-12-30 | `ValidarRetiradaAsync` propaga o nome do supervisor autenticado ao input (sobrescreve o texto do formulário); integração `ValidarRetirada_propaga_supervisor_autenticado_ao_chamador` PASS |
| BUG-130 | Limiar facial mínimo 70 equivale a cosseno 0,40 (usual Facenet512 0,70 / nota 85); subir o mínimo para 83–85 | Baixa | CORRIGIDO | 2026-12-29 (análise web IA, validada) | 2026-12-30 | `LimiarMinimo = 83` (`BiometriaContratos`); UI (`Biometria/Index`), validação JS (`app.js`), docs/manuais alinhados; unitário `ValidarLimiar_Entre83E95` PASS (191/191) |
| BUG-131 | AdminRC 2FA: `GetUserAsync(User)` no desafio retorna `null` → lockout e auditoria de falha 2FA nunca executam (dead code do BUG-104) | Alta | CORRIGIDO | 2026-12-30 (auditoria `plano_auditoria_correcoes.md`, NEW-01) | 2026-12-30 | `AdminController.TwoFactor` usa `_signIn.GetTwoFactorAuthenticationUserAsync()`; integração `AdminRc_dois_fatores_falho_incrementa_lockout_e_audita` PASS |
| BUG-132 | AdminRC ignora `DeveTrocarSenha`/`Requer2FA`: middleware só aplica no host de tenant e `AdminController.Login` não verifica os flags | Baixa | CORRIGIDO | 2026-12-30 (NEW-02) | 2026-12-30 | flags aplicados também no host admin (middleware + `AdminController.Login`/2FA); integração `AdminRC_com_requer2fa_pendente_e_redirecionado_para_ativar_2fa` PASS; também host com ponto final e `/sw.js`/manifest/`/img` fora dos redirecionamentos |
| BUG-133 | Webhook SSRF: IPv6 mapeado não-loopback/ULA/`::` passam; `CriarWebhook` não resolve DNS; entrega re-resolve DNS e abre outro `HttpClient` (rebinding/TOCTOU); `resp` sem `using` | Alta | CORRIGIDO | 2026-12-30 (NEW-03) | 2026-12-30 | `WebhookSeguranca.IpProibido` normaliza IPv4-mapeado + bloqueia ULA/`::`; `CriarWebhook` resolve DNS; entrega usa `SocketsHttpHandler.ConnectCallback` (revalida IP no connect) e `using var resp`; unitários `WebhookSegurancaTests` + integração `Webhook_entrega_rejeita_ipv6_mapeado_e_ula` + E2E webhooks 11/11 PASS |
| BUG-134 | Restrição de setores (IDOR intra-tenant) ausente em `PontoEntregaController` (`Index`/`CarregarPendenteAsync`/`Cancelar`), `FichasController.Emitir` (`ViewBag.Emitidas`) e `TreinamentosController` (`Detalhe`/`ExcluirRegistro`) | Alta | CORRIGIDO | 2026-12-30 (NEW-04) | 2026-12-30 | escopo de setores aplicado nos pontos citados; integrações `PontoEntrega_respeita_setores_na_fila_e_no_cancelamento` e `Fichas_emitir_e_treinamentos_respeitam_setor` PASS |
| BUG-135 | Formulários parciais bloqueados: `required` fixo em linhas desmarcadas de Troca/Retirada; `data-validar-devolucao` valida linhas não marcadas | Alta | CORRIGIDO | 2026-12-30 (NEW-05) | 2026-12-30 | `required` dinâmico via `app.js` (`aplicarRequiredLinhas`) e removido dos views; validação de devolução só nas linhas marcadas + `max` vazio; troca com linha marcada sem produto/tamanho retorna erro visível; smoke de interface PASS |
| BUG-136 | `RetiradaPreparoService` ignora `Trocas` no histórico de status de uso/R05 (tela diverge do servidor) | Média | CORRIGIDO | 2026-12-30 (NEW-06) | 2026-12-30 | histórico = retiradas ∪ trocas (lado novo); integração `Preparo_considera_troca_no_historico...` PASS |
| BUG-137 | Dropdown de supervisores R03 lista qualquer `Editar` no lugar de `ponto_entrega` Editar (retirada e trecho novo da troca) | Média | CORRIGIDO | 2026-12-30 (NEW-07) | 2026-12-30 | queries de `RetiradaPreparoService` e `TrocasController` filtram `Entidade == "ponto_entrega" && Editar`; integração PASS |
| BUG-138 | `TrocasController.Nova` GET não verifica `ExigirConfirmacao` (só o POST bloqueia) | Média | CORRIGIDO | 2026-12-30 (NEW-08) | 2026-12-30 | GET redireciona a `/trocas` com erro quando `ExigirConfirmacao`; integração `Trocas_nova_get_bloqueia_com_exigir_confirmacao` + simulação Fase 2 PASS |
| BUG-139 | Exportação de funcionários ignora filtro `funcaoId` (vai em `filtro.Tipo`, nunca lido por `QueryFuncionarios`) | Média | CORRIGIDO | 2026-12-30 (NEW-09) | 2026-12-30 | `RelatorioFiltro.FuncaoId` + filtro em `QueryFuncionarios`; integração `Exportacao_funcionarios_filtra_por_funcao` PASS |
| BUG-140 | Contas/2FA (PARCIAL): sem rate-limit em `POST /redefinir-senha`/`/convite`; reset sem rechecar `user.Ativo`; `AlternarAtivo` sem girar stamp; desligar não seta `AcessoWeb=false`; 2FA do tenant sem auditoria/`AccessFailed` | Média | CORRIGIDO | 2026-12-30 (NEW-10, parcialmente procedente) | 2026-12-30 | rate-limit em redefinir/convite; reset recusa conta inativa; `AlternarAtivo` gira stamp; desligar zera `AcessoWeb`; `AccountController.TwoFactor` audita/lockout (sem contagem dupla — Identity .NET 10 já incrementa); integrações PASS. Improcedentes mantidos documentados (stamp já girava no Identity) |
| BUG-141 | `face-engine`: API key fail-open/com `!=`; liveness fail-open sem fallback opencv; warm-up quebrado e sem lock; `max(sims)` em vez de maioria; sem teto de frames | Média | CORRIGIDO | 2026-12-30 (NEW-11) | 2026-12-30 | `hmac.compare_digest` + falha fechada sem chave; liveness `is_real is True` + fallback opencv; lock + warm-up com ndarray; mediana no score; teto de frames/tamanho (Pydantic); `py_compile` OK. `max(sims)`→mediana aplicado como na auditoria |
| BUG-142 | `CnpjValido`/`SomenteAlfanumerico` aceitam letras/dígitos Unicode (`Ç`, `É`); deveria ser ASCII `[0-9A-Z]` | Média | CORRIGIDO | 2026-12-30 (NEW-12) | 2026-12-30 | só ASCII `[0-9A-Z]`/`[0-9]`; unitários `CnpjAlfanumericoTests` PASS (216/216) |
| BUG-143 | `Webhook.SegredoCriptografado` não está na lista de campos omitidos no `Snapshot` de auditoria (grava prefixo do ciphertext) | Baixa | CORRIGIDO | 2026-12-30 (NEW-13) | 2026-12-30 | campo incluído na omissão do `Snapshot`; integração `Webhook_auditoria_omite_segredo_criptografado` PASS |
| BUG-144 | `POST /facial` sem `desafioId` cria verificação on-the-fly e o JS segue após falha de `POST /desafio` | Baixa | CORRIGIDO | 2026-12-30 (NEW-14) | 2026-12-30 | `Facial` exige desafio válido (exceto sem biometria → `sem_cadastro`); `ponto-entrega.js` aborta se `/desafio` falhar; E2E `entrega-online-biometria` (400 sem desafio) PASS |
| BUG-145 | Parser CSV quebra campos multilinha entre aspas (`Split('\n')` antes das aspas) | Baixa | CORRIGIDO | 2026-12-30 (NEW-15) | 2026-12-30 | novo `ParseCsvRecords` (aspas/multilinha, RFC 4180 simplificado) + `CsvCampo` cobre `\t`/`\r` iniciais; unitários `CsvInjectionTests` PASS |
| BUG-146 | Exclusões de Tamanho/Certificado/Armazém sem checar todos os vínculos (erro 500 de FK); import de produtos sem `ProdutoValidator`, sem auditoria e sobrescrevendo colunas ausentes | Baixa | CORRIGIDO | 2026-12-30 (NEW-16) | 2026-12-30 | vínculos de devolução/troca/máquina/fixados/ponto/entrega checados; import de produtos valida com `ProdutoValidator`, audita e só altera colunas presentes; integração `Produtos_excluir_tamanho_e_certificado_...` PASS |
| BUG-147 | Pacote de inconsistências baixas (CIDR IPv4 `/99` aceito; ZIP temporário fora de `finally`/stream aberto; retry reenvia 1º e-mail; disparo manual com dedup/dispara o tipo inteiro; devolução/troca sem rechecar idempotência no catch; `FichaService` consulta `ProdutoCertificados` 2×; `EntregarWebhook` retorna com bypass; `MarcarUsadoAsync` morto) | Baixa | CORRIGIDO | 2026-12-30 (NEW-17) | 2026-12-30 | CIDR com máximo por família; ZIP em `try/finally` (stream fechado antes de apagar); dedup/registro de e-mail por destinatário; disparo manual por `alertaId` sem dedup; idempotência rechecada no catch de devolução/troca; consulta única de certificados + status Entregue em devoluções/trocas na ficha; `EntregarWebhook` em `try/finally`; `MarcarUsadoAsync` removido; integrações/unitários PASS |
| BUG-148 | Autorização R03 da troca (BUG-118) não aparece na ficha (`Autorizacao="-"`) nem na exportação de trocas | Baixa | CORRIGIDO | 2026-12-30 (achado extra da validação) | 2026-12-30 | ficha da troca mostra `AutorizadoPor — Motivo`; exportação de trocas ganhou colunas `Tamanho Autorizado`/`Autorizado Por`/`Motivo Autorização`; integração `Ficha_e_exportacao_de_trocas_exibem_autorizacao_r03` PASS |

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

### BUG-048 — Guarda do motor facial em Production contornável por nome configurável — CORRIGIDO
- **Descoberto em:** 2026-12-18 (validação das análises web IA round 2 — GPT §1, MiniMax C-1) · **Severidade:** Crítica · **Relação:** BUG-032 corrigido só nominalmente (não é regressão de código revertido).
- **Sintoma/causa:** `deploy/face-engine/main.py` é stub (`verificar` ignora o `template`, `score=96`, `liveness=True` fixo); `/health` ecoa `FACE_ENGINE_NAME`/`FACE_ENGINE_MODEL_VERSION` do ambiente; `FaceEngineHealth.IndicaPlaceholder` só procura a substring "placeholder" nesses nomes; o compose de produção tem `image:` **e** `build:` no mesmo serviço `face-engine` e `deploy-vps.sh` roda `up -d --build face-engine` (reconstrói o stub local). Preencher `FACE_ENGINE_NAME=face-engine-v1` (exigido pelo compose/README) faz o boot passar aprovando qualquer rosto.
- **Correção proposta:** sonda comportamental no boot (inscrever A → verificar B deve falhar); remover `build:` do `face-engine` no compose prod e fixar `image:` por digest; deploy sem `--build` do stub. Não habilitar confirmação facial em produção sem motor real.
- **Reteste:** pendente.

### BUG-049 — Elegibilidade/R07 agrupam sem certificado (crédito no CA errado) — CORRIGIDO
- **Descoberto em:** 2026-12-18 (GPT §2, Grok §1, Mimo §2) · **Severidade:** Alta · **Relação:** incompletude do BUG-021.
- **Sintoma/causa:** saldo é por armazém+produto+tamanho+CA, mas `FiltrosHelper.ElegiveisAsync` e `TransacaoService.QuantidadeRetiradaDisponivelAsync` agregam só por produto+tamanho e as telas postam o CA da retirada **mais recente** para a quantidade inteira. Ex.: 2 un. CA 12.345 + 1 un. CA 99.999 → disponível 3 com CA 99.999; devolver 3 credita tudo no CA errado.
- **Correção proposta:** agrupar elegibilidade e validação R07 por `(produto, tamanho, certificado)` (ou validar por `RetiradaItemId` com CA correspondente); telas exibem/postam o CA por item.
- **Reteste:** pendente (teste de integração com 2 CAs do mesmo produto/tamanho).

### BUG-050 — Produto inativo ainda entregue; validade do CA ignorada — CORRIGIDO
- **Descoberto em:** 2026-12-18 (GPT §3/§2, Qwen §4) · **Severidade:** Alta · **Relação:** lacuna nova (manual l.319 afirma que inativo não aparece).
- **Sintoma/causa:** `RetiradaPreparoService.PrepararAsync` carrega os produtos do grupo sem filtrar `Produto.Ativo` e `ConstruirValidarAsync` nunca rejeita inativo (preparo e Ponto de Entrega aceitam; troca/movimentação filtram só na UI). `ProdutoCertificado.DataValidade` existe mas nenhum caminho de entrega o consulta.
- **Correção proposta:** filtrar ativos no preparo e rejeitar inativo no servidor (retirada/troca-novo); **decisão de negócio** sobre bloquear CA vencido na entrega.
- **Reteste:** pendente.

### BUG-051 — Autorização de supervisor da R03 sem autenticação — CORRIGIDO
- **Descoberto em:** 2026-12-18 (GPT §4) · **Severidade:** Média.
- **Sintoma/causa:** telas de retirada (legado e Ponto de Entrega) aceitam checkbox + texto livre "Autorizado por"/motivo; `ConstruirValidarAsync` só confere preenchimento. O fallback do Ponto de Entrega autentica de verdade (BUG-038) — a R03, não.
- **Correção proposta:** aprovação vinculada a conta com permissão de supervisor (espelhar o fluxo do fallback) registrando quem/quando; ou documentar explicitamente que é registro de autorização externa.
- **Reteste:** pendente.

### BUG-052 — Devoluções/trocas sem idempotência — CORRIGIDO
- **Descoberto em:** 2026-12-18 (GPT §5) · **Severidade:** Média · **Relação:** incompletude do BUG-037 (só retiradas ganharam chave).
- **Sintoma/causa:** `Retirada.ChaveIdempotencia` + `UX_Retiradas_Idempotencia` existem; `Devolucao`/`Troca` não têm campo nem hidden `idempotencyKey` nas views. Duplo envio dentro do saldo disponível registra duas operações (o applock por funcionário evita excesso, não duplicata).
- **Correção proposta:** `ChaveIdempotencia` em `Devolucao`/`Troca` + índice único filtrado + hidden nas telas + retorno idempotente no serviço.
- **Reteste:** pendente.

### BUG-053 — Saldo sem CA duplicável no mesmo SaveChanges — CORRIGIDO
- **Descoberto em:** 2026-12-18 (GPT §2, Grok §3) · **Severidade:** Média.
- **Sintoma/causa:** `UX_SaldosEstoque_Chave` é único só com `CertificadoId IS NOT NULL`; `EntrarAsync` consulta `AsNoTracking` e dá `Add` se não achar — duas entradas da mesma chave sem CA no mesmo `SaveChanges` (ex.: devolução+troca p/ armazém ainda sem saldo, ou POST com duas linhas) gravam duas linhas; `BaixarAsync` lê só uma (`FirstOrDefault`). **Ramo com CA (Sonnet, bloco final):** duas linhas iguais **com** CA estouram o índice único → `DbUpdateException` → HTTP 500 genérico (sem o tratamento que a retirada tem).
- **Correção proposta:** unicidade para saldo sem CA (índice com chave alternativa, ex. `ISNULL(CertificadoId,'')`, ou coluna computada) e/ou `EntrarAsync` enxergar saldo pendente no tracker.
- **Reteste:** pendente.

### BUG-054 — Produção conecta no SQL Server como `sa` — CORRIGIDO
- **Descoberto em:** 2026-12-18 (Step5 F-02) · **Severidade:** Alta (operacional).
- **Sintoma/causa:** `docker-compose.prod.yml` usa `User Id=sa` + `Encrypt=False`/`TrustServerCertificate=True` no caminho de execução; o script `criar-login-aplicacao.sh` (logins dedicados) existe mas não é aplicado por padrão.
- **Correção proposta:** logins distintos migração/execução com privilégio mínimo; remover `sa` do runtime; TLS validado quando a infra permitir; etapa documentada como obrigatória no deploy.
- **Reteste:** pendente (validação na VPS).

### BUG-055 — Troca não reinicia o tempo de uso e a R02 cobra o item devolvido — CORRIGIDO (D1=sim) (decisão)
- **Descoberto em:** 2026-12-18 (Grok §2, Qwen §2) · **Severidade:** Alta · **Relação:** interação não prevista troca×R02/R09 (BUG-021/034 foram adjacentes).
- **Sintoma/causa:** `RegistrarTrocaAsync` grava só `Troca` (sem nova `Retirada`); `RecalcularTempoUsoAsync` e o histórico R02 leem apenas `Retiradas`. Trocar EPI vencido gera item novo que nasce "Vencido" no relatório/alerta e bloqueia a próxima retirada via R02 (forçando segunda entrega do mesmo EPI).
- **Correção proposta (após decisão):** tratar o item novo da troca como entrega para vencimento (unificar "última entrega" = retiradas ∪ trocas-novo) na R02 e no snapshot, ou documentar que não reinicia e aceitar o efeito.
- **Reteste:** pendente.

### BUG-057 — Só-leitura emite ficha/lote e dispara webhook — CORRIGIDO
- **Descoberto em:** 2026-12-18 (Grok §4, MiniMax M-2) · **Severidade:** Média.
- **Sintoma/causa:** `FichasControllers.Emitir`/`Lote` (POST) negam só quem não tem `PodeEditar` **nem** `PodeVer` de `modelos_ficha`; quem só **vê** grava `FichaEmitida`, PDF, webhook `ficha.emitida` e job de lote. GET abre p/ quem só vê funcionários, mas o POST desse usuário é recusado (inversão).
- **Correção proposta:** exigir `PodeEditar("modelos_ficha")` nas duas ações (e alinhar os GETs).
- **Reteste:** pendente.

### BUG-058 — Webhook SSRF — CORRIGIDO
- **Descoberto em:** 2026-12-18 (Grok §6, MiniMax M-6, Step5 F-04) · **Severidade:** Média.
- **Sintoma/causa:** `CriarWebhook` valida só esquema http/https (máx. 500); `WebhookService` posta com `HttpClient` (redirects seguidos) sem validar destino — admin de tenant aponta p/ loopback/rede Docker/metadata (SSRF cego; `RespostaHttp` fica só no banco, não é exibida em view). Assinatura HMAC sem timestamp/nonce (replay).
- **Correção proposta:** resolver host e recusar loopback/privadas/link-local/metadata no cadastro e na entrega; revalidar/desabilitar redirects; timestamp/nonce na assinatura.
- **Reteste:** pendente.

### BUG-059 — Falhas silenciosas do job diário e de e-mails — CORRIGIDO
- **Descoberto em:** 2026-12-18 (Grok §7, MiniMax M-8, Qwen §6b, Step5 F-08) · **Severidade:** Média · **Relação:** BUG-041 corrigiu startup/agendamento, não este `catch`.
- **Sintoma/causa:** `ManutencaoJobs.ExecutarDiario` tem `catch { }` por empresa sem `ILogger` (recálculo/alertas da empresa somem sem rastro) **e sem `ChangeTracker.Clear()`** — um `SaveChanges` falho deixa entidades sujas no tracker e contamina as empresas seguintes em cascata (Sonnet §15); `UsuariosController.EnviarEmailAsync` captura sem log e o chamador informa "enviado" mesmo com SMTP falho.
- **Correção proposta:** `ILogger` com tenant/exceção nos dois pontos; não reportar sucesso sem envio confirmado (outbox se aplicável).
- **Reteste:** pendente.

### BUG-060 — EPI recebido por troca inelegível para devolução/troca — CORRIGIDO
- **Descoberto em:** 2026-12-18 (Qwen §1) · **Severidade:** Alta · **Relação:** incompletude do BUG-021.
- **Sintoma/causa:** disponível R07 = retiradas − devolvido − trocado(devolvido); o lado novo da troca (`ProdutoNovoId`) nunca soma e `ElegiveisAsync` só agrupa `RetiradaItens`. Botina 41→42: a 42 não aparece e POST forçado é rejeitado ("excede (0)"); troca por defeito do mesmo item zera o disponível. Quebra devolução em desligamento.
- **Correção proposta:** somar `recebidoEmTroca` ao disponível em `QuantidadeRetiradaDisponivelAsync` e incluir itens novos de trocas em `ElegiveisAsync` (por CA, conforme BUG-049).
- **Reteste:** pendente (teste "devolução após troca" — hoje inexistente).

### BUG-061 — Ficha PDF sem CA/tempo máximo em devoluções e trocas — CORRIGIDO
- **Descoberto em:** 2026-12-18 (Qwen §3) · **Severidade:** Alta · **Relação:** adjacente ao BUG-022 (CA gravado no banco, não impresso).
- **Sintoma/causa:** `FichaService.GerarAsync` grava `Certificado="-"`/`TempoMaxUso="-"` para devolução e troca, apesar de `DevolucaoItem.CertificadoId`/`TrocaItem.CertificadoNovoId` existirem (devolução nem faz `Include` de `Certificado`).
- **Correção proposta:** resolver o número do CA (e tempo máximo) pelo dicionário de certificados já carregado, como na retirada.
- **Reteste:** pendente (teste de conteúdo do PDF).

### BUG-062 — Higiene do motor de estoque/serviços — CORRIGIDO
- **Descoberto em:** 2026-12-18 (Mimo §1/§3/§4c, Qwen §6c/§6d) · **Severidade:** Baixa.
- **Sintoma/causa:** (a) `EntrarAsync` grava movimentação com `EmpresaId=Guid.Empty` se `quantidade<0` e usa fallback `_db.SaldosEstoque.Local.FirstOrDefault()` (pode pegar tenant alheio); não valida `quantidade>0` como `BaixarAsync`. (b) `switch (confirmacao.Metodo)` sem `default:` em `ExecutarRetiradaAsync` (fail-open teórico p/ enum fora do intervalo). (c) `Devolucao`/`Troca` sem `RowVersion` (Retirada/Entrega têm). (d) `LocalFileStorageService.Caminho` usa `StartsWith(_root)` sem separador final (prefixo de diretório irmão).
- **Correção proposta:** validar/normalizar os quatro pontos sem mudar comportamento atual.
- **Reteste:** pendente.

### BUG-063 — Flags/campos decorativos — CORRIGIDO
- **Descoberto em:** 2026-12-18 (Qwen §4b/§5/§6a) · **Severidade:** Baixa.
- **Sintoma/causa:** (a) `Armazem.Ativo`: sem ação de editar/desativar e nenhum fluxo o consulta — badge decorativo. (b) Alerta "Erro de Retirada" busca `Falha`/`Cancelada`, mas grep confirma que só o seed grava esses status (falhas reais de confirmação não geram `Retirada`). (c) `SaldoEstoque.EstoqueMinimo` é priorizado na tela do armazém, mas alerta/webhook/exportação usam só `Produto.EstoqueMinimo ?? padrão`; ninguém grava o campo do saldo (sempre NULL).
- **Correção proposta:** tornar funcionais ou remover cada um; gerar `Retirada` falhada (ou log) nas falhas de confirmação p/ o alerta ter fonte real.
- **Reteste:** pendente.

### BUG-064 — Exportações filtram período depois do `Take` — CORRIGIDO
- **Descoberto em:** 2026-12-18 (MiniMax A-1) · **Severidade:** Alta · **Relação:** incompletude do BUG-025 (filtro existe, mas em memória).
- **Sintoma/causa:** em 7 pontos de `ExportacaoDadosService` o SQL faz `Take(50000/10000)` e só depois `Where(NoPeriodo)` — a tela filtra em SQL e conta sem teto. Exportar período antigo com volume alto devolve 0 linhas (ou truncado), sem erro/aviso. Em `logs_auditoria` (teto 10k) é o cenário normal.
- **Correção proposta:** empurrar `Inicio`/`Fim` p/ o SQL antes do `Take` e sinalizar truncamento (nome/cabeçalho).
- **Reteste:** pendente (teste com volume sintético > teto).

### BUG-065 — Devoluções somem de todas as fichas PDF — CORRIGIDO
- **Descoberto em:** 2026-12-18 (MiniMax A-2) · **Severidade:** Alta.
- **Sintoma/causa:** `FichaService` grava `Tipo="Devolução"` (com cedilha); `FichaPdfGenerator.Inclui` compara `OrdinalIgnoreCase` com `"devolucao"` (ç≠c) e o fallback exige o plural `"devolucoes"` — que nenhum template produz (editor só oferece `devolucao`). Resultado: devolução nunca aparece no PDF; o preview (usa `tipo:'devolucao'`) mostra, o PDF final omite.
- **Correção proposta:** gravar `"Devolucao"` (sem cedilha) e/ou normalizar com Unicode em `Inclui()`; teste de conteúdo do PDF com 1 devolução.
- **Reteste:** pendente.

### BUG-066 — QR das fichas em lote sem URL de verificação — CORRIGIDO
- **Descoberto em:** 2026-12-18 (MiniMax A-3) · **Severidade:** Alta.
- **Sintoma/causa:** caminho em lote (`ExportacaoDadosService.ExecutarLoteFichasAsync`) chama `GerarAsync(..., urlBase: null, ...)`; sem `urlBase` o QR recebe só o código (`EPI-…`), e `UrlVerificacao` nunca é renderizada no PDF. 100% das fichas em lote têm QR inútil (o caminho interativo passa `BaseUrl`).
- **Correção proposta:** URL base de configuração (`App:BaseUrl`/`Email:BaseUrl`) no job; imprimir `UrlVerificacao` no PDF.
- **Reteste:** pendente.

### BUG-067 — Detalhes de transações sem filtro de setor — CORRIGIDO
- **Descoberto em:** 2026-12-18 (MiniMax A-4) · **Severidade:** Alta · **Relação:** correção incompleta do BUG-020.
- **Sintoma/causa:** `Retiradas.Detalhes`, `Devolucoes.Detalhes` e `Trocas.Detalhes` só checam `PodeVer` + `EmpresaId` (sem `SetorPermitido`/`FuncionarioNoEscopoAsync`), enquanto listas, escritas e o resto do sistema aplicam. Supervisor restrito a Produção lê detalhe de Manutenção (nome/matrícula/setor/CC/itens) com 200, mas recebe 403 em `/funcionarios/detalhes` p/ o mesmo funcionário. O teste A3 só exercita o detalhe de funcionário.
- **Correção proposta:** `if (!SetorPermitido(...)) return Negar();` nas 3 ações + estender `regressao-varredura.mjs` A3 p/ os 3 endpoints.
- **Reteste:** pendente.

### BUG-068 — Agendamento ignora permissão do tipo exportado — CORRIGIDO
- **Descoberto em:** 2026-12-18 (MiniMax M-1) · **Severidade:** Média.
- **Sintoma/causa:** `POST /relatorios/agendar` valida `PodeVer("relatorios")` + lista de tipos, sem mapear `tipo → permissão` (`logs_auditoria`, `funcionarios`, `produtos`, `estoque`, `movimentacoes` têm entidade própria exigida nos controllers dedicados). Nível só com "Relatórios" agenda `logs_auditoria` e recebe a trilha completa; a UI expõe as 11 opções incondicionalmente.
- **Correção proposta:** mapa `tipo → permissão exigida` com `PodeVer` antes de enfileirar (e filtrar opções na UI).
- **Reteste:** pendente.

### BUG-069 — Timeout de lock/deadlock vira 500 genérico — CORRIGIDO
- **Descoberto em:** 2026-12-18 (MiniMax M-3/M-4) · **Severidade:** Média.
- **Sintoma/causa:** `BaixarAsync`/`EntrarAsync` lançam `InvalidOperationException` em timeout de applock (o `AjustarAsync` converte o mesmo evento em `OperacaoResultado.Falha`) → middleware devolve "Erro interno"; na troca (e na retirada, por item na ordem do formulário — Sonnet §14), locks de saldo são adquiridos sem ordenação determinística como em `TransferirAsync` e `DbUpdate*`/erro 1205 não é convertido → ciclo de lock elege vítima e aborta o par de operações com 500.
- **Correção proposta:** devolver resultado de negócio em timeout; locks da troca ordenados; converter exceções de conflito em `OperacaoResultado.Falha`.
- **Reteste:** pendente.

### BUG-070 — CSV injection — CORRIGIDO
- **Descoberto em:** 2026-12-18 (MiniMax M-5, Step5 F-03) · **Severidade:** Média.
- **Sintoma/causa:** `ExportImportEmail.CsvCampo` só protege separador/aspas/quebra; células iniciando com `= + - @` saem como fórmula executável no Excel (XLSX não afetado — shared strings).
- **Correção proposta:** prefixar `'` quando o campo começa com `= + - @` (sem tocar números tipados); testes `=1+1`, `+cmd`, `-2+3`, `@SUM(...)`.
- **Reteste:** pendente.

### BUG-071 — Alerta de tempo de uso ignora Produtos Monitorados — CORRIGIDO
- **Descoberto em:** 2026-12-18 (MiniMax M-7) · **Severidade:** Média.
- **Sintoma/causa:** `NotificacaoService` caso `TempoMaximoUso` traz todos os snapshots `Status != Ok` da empresa, ignorando `alerta.Produtos` (o caso irmão `EstoqueBaixo` respeita).
- **Correção proposta:** aplicar o filtro de produtos no `case TempoMaximoUso`.
- **Reteste:** pendente.

### BUG-072 — Lote de fichas em RAM, O(N) sequencial — CORRIGIDO
- **Descoberto em:** 2026-12-18 (MiniMax M-9) · **Severidade:** Média.
- **Sintoma/causa:** `ExecutarLoteFichasAsync` acumula ZIP em `MemoryStream` + `ms.ToArray()` (cópia integral) e faz ~11 round-trips sequenciais por funcionário (3× `AnyAsync` + geração). Tenant grande → pico ~2× o ZIP, `OutOfMemoryException` ou timeout/re-enqueue em laço.
- **Correção proposta:** streaming do ZIP p/ storage (sem `ToArray()`) e processamento em lotes.
- **Reteste:** pendente.

### BUG-073 — Versão de consentimento LGPD controlada pelo cliente — CORRIGIDO
- **Descoberto em:** 2026-12-18 (MiniMax M-10) · **Severidade:** Média.
- **Sintoma/causa:** `BiometriaController.Capturar` grava `req.ConsentimentoVersao` quando preenchida (ex.: `"v999"`), embora o servidor publique uma única versão (`RegrasBiometria.VersaoConsentimentoAtual="1.0"`); cliente adulterado forja o registro/auditoria de consentimento.
- **Correção proposta:** fixar `ConsentimentoVersao = VersaoConsentimentoAtual` no servidor, ignorando o valor do cliente.
- **Reteste:** pendente.

### BUG-074 — Guardas de Production com fontes divergentes de ambiente — CORRIGIDO
- **Descoberto em:** 2026-12-18 (MiniMax M-11) · **Severidade:** Média.
- **Sintoma/causa:** `DependencyInjection` lê `cfg["ASPNETCORE_ENVIRONMENT"]`; `Program.cs` usa `app.Environment.IsProduction()` (prefere `DOTNET_ENVIRONMENT`). Com `DOTNET_ENVIRONMENT=Production`, `cfg["ASPNETCORE_ENVIRONMENT"]` é null → guarda de DI pulado (hoje mitigado pelo probe de boot, mas é a única proteção de `FaceEngine:BaseUrl` nos runs `--migrate`).
- **Correção proposta:** usar `IHostEnvironment.EnvironmentName` em `DependencyInjection`.
- **Reteste:** pendente.

### BUG-075 — API v1: `page` sem teto estoura e vira 500 — CORRIGIDO
- **Descoberto em:** 2026-12-18 (MiniMax B-1) · **Severidade:** Baixa.
- **Sintoma/causa:** `ApiV1Controller.Paginacao` usa `Math.Max(1,page)` sem teto; `page=2147483647&pageSize=100` → `(p-1)*ps` transborda `int` → `Skip(negativo)` lança `ArgumentOutOfRangeException` → 500 (7 endpoints).
- **Correção proposta:** teto/clamp em `page` (e usar `long` no cálculo do offset).
- **Reteste:** pendente.

### BUG-076 — Chaves Data Protection em claro no backup — CORRIGIDO
- **Descoberto em:** 2026-12-18 (MiniMax B-2) · **Severidade:** Baixa (Alta se o backup vazar).
- **Sintoma/causa:** chaves gravadas no volume `keys-data` sem `ProtectKeysWithCertificate`; `backup-db-e-arquivos.sh` empacota storage+keys no **mesmo** `tar.gz` sem cifragem (o `rclone crypt` é opcional) e o `BACKUP DATABASE` não usa `ENCRYPTION` (Sonnet §7) → quem lê o backup decifra templates biométricos e segredos de todos os tenants.
- **Correção proposta:** proteger o key-ring (certificado) e/ou separar+cifrar o artefato de chaves no backup; tornar o offsite cifrado obrigatório quando configurado.
- **Reteste:** pendente (validação na VPS).

### BUG-077 — Freios faciais por sessão e consumo indevido de tentativas — CORRIGIDO (incorporado ao BUG-087)
- **Descoberto em:** 2026-12-18 (MiniMax B-3/B-4/B-5) · **Severidade:** Baixa.
- **Sintoma/causa:** (a) limite de 5 tentativas é por `EntregaId` — re-preparar (`POST /entrega/preparar`) zera o contador; (b) desafio expirado (TTL 60s) grava `Recusada` e consome tentativa; (c) fallback incrementa `TentativasFallback` **antes** de validar o método ("senha" × "supervisor" queima tentativa).
- **Correção proposta:** contador por funcionário/ponto (ou janela), não contar expiração/método inválido.
- **Reteste:** pendente.

### BUG-078 — NRE latente, sync-over-async e avisos de build — CORRIGIDO
- **Descoberto em:** 2026-12-18 (MiniMax B-6/B-7, Step5 F-09) · **Severidade:** Baixa.
- **Sintoma/causa:** (a) `Interceptors.cs`: `entry.Property("ExcluidoEmUtc").OriginalValue.Equals(...)` sem null-guard (hoje inalcançável — é o aviso CS8602). (b) `AccountController.TrocarSenha` GET usa `_users.GetUserAsync(User).Result`. (c) Avisos CS86xx/QuestPDF/ASP0026 pré-existentes.
- **Correção proposta:** `OriginalValue?.Equals`; tornar o GET assíncrono; limpar/justificar avisos.
- **Reteste:** pendente.

### BUG-079 — XSS armazenado nas opções de tamanho/certificado — CORRIGIDO
- **Descoberto em:** 2026-12-18 (Step5 F-01) · **Severidade:** Alta.
- **Sintoma/causa:** `app.js` monta `<option>` via template string em `innerHTML` sem escapar nome/código do tamanho e número do CA (origem: cadastros/importações de produtos; telas de trocas/movimentações/máquinas). `JsonSerializer` escapa `<` no JSON, mas `JSON.parse`+`innerHTML` reativam; CSP permite `script-src 'unsafe-inline'`, então handlers inline não são bloqueados (ex.: `</option><img src=x onerror=…>`).
- **Correção proposta:** construir opções com `document.createElement('option')`/`textContent` (ou escape antes de qualquer `innerHTML`); teste com payload `< > " '`; remover `unsafe-inline` quando viável.
- **Reteste:** pendente.

### BUG-080 — Auditoria duplicada por operação — CORRIGIDO
- **Descoberto em:** 2026-12-18 (Step5 F-05) · **Severidade:** Média.
- **Sintoma/causa:** o interceptor gera `AuditLog` automático p/ `Retirada`/`Devolucao`/`Troca` (não estão em `Ignorados`) e os controllers registram `Audit.RegistrarAsync("Criar", …)` na mesma operação → 2 logs por transação (polui a trilha, confunde investigação).
- **Correção proposta:** fonte única — suprimir o automático p/ entidades com evento manual equivalente (ou vice-versa); teste de contagem por operação.
- **Reteste:** pendente.

### BUG-081 — Recálculo de tempo de uso sem transação/lock — CORRIGIDO
- **Descoberto em:** 2026-12-18 (Step5 F-06) · **Severidade:** Média.
- **Sintoma/causa:** `RecalcularTempoUsoAsync` faz `ExecuteDelete` + `AddRange` + `SaveChanges` sem transação explícita nem lock por empresa: falha após o delete deixa a empresa sem snapshots; job diário × recálculo manual concorrentes podem violar o índice único / expor estado vazio-parcial.
- **Correção proposta:** delete+insert na mesma transação, serializado por empresa (applock), com log/reprocessamento por empresa.
- **Reteste:** pendente.

### BUG-082 — Ciclo de vida dos tokens de convite/reset frágil — CORRIGIDO
- **Descoberto em:** 2026-12-18 (Step5 F-07) · **Severidade:** Média.
- **Sintoma/causa:** `TokenService.CriarAsync` só insere (links anteriores continuam válidos); `ValidarAsync` lê sem bloqueio e `MarcarUsadoAsync` só após o reset (janela de reuso/concorrência); o POST de redefinição executa `user.Ativo = true` (conta desativada reativada pelo link).
- **Correção proposta:** invalidar tokens anteriores ao emitir; consumir com update condicional (`UsadoEmUtc IS NULL`) na mesma transação do reset; não reativar automaticamente (reativação administrativa à parte).
- **Reteste:** pendente.

### BUG-084 — Entrada inválida derruba o facial de todos os tenants (breaker global) — CORRIGIDO
- **Descoberto em:** 2026-12-18 (análise do Sonnet §2) · **Severidade:** Alta.
- **Sintoma/causa:** erro de frame no face-engine (`deploy/face-engine/main.py`) devolve HTTP 503; `HttpFaceBiometriaService.VerificarAsync` conta `>=500` como falha de transporte no circuit breaker — que é **singleton/global** — abrindo o circuito por 30s p/ todas as empresas. O controller (`PontoEntregaController.Facial`) só confere `Frames.Count == 3`, sem validar base64/tamanho (o limite de 4MB existe só no cadastro, `BiometriaService.CapturarAsync`). Cinco POSTs com 3 strings quaisquer derrubam o reconhecimento facial de todos os tenants.
- **Correção proposta:** engine devolve 422 p/ erro de entrada/validação (não conta no breaker); controller valida base64/tamanho antes de chamar; breaker por operação ou contagem só de falhas reais de transporte (timeout/conexão/5xx de infra).
- **Reteste:** pendente.

### BUG-085 — `/internal/caddy/ask` público enumera slugs de empresas — CORRIGIDO
- **Descoberto em:** 2026-12-18 (análise do Sonnet §5) · **Severidade:** Média.
- **Sintoma/causa:** `Caddyfile.prod` faz `reverse_proxy web:8080` de tudo (sem bloquear `/internal/*`); o middleware de tenant ignora o caminho e o endpoint responde 200 p/ domínio/slug ativo e 403 p/ inexistente — oráculo gratuito de enumeração de empresas ativas.
- **Correção proposta:** bloquear `/internal/*` no site público do Caddyfile (`respond 404`) — o on-demand TLS chama `web:8080` direto pela rede interna, não é afetado; opcionalmente responder sempre 200/403 uniforme.
- **Reteste:** pendente.

### BUG-086 — RLS fail-open com `SESSION_CONTEXT` NULL e dependência sem predicado explícito — CORRIGIDO
- **Descoberto em:** 2026-12-18 (análise do Sonnet §8b) · **Severidade:** Alta (latente).
- **Sintoma/causa:** `fn_TenantFilter` libera todas as linhas quando `CAST(SESSION_CONTEXT('EmpresaId') AS uniqueidentifier) IS NULL` (necessário p/ AdminRC/jobs/seed). Nem todo caminho passa pelo filtro global EF: `ApiV1Controller` (funcionarios/produtos/estoque/retiradas/devoluções/trocas/treinamentos) e serviços/jobs consultam **sem** predicado `EmpresaId ==` explícito, confiando apenas no contexto de sessão + filtro. Hoje o `TenantResolutionMiddleware` sempre define a empresa em host de tenant (sem vazamento atual), mas qualquer rota futura sem `DefinirEmpresa` (ou bypass acidental) vira cross-tenant silencioso — defesa única e frágil.
- **Correção proposta:** predicado explícito `EmpresaId == tenant` nas queries da API v1 e dos serviços (defesa em profundidade, como já fazem controllers/serviços principais); tornar o predicado RLS fail-closed com bypass explícito por flag de sessão separada (ex. `PermitirBypassTenant=1` só AdminRC/jobs/seed).
- **Reteste:** pendente.

### BUG-087 — Desafio facial: janela, linhas por F5, freios por sessão e lockout de supervisor — CORRIGIDO
- **Descoberto em:** 2026-12-18 (análise do Sonnet §10/§11; amplia o BUG-077) · **Severidade:** Média.
- **Sintoma/causa:** (a) O GET `/entrega/{id}/confirmar` cria a `VerificacaoFacial` com `ExpiraEmUtc = agora+60s` — a janela corre desde o carregamento da tela, não da captura; 1ª tentativa tardia → `desafio_expirado` consumindo uma das 5 tentativas, e mesmo uma aprovação pode vencer antes do confirmar (`VerificacaoConfirmavel` exige o prazo original). (b) Cada F5 grava uma nova linha pendente. (c) `TentativasFallback`/`MaxTentativasFaciais` são por `EntregaPendente` (re-preparar zera — já no BUG-077) e falhas de infraestrutura (`erro_engine`, `frames_invalidos`, `desafio_expirado`) contam como tentativa. (d) Cada senha errada de supervisor chama `AccessFailedAsync` → 5 erros bloqueiam a conta Identity do supervisor por 15min (operador hostil trava o supervisor).
- **Correção proposta:** prazo contado a partir de `ConcluidaEmUtc` (não do GET) e desafio criado por POST; contador de tentativas por funcionário/ponto (não por sessão) excluindo falhas de infraestrutura; rate-limit/contenção antes do `AccessFailedAsync` do supervisor.
- **Reteste:** pendente.

### BUG-088 — Alerta de estoque baixo síncrono e sem deduplicação dentro da retirada — CORRIGIDO
- **Descoberto em:** 2026-12-18 (análise do Sonnet §16) · **Severidade:** Média.
- **Sintoma/causa:** `TransacaoService.DispararPosRetiradaAsync` chama `INotificacaoService.DispararAsync(EstoqueBaixo)` **dentro** do request (pós-commit): `NotificacaoService` carrega **todos** os saldos da empresa e envia SMTP de forma síncrona, sem deduplicação — cada retirada enquanto houver estoque baixo reenvia o alerta (spam + latência na entrega).
- **Correção proposta:** enfileirar via Hangfire (`IJobScheduler.AgendarNotificacoes` já existe) e deduplicar por (alerta, produto/armazém, janela) — ex.: `NotificacaoEnvios` recente suprime reenvio.
- **Reteste:** pendente.

### BUG-089 — Vídeo de treinamento lido inteiro em memória a cada Range — CORRIGIDO
- **Descoberto em:** 2026-12-18 (análise do Sonnet §17) · **Severidade:** Média.
- **Sintoma/causa:** `TreinamentosController.Video` usa `_storage.LerAsync` (byte[] inteiro, até 110MB) + `enableRangeProcessing: true` — o range processing evita só a nova leitura do disco; cada seek/alocação de 110MB por request. `AbrirLeituraAsync` (stream) já existe na abstração e não é usado aqui.
- **Correção proposta:** servir via `AbrirLeituraAsync` (stream) com range processing; idem para `Arquivo` (PDF) se o volume justificar.
- **Reteste:** pendente.

### BUG-090 — CNPJ alfanumérico rejeitado — CORRIGIDO
- **Descoberto em:** 2026-12-18 (análise do Sonnet §18) · **Severidade:** Média.
- **Sintoma/causa:** a Receita Federal emitiu o primeiro CNPJ alfanumérico em 31/07/2026 (implantação progressiva; letras na raiz e na ordem). `Regras.SomenteDigitos`/`CnpjValido` aceitam só dígitos (14) → empresas novas com CNPJ alfanumérico são rejeitadas em `Empresa.Salvar`/`EmpresaValidator` (e em qualquer validação R17).
- **Correção proposta:** implementar o novo formato/validação de DV alfanumérico (manter compatibilidade com o numérico); revisar `MaxLength(14)`/unicidade por CNPJ no modelo.
- **Reteste:** pendente (casos numérico + alfanumérico válidos/inválidos).

### BUG-091 — Scripts de operação frágeis (backup e hardening SSH) — CORRIGIDO
- **Descoberto em:** 2026-12-18 (análise do Sonnet §19) · **Severidade:** Média (operacional).
- **Sintoma/causa:** (a) `backup-db-e-arquivos.sh`: `BACKUP DATABASE` p/ `/var/opt/mssql/backup` sem garantir a pasta (existe na imagem atual, mas o script não a cria) — com `set -euo pipefail`, um backup falho aborta o `deploy-vps.sh` antes de qualquer mudança (trava o deploy); o `tar` mistura storage+keys na mesma raiz (BUG-076) e esconde a causa com `2>/dev/null` + fallback silencioso. (b) `hardening-vps.sh`: `set_sshd PasswordAuthentication no` incondicional, sem checar `authorized_keys` — num primeiro deploy sem chave instalada, tranca o operador pra fora do SSH.
- **Correção proposta:** `mkdir -p` da pasta de backup no container (ou falhar com mensagem clara); não engolir o erro do tar; hardening só desliga senha se detectar chave autorizada válida (ou com confirmação explícita).
- **Reteste:** pendente (simulação em VPS/teste de script).

### BUG-092 — Baixas do Sonnet (parse, pareamento, código da ficha, rótulos, Hangfire, lockout, 2FA, GHCR, rollback) — CORRIGIDO
- **Descoberto em:** 2026-12-18 (análise do Sonnet, bloco final) · **Severidade:** Baixa (itens individuais abaixo).
- **Sintoma/causa:** (1) `NumberStyles.Any`+InvariantCulture: `"1,5"`→15 em `RetiradaFormHelper` (inválido→1 silencioso), devolução/troca (inválido→0) — importações fazem `Replace(',','.')` e estão certas. (2) Código de pareamento de 32 bits (`RandomNumberGenerator.GetBytes(4)`), rate-limit por IP e `ParearAsync` não remove `-`/espaços internos (digitar como exibido falha). (3) Código da ficha via `Guid.NewGuid()[..16]` tem 60 bits de entropia (nibble de versão fixo), não 64 como citado no BUG-045. (4) Rótulo "R06" p/ item duplicado (no plano R06=estoque) e R09 do plano ainda cita "últimos 6 meses" (código corrigido no BUG-034, plano desatualizado). (5) `Hangfire:ServerEnabled=false`: `Program.cs` não registra Hangfire mas `DependencyInjection` sempre registra `HangfireJobScheduler(IBackgroundJobClient)` → DI quebra nos controllers com `IJobScheduler`. (6) Login devolve msg distinta p/ conta bloqueada (enumera existência; BUG-047 genérico não cobre este ramo); `Desativar2FA` sem reautenticação (senha atual); `.Result` em `TrocarSenha` (já no BUG-078). (7) `GHCR_OWNER:-seu-usuario` placeholder no `deploy-vps.sh`; compose prod default `ghcr.io/newwebepi` × CI `${repository_owner}` divergem; rollback troca só a imagem (migrations não voltam — comportamento, mas não documentado). (8) Duas linhas iguais com CA numa devolução sem saldo prévio → 2 `SaldoEstoque` → violação de `UX_SaldosEstoque_Chave` → 500 (ramo com-CA do BUG-053; sem-CA duplica silencioso).
- **Correção proposta:** parse pt-BR ou rejeição explícita de inválido; normalizar pareamento (remover `-`/espaços) + entropia maior; entropia real de 64 bits (ou corrigir a doc p/ 60); alinhar rótulos R06/R09 no plano; scheduler no-op quando `ServerEnabled=false`; mensagem de lockout uniforme; reauth no `Desativar2FA`; unificar owner GHCR (variável obrigatória) e documentar a limitação do rollback; tratar `DbUpdateException` de saldo duplicado como erro de negócio (com BUG-053/069).
- **Reteste:** pendente.

---

### BUG-099..116 — Análises Qwen 4 Max + Sonnet (25/12/2026), validadas contra o código
- **Descoberto em:** 2026-12-25 · **Fonte:** `docs/web IA/qwen4-max.txt` e `docs/web IA/sonnet-plano-correcao.md` · **Plano:** `docs/web IA/PLANO-CORRECAO-2026-12-25.md` (fases 0–4, com gate de simulação por fase).
- **BUG-099 (Qwen B, Alta):** `deploy/docker-compose.prod.yml:30` usa vírgulas em `AllowedHosts`; o HostFiltering separa por `;` → nenhum host casa → **400 em produção**. Correção: `,` → `;`.
- **BUG-100 (Qwen A + Sonnet #7, Alta):** jobs Hangfire rodam sem tenant (`TenantSessionInterceptor` grava `EmpresaId=NULL, Bypass=0` → RLS fail-closed → `ExecutedEntregaAsync` não encontra a entrega e webhooks ficam `Pendente`). `ManutencaoJobs.ExecutarDiario` não é “0 em tudo” (lê `Empresas` sem RLS e passa o id), mas o webhook é o caso certo/grave. Junto: `FiltroEmpresaId` (AppDbContext) fica `null` sem contexto e o filtro global libera tudo (EF fail-open, assimétrico com a RLS fail-closed do BUG-086) — corrigir p/ `Guid.Empty` **com** bypass explícito nos jobs (menor privilégio: `DefinirEmpresa` por empresa; bypass só nos cross-empresa).
- **BUG-101 (Sonnet #1, Crítica):** `PontoEntregaController` grava em `EntregaPendenteItem` só `TamanhoAutorizado/AutorizadoPor/MotivoAutorizacao` (sem supervisor/senha/hora); na confirmação `ValidarSupervisorR03Async` exige `SupervisorUsuarioId`+`SupervisorSenha` → **sempre falha** com “Informe o supervisor autorizador”. `AutorizadoPor` persiste o texto do formulário (atribuição em cópia do input). Correção: migration com supervisor autenticado gravado pelo servidor; confirmação revalida ativo/permissão/≠operador sem pedir a senha de novo.
- **BUG-102 (Qwen E + Sonnet #2, Alta):** `ExecutarRetiradaAsync` captura só `DbUpdate*` (falta `OperacaoBloqueadaException` e SQL 1205/1222, que devolução/troca já tratam) e adquire locks de saldo na ordem dos itens → **500/deadlock** entre duas retiradas em ordem inversa. Residual do BUG-069.
- **BUG-103 (Qwen C, Média):** `AccountController` (RedefinirSenha/Convite) executa `ResetPasswordAsync` **antes** de `ConsumirAsync`, apesar do comentário dizer o contrário → duas requisições concorrentes com o mesmo token trocam a senha (last-writer-wins).
- **BUG-104 (Qwen D, Média):** POST `/admin/entrar/2fa` sem `[EnableRateLimiting("login")]` nem contador de falhas por usuário (o login e o 2FA do tenant têm guardas equivalentes).
- **BUG-105 (Sonnet #4, Alta):** `ValidarSupervisorR03Async` aceita **qualquer** `Editar` do supervisor (ex.: só treinamentos); o fallback exige `ponto_entrega`. Nuance: a senha errada hoje chama `AccessFailedAsync` (lockout do supervisor por terceiros) — remover a contagem exige rate-limit em `/retiradas`/trocas antes.
- **BUG-106 (Sonnet #3, Alta):** com `ExigirConfirmacao=true`, a retirada web é bloqueada mas `RegistrarTrocaAsync`/`TrocasController` não verificam → EPI novo entregue sem face/senha/supervisor. **Decisão pendente:** bloquear a troca × levar ao Ponto de Entrega.
- **BUG-107 (Qwen I, Baixa):** `EsqueciSenha` com `catch { }` sem log no envio do link (resposta neutra está certa; falta observabilidade).
- **BUG-108 (Qwen F, Média):** `UX_SaldosEstoque_Chave` com filtro `[CertificadoId] IS NOT NULL` exclui saldos sem CA — no SQL Server o índice único sem filtro já permitiria no máximo 1 `NULL`; o filtro só enfraquece (hoje mitigado por applock + tracker, BUG-053).
- **BUG-109 (Qwen E, Média):** `EstoqueService.AjustarAsync` sem os `catch` de concorrência/deadlock que as outras operações têm → 500 em ajuste concorrente.
- **BUG-110 (Sonnet #5, Média):** `GruposController.Detalhe` e `TreinamentosController` (lista de funcionários + `Registrar`) filtram só por empresa, sem `SetoresPermitidos`/`FuncionarioNoEscopoAsync` (incompletude do BUG-020/067).
- **BUG-111 (Sonnet #6, Média):** `IJobScheduler.AgendarCalculoUso` nunca é chamado pelo código de produto → tempo de uso recalcula só às 03:00/manual; EPI reposto no dia pode aparecer “vencido” até lá. Troca também não agenda alerta de estoque baixo.
- **BUG-112 (Qwen J, Baixa):** `RecalcularTempoUsoAsync` lê o histórico antes do applock/transação → snapshot pode nascer desatualizado (janela curta; corrigir movendo as leituras p/ dentro da transação).
- **BUG-113 (Qwen H, Baixa):** `AuditSaveChangesInterceptor.Snapshot` trunca o JSON em 8000 chars no meio → `DadosAntes/Depois` inválidos. (Duplicação em retry: `_pendentes.Clear()` em `Preparar` mitiga; truncamento é o ponto certo.)
- **BUG-114 (Qwen G, Baixa):** `Caddyfile.prod` só tem `https://` on-demand, sem bloco `http://` de redirect → subdomínio digitado sem `https://` não redireciona.
- **BUG-115 (Qwen K, Baixa):** `ValidarTokenDispositivoAsync` atualiza `UltimoAcessoEmUtc` via `ExecuteUpdate` a cada request do tablet (write amplification no polling) — confirmar o ponto e aplicar throttling.
- **BUG-116 (Qwen L, Baixa):** `Encrypt=False` nas connection strings de produção (rede interna, mas endurecível) e alinhamento HSTS/CSP (CSP `unsafe-inline` já era pendência do BUG-079).
- **Não-bugs confirmados na validação:** pontos “OK” do Qwen (idempotência, antiforgery, e-mail único/tenant, anti-SSRF, path traversal, pareamento); numeração 093–104 sugerida pelo Qwen (já ocupada até 098); qtd do grupo como sugestão e EPI devolvido contando em uso (decisões de produto/negócio, não defeitos).
- **Reteste:** pendente por fase (ver plano) — nenhuma correção aplicada ainda.

---

### BUG-117..130 — Análise web IA (29/12/2026), validada contra o código (30/12/2026)
- **Descoberto em:** 2026-12-29 · **Fonte:** `docs/web IA/rccWebEPI análise e plano de correção.md` · **Validação:** `docs/web IA/VALIDACAO-2026-12-30.md` (14/14 **REAL**, contra o commit `58247b9`; nenhum código alterado).
- **BUG-117 (Crítica):** `FichaService.cs:98-101` lista `Retiradas` sem filtro de status; `PontoEntregaController.RegistrarFalhaConfirmacaoAsync` (`:57-82`, chamado em `:492`/`:573`) grava `Retirada` com `Status = Cancelada` + itens (BUG-063) → a ficha mostra a tentativa recusada como entrega. Modelo padrão sem coluna `status` (`FichasControllers.cs:66`, `AdminController.cs:183`; seed tem `SeedService.cs:418`). Correção: filtrar `Status == Entregue` na ficha; reemitir fichas afetadas (filtro Status = Cancelada).
- **BUG-118 (Crítica):** `RegistrarTrocaAsync` chama `ConstruirValidarAsync(..., validarR02: false)` (`TransacaoService.cs:834`) mantendo a R05 (`:139-145`) → mesma bota entregue ontem com `PeriodoDias = 180` não pode ser trocada; e com `BloqueiaTamanhoDiferente` a troca de tamanho exige R03 (`:157-160`), mas `TrocaItemInput`/controller/view não têm supervisor (`Dtos.cs:95-104`, `TransacoesControllers.cs:566-586`). Testes de troca usam `PeriodoDias = 1` (`AnaliseWebSonnetTests.cs:353`, alterado 30→1 no `58247b9`), escondendo a regressão (BUG-035 + BUG-096).
- **BUG-119 (Crítica):** `deploy/Caddyfile.prod:30-34` (`http://` + `@acme` → `reverse_proxy caddy:80`, o próprio container) → loop infinito em `/.well-known/acme-challenge/*` com token inexistente. Regressão do BUG-114; correção: remover o bloco `@acme` (Caddy atende HTTP-01 sozinho).
- **BUG-120 (Crítica, operacional):** repositório `xcoelho/rccWebEPI` público (API GitHub: `"private": false`) com `ops/teste-remoto/gerar-link-acesso.mjs:73` (`admin`/`Admin@2026!`), `ops/teste-remoto/ultimo-link.txt` (URL do túnel + token de reset) e `exemplos/concorrente/**` versionados. Ação: parar túnel, repo privado, limpar arquivos, senha via variável de ambiente e rotacionar segredos expostos.
- **BUG-121 (Alta):** `FuncionariosController.Importar` modo `atualizar` (`:412-413`) sobrescreve todos os campos (coluna ausente → `null`) e `:393` mapeia `Situacao` vazia → `Ativo` (reativa desligado). Correção: alterar só colunas presentes; situação vazia mantém a atual.
- **BUG-122 (Alta):** marcar `Desligado` (`SalvarBasico` `:184-196` / importação) não desativa o usuário web (login só checa `user.Ativo`, `AccountController.cs:69-76`) nem revoga biometria; a R03 (`TransacaoService.cs:66-75`) aceita o desligado se tiver `ponto_entrega` Editar. Só a exclusão desativa usuário (`:307-308`). Correção: desativar usuário, renovar security stamp, revogar biometria e apagar senha do dispositivo ao desligar + limpeza única.
- **BUG-123 (Alta):** R02 (`TransacaoService.cs:178-192`) não ignora produto inativo; o item inativo é rejeitado em `:134` → se um EPI obrigatório vencido é inativado (ou sem estoque/CA válido), nenhuma retirada do funcionário passa. Correção: ignorar inativos na R02 (e decidir estoque/CA).
- **BUG-124 (Média):** `ExportacaoJobs.RecalcularTempoUso` (`Jobs.cs:50-58`) também chama `DispararAsync(TempoMaximoUso)`; `AgendarCalculoUso` roda após cada retirada/devolução/troca (`TransacaoService.cs:617, 780, 939`); dedup de 6h (`NotificacaoService.cs:103-108`) → até 4 e-mails iguais/dia (efeito colateral do BUG-111). Correção: job só recalcula; envio fica no diário.
- **BUG-125 (Média):** política `login` = 10/min por `host/IP` (`Program.cs:123-126`) aplicada aos 3 POSTs de transação no `58247b9` (`TransacoesControllers.cs:200, 382, 555`, BUG-105) → login e operadores compartilham o limite (429 na troca de turno). Correção: política própria pós-autenticação (ex.: 60/min por usuário) + contador separado de senha de supervisor.
- **BUG-126 (Média):** `ExecutarRetiradaAsync` valida R05 antes da transação (`TransacaoService.cs:390` vs `:413`) e só adquire locks de saldo (`:418-430`); `RecursoFuncionario` existe em devolução (`:715`) e troca (`:847`), não na retirada → duas retiradas paralelas do mesmo funcionário furam a R05. Correção: lock `RecursoFuncionario` no início da tx e revalidar regras dentro.
- **BUG-127 (Média):** `TransacoesControllers.cs:19` (`FiltrosHelper.OpcoesAsync`) e `:351` (devolução) — também `:522` (troca) — excluem `Desligado`; fichas `Emitir`/`Lote` só listam `Ativo` (`FichasControllers.cs:269, 313`). Correção: incluir desligados identificados na devolução/filtros; conferir emissão de ficha.
- **BUG-128 (Baixa):** `ManutencaoJobs.ExecutarDiario` (`Jobs.cs:93-118`) roda o laço por empresa com bypass ligado (`LimparEntregasExpiradas` `:124` / `PurgarAuditoriaAsync` `:146`; `DefinirEmpresa` não desliga o bypass, `CoreServices.cs:20-23`; filtro global desligado, `AppDbContext.cs:21`). Sem vazamento hoje (consultas filtram `EmpresaId`). Correção: `DefinirBypass(false)`.
- **BUG-129 (Baixa):** `PontoEntregaController.Preparar` (`:177`) valida `CopiarInput(input)` (`TransacaoService.cs:221`); o nome autenticado fica na cópia e a entrega pendente grava o texto do formulário em `AutorizadoPor`/`SupervisorNome` (`PontoEntregaController.cs:199, 202`); a Retirada confirmada sai correta (`TransacaoService.cs:306-312`). Residual do BUG-101.
- **BUG-130 (Baixa, configuração):** `LimiarMinimo = 70` / `LimiarPadrao = 85` (`BiometriaContratos.cs:71-73`); `face-engine/main.py:359-360` → nota 70 = cosseno 0,40 (usual Facenet512 0,70 = nota 85). Subir o mínimo para 83–85 e calibrar com rostos reais.
- **Extra confirmado:** `QuantidadeRetiradaDisponivelAsync` (`TransacaoService.cs:667-673`) sem nenhum chamador.
- **Correção 2026-12-30 (lote aprovado: 117, 118, 119, 121, 122, 123, 128, 129, 130 — "Fase 5"):**
  - **BUG-117:** `FichaService` filtra `r.Status == StatusRetirada.Entregue` (a ficha é comprovação NR-6). Reemissão das fichas já geradas = procedimento operacional pendente (relatório de Retiradas com Status = Cancelada).
  - **BUG-118:** `RetiradaItemInput.IsencaoR05Troca` (definido só pelo serviço em `RegistrarTrocaAsync`, produto novo = devolvido) isenta a R05; `TrocaItemInput` ganhou `TamanhoAutorizado/AutorizadoPor/MotivoAutorizacao/SupervisorUsuarioId/SupervisorSenha/FixarTamanho`; `TrocasController`/`Trocas/Nova` com campo de autorização R03 e checkbox "Novo tamanho passa a ser o fixado"; `TrocaItem` persiste a autorização (migration `Fase5TrocaR03Desligado`); `RegistrarTrocaAsync` atualiza `FuncionarioTamanhoFixado` quando marcado.
  - **BUG-119:** `deploy/Caddyfile.prod` sem o bloco `@acme` (só `redir https://{host}{uri} 308`); Caddy atende HTTP-01 internamente. Sem binário `caddy` no host local — validação fica no CI/deploy.
  - **BUG-121:** `FuncionariosController.Importar` (modo atualizar) altera só colunas presentes no arquivo e situação vazia mantém a atual (criação segue com Ativo).
  - **BUG-122:** `FuncionariosController.AplicarDesligamentoAsync` (chamado no `SalvarBasico` e na importação quando `Situacao == Desligado`) desativa o usuário web + renova `SecurityStamp`, revoga biometria ativa (apaga template, motivo "Desligamento do funcionário") e limpa `SenhaDispositivoHash`; limpeza única dos já desligados via SQL na migration `Fase5TrocaR03Desligado` (com bypass de RLS). Contas de usuário: **atenção** — se o funcionário for reativado depois, o usuário web precisa ser reativado manualmente (comportamento intencional).
  - **BUG-123:** `ConstruirValidarAsync` (R02) ignora produto inativo. Sem estoque / sem CA válido: decisão de negócio pendente ("liberar com justificativa").
  - **BUG-128:** `ManutencaoJobs.ExecutarDiario` chama `DefinirBypass(false)` após limpeza/purga e antes do laço por empresa.
  - **BUG-129:** `TransacaoService.ValidarRetiradaAsync` copia o `AutorizadoPor` autenticado da cópia validada de volta para o input do chamador (entrega pendente grava o nome do supervisor autenticado).
  - **BUG-130:** `RegrasBiometria.LimiarMinimo = 83`; textos/validação em `Biometria/Index.cshtml` e `app.js` (83–95); manuais e docs atualizados.
  - **Testes novos:** `tests/NewWebEpi.Tests.Integration/AnaliseWebR3Tests.cs` (9 testes) + `BiometriaTests.ValidarLimiar_Entre83E95` atualizado; `JobsTenantTests` tornou-se autossuficiente (cria `PontoEntrega` se o seed não tiver — antes dependia de resíduo de outra rodada).
  - **Reteste (gate local 2026-12-30, SQL Server Express; app local Release sem Docker):** build Release 0 erros (15 avisos pré-existentes); unitários **191/191**; integração **50/50** (9 novos); `dotnet ef migrations has-pending-model-changes` = **"No changes"**; E2E Node: `fluxos-http` 0, `ct-complementar` 34/34, `regressao-varredura` 43/43, `regressao-webhooks` 10/10, `biometria-admin` 0, `entrega-online-biometria` 0, `simulacao-fase1-r03`/`fase2-seguranca`/`fase3-integridade` 0, `pwa-camera-unit` 0, `bug079-xss-unit` 4/4, `bug015`/`bug016`/`bug017` OK. Observação: as baterias E2E tiveram de ser espaçadas >60s por causa do **BUG-125** (rate-limit compartilhado ainda aberto — reproduzido: login/POST em sequência → 429).

### Rodada 4 — Auditoria `plano_auditoria_correcoes.md` (NEW-01..NEW-17) — validada em 2026-12-30 contra o commit `3f52f06` (sem correção de código)

- **Resultado:** 17 novos itens auditados → **16 reais + 1 parcialmente procedente (NEW-10)**; nenhum falso positivo integral; 4 sub-alegações improcedentes/sem impacto (ver `docs/web IA/VALIDACAO-AUDITORIA-2026-12-30.md` §6). 5 bugs já abertos (120/124/125/126/127) reconfirmados; 8 melhorias confirmadas pendentes; 1 achado extra (BUG-148). Registrados como `BUG-131..148` (`ABERTO`).
- **NEW-01 → BUG-131 (Alta):** `AdminController.cs:110` `_users.GetUserAsync(User)` no desafio 2FA retorna `null` (o cookie é `Identity.TwoFactorUserId`) → lockout/auditoria de falha do AdminRC (BUG-104) nunca executam. Correção: `_signIn.GetTwoFactorAuthenticationUserAsync()`.
- **NEW-02 → BUG-132 (Baixa, latente):** middleware (`Middlewares.cs:99`) só aplica `DeveTrocarSenha`/`Requer2FA` em host de tenant; `AdminController.Login` não verifica. Sem gatilho atual (seed cria AdminRC com flags false; só AdminEmpresa recebe os flags).
- **NEW-03 → BUG-133 (Alta):** `WebhookSeguranca.EhPrivadoOuProibido` não normaliza IPv4-mapeado nem bloqueia ULA/`::`; verificado em .NET 10 que `::ffff:127.0.0.1` já é bloqueado (IsLoopback), mas `::ffff:169.254.169.254`/`::ffff:10.x`/`fc00::/7`/`::` passam. `CriarWebhook` não chama `HostPermitidoAsync`; entrega re-resolve DNS e abre novo `HttpClient` (rebinding/TOCTOU); `resp` sem `using` (`NotificacaoService.cs:185`). Residual do BUG-058.
- **NEW-04 → BUG-134 (Alta):** IDOR intra-tenant por setor em `PontoEntregaController.Index`/`CarregarPendenteAsync`/`Cancelar`, `FichasController.Emitir` (`ViewBag.Emitidas`) e `TreinamentosController.Detalhe`/`ExcluirRegistro`. Residual do BUG-110.
- **NEW-05 → BUG-135 (Alta):** `required` fixo em `novoProduto_@i`/`novoTamanho_@i` (Troca) e `tamanho_@pid` (Retirada) bloqueia submit parcial; `data-validar-devolucao` valida linhas não marcadas. `max=""` é latente (sempre preenchido na devolução).
- **NEW-06 → BUG-136 (Média):** `RetiradaPreparoService.cs:57-60` sem `Trocas` no histórico (residual do BUG-055).
- **NEW-07 → BUG-137 (Média):** dropdown de supervisores com qualquer `p.Editar` (residual do BUG-105), inclusive no trecho novo da troca (`TransacoesControllers.cs:529-534`).
- **NEW-08 → BUG-138 (Média):** `TrocasController.Nova` GET sem checar `ExigirConfirmacao` (residual do BUG-106).
- **NEW-09 → BUG-139 (Média):** `FuncionariosController.Exportar` manda `funcaoId` em `filtro.Tipo`; `QueryFuncionarios` nunca lê.
- **NEW-10 → BUG-140 (Média, parcial):** reais: sem rate-limit em `POST /redefinir-senha`/`/convite`; reset sem rechecar `user.Ativo`; `AlternarAtivo` sem girar stamp; `AplicarDesligamentoAsync` sem `AcessoWeb=false`; `AccountController.TwoFactor` sem auditoria/`AccessFailed`. Improcedentes: stamp já é girado em `RedefinirSenha` (ResetPasswordAsync) e em `TrocarSenha` (ChangePasswordAsync; outras sessões caem no intervalo padrão de 30 min do SecurityStampValidator).
- **NEW-11 → BUG-141 (Média):** `deploy/face-engine/main.py` — API key com `!=`/fail-open; liveness `is_real` default True e sem fallback opencv; warm-up inválido e sem lock; `max(sims)`; sem teto de frames.
- **NEW-12 → BUG-142 (Média):** `Regras.SomenteAlfanumerico`/`CnpjValido` aceitam Unicode (`Ç`/`É`) em vez de ASCII.
- **NEW-13 → BUG-143 (Baixa):** `SegredoCriptografado` fora da lista de omissão do `Snapshot` (`Interceptors.cs:142`).
- **NEW-14 → BUG-144 (Baixa):** `ponto-entrega.js:153-155` segue sem desafio; `PontoEntregaController.Facial` cria verificação on-the-fly (residual do BUG-087).
- **NEW-15 → BUG-145 (Baixa):** parser CSV quebra campos multilinha entre aspas; omissão `\t`/`\r` no CSV injection é inócua (`TrimStart` remove antes).
- **NEW-16 → BUG-146 (Baixa):** `ExcluirTamanho`/`ExcluirCertificado`/`ArmazensController.Excluir` sem checar todos os vínculos (FK `NoAction` → 500); `ProdutosController.Importar` sem `ProdutoValidator`, sem auditoria e sobrescrevendo campos ausentes.
- **NEW-17 → BUG-147 (Baixa, pacote):** CIDR IPv4 `/99` aceito no cadastro; ZIP temporário fora de `finally` e com stream aberto; retry reenvia o 1º e-mail; disparo manual com dedup de 6h e dispara o tipo inteiro; devolução/troca sem rechecar idempotência no catch; `FichaService` consulta `ProdutoCertificados` 2×; `EntregarWebhook` retorna com bypass quando `empresaId==null`; `MarcarUsadoAsync` morto/incompatível com AsNoTracking; (sem impacto atual) falta filtro `Status==Entregue` em devoluções/trocas na ficha.
- **Extra → BUG-148 (Baixa):** R03 da troca (BUG-118) não aparece na ficha (`Autorizacao="-"`) nem na exportação de trocas (`TabelaTrocas`).
- **Correção 2026-12-30 ("Fase 6" — lote da auditoria aprovado: BUG-120/124/125/126/127 + 131..148):**
  - **120:** removidos do git `ops/teste-remoto/ultimo-link.txt` e `exemplos/concorrente/**`; `gerar-link-acesso.mjs` usa `EPI_ADMIN_USER`/`EPI_ADMIN_PASS`. **Operacional pendente (fora do código):** tornar o repositório privado no GitHub e rotacionar as senhas expostas.
  - **124/125/126/127:** alerta fora do job de recálculo; `transacoes` (60/min por usuário) + `UseRateLimiter` após `UseAuthentication` + `LimiteTentativasSupervisorR03`; lock `RecursoFuncionario` + revalidação na transação; `Desligado` (com `[Desligado]`) em filtros/devolução/fichas.
  - **131..148:** 2FA AdminRC/tenant com `GetTwoFactorAuthenticationUserAsync` (lockout/auditoria; guarda contra contagem dupla do Identity .NET 10); flags de sessão no host admin e host com ponto final + `/sw.js`/manifest/`/img` fora dos redirects; anti-SSRF IPv6/ULA/`::` + DNS no cadastro + `ConnectCallback` + `resp` com `using`; escopo de setores em Ponto de Entrega/Fichas/Treinamentos; `required` dinâmico nas linhas marcadas + validação de devolução por linha; preparo com trocas e supervisores só `ponto_entrega`; GET de troca bloqueado com `ExigirConfirmacao`; `FuncaoId` na exportação; rate-limit reset/convite, reset recusa inativo, `AlternarAtivo` gira stamp, desligar zera `AcessoWeb`; `face-engine` (hmac/fail-closed, liveness `is_real is True` + opencv, lock+warm-up, mediana, teto de frames); CNPJ ASCII; `SegredoCriptografado` fora do snapshot; desafio obrigatório no facial; parser CSV multilinha + `\t`/`\r`; vínculos de exclusão + import de produtos validado/auditado/colunas presentes; pacote baixo (CIDR por família, ZIP em `finally`, dedup por destinatário, disparo manual por alerta, idempotência no catch, consulta única de certificados/status, bypass em `finally`, `MarcarUsadoAsync` removido); ficha/export de trocas com autorização R03.
  - **Testes novos:** `tests/NewWebEpi.Tests.Integration/AuditoriaFase6Tests.cs` (21 testes) + unitários (`WebhookSegurancaTests`, `CnpjAlfanumericoTests`, `CsvInjectionTests`, `AuditoriaFase6UnitTests`); scripts E2E `regressao-webhooks` (DNS), `simulacao-fase2-seguranca` (GET troca) e `entrega-online-biometria` (desafio obrigatório) ajustados. Testes antigos ajustados: `Onda3` (saldo 14 — antes dependia de saldo obsoleto no tracker) e seleção de admin por mais permissões em `AnaliseWebR3Tests`.
  - **Reteste (gate local 2026-12-30):** build Release 0 erros; unitários **216/216**; integração **71/71** (21 novos); `dotnet ef has-pending-model-changes` = No changes; `python -m py_compile` OK; E2E: `fluxos-http` 0, `ct-complementar` 34/34, `regressao-varredura` 43/43, `regressao-webhooks` 11/11, `biometria-admin` 0, `entrega-online-biometria` 0 (inclui 400 sem desafio), simulações Fase 1/2/3 0, `pwa-camera-unit` 0, `bug079` 4/4, `bug015/016/017` OK; smoke de interface (troca/ficha/devolução) 0 falhas. Observação: baterias muito próximas ainda podem tomar 429 na política **de login** (10/min por host/IP, por desenho — as transações não compartilham mais esse limite).

> **Itens validados e NÃO registrados como bug** (ver `docs/web IA/VALIDACAO-2026-12-18.md` §4):
> vazamento de `ex.Message` de webhook na tela (não exibido em view); R01 sem teto de quantidade
> (UI diz "Sugerido" — decisão de produto); `TotalUnidades` da devolução com fator atual (cosmético);
> e-mail multi-destinatário com status parcial (observabilidade); bypass do seed e `AllowedUserNameCharacters`
> (intencionais). Validação round 2 sobre o commit `8b45ae8`; a análise do Sonnet (`sonnet.txt`, vazio
> em 18/12/2026) será validada separadamente quando disponível.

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
| 2026-12-18 (validação web IA round 2) | BUG-048..082 (registrados ABERTOS; **sem correção de código**) | revisão estática item a item contra o commit `8b45ae8` + `bugs.md`; nenhum build/teste executado nesta rodada | **documentado** — correções aguardam aprovação | `docs/web IA/VALIDACAO-2026-12-18.md` |
| 2026-12-18 (análise Sonnet) | BUG-084..092 (registrados ABERTOS; **sem correção de código**; itens já mapeados reforçam BUG-048/049/053/054/055/058/059/060/064/067/069/076/077/080/081/082) | revisão estática item a item contra o commit `8b45ae8` + `bugs.md`; CNPJ alfanumérico confirmado externamente (Receita, jul/2026) | **documentado** — correções aguardam aprovação | `docs/web IA/VALIDACAO-SONNET-2026-12-18.md` |
| 2026-12-18 (onda 1) | BUG-050, 057, 061, 065, 066, 067, 070, 079 | build Release 0 erros; unitários 153/153 (`CsvInjectionTests`); `pwa-camera-unit.mjs` 0 falhas; `bug079-xss-unit.mjs` 4/4; integração/E2E **não executados** (Docker parado, sem stack) | **CORRIGIDO local; reteste integração/E2E PASS 2026-12-19** | `tests/NewWebEpi.Tests.Unit/CsvInjectionTests.cs`, `tests/NewWebEpi.Tests.Integration/FichaPdfGeneratorTests.cs` (conteúdo) + `AnaliseWebSonnetTests` (BUG-050), `tests/e2e/regressao-varredura.mjs` (A3 estendido), `tests/e2e/bug079-xss-unit.mjs` |
| 2026-12-18 (onda 2) | BUG-048, 049, 052, 055, 060, 064, 082, 084, 086, 090 | build Release 0 erros; unitários 167/167 (`CnpjAlfanumericoTests` + sonda face); `pwa-camera-unit.mjs` 0 falhas; `bug079-xss-unit.mjs` 4/4; migration `20261218215900_Onda2Correcoes`; integração/E2E **não executados** (sem stack) | **CORRIGIDO local; reteste integração/E2E/VPS pendente** | `tests/NewWebEpi.Tests.Unit/CnpjAlfanumericoTests.cs`, `FaceEngineCircuitBreakerTests` (sonda), `AnaliseWebSonnetTests.Onda2_*` (CA/troca/relógio/idempotência/tokens) |
| 2026-12-18 (onda 3) | BUG-051, 053, 054, 058, 059, 068, 069, 071, 072, 073, 074, 080, 081, 085, 087, 088, 089, 091 | build Release 0 erros; unitários 180/180 (`WebhookSegurancaTests`); `pwa-camera-unit.mjs` 0 falhas; `bug079-xss-unit.mjs` 4/4; `node --check` JS OK; `docker compose config` prod OK; EF sem pendências; integração/E2E **não executados** (sem stack) | **CORRIGIDO local; reteste integração/E2E/VPS pendente** | `WebhookSegurancaTests`, `AnaliseWebSonnetTests.Onda3_*` (R03/auditoria/saldo), Caddy/compose/scripts |
| 2026-12-18 (onda 4) | BUG-062, 063, 075, 076, 078, 092 | build Release 0 erros; unitários 190/190 (`Onda4Tests`); `pwa-camera-unit.mjs` 0 falhas; `bug079-xss-unit.mjs` 4/4; `docker compose config` prod OK; migration `Onda4RowVersion`; integração/E2E **não executados** (sem stack) | **CORRIGIDO local; reteste integração/E2E/VPS pendente** | `Onda4Tests`, `AnaliseWebSonnetTests.Onda4_*` (armazém/mínimo), scripts DP/backup |
| 2026-12-19 (validação completa) | BUG-048..092 (Ondas 1–4) | stack dev com seed fictício; unitários 190/190; integração 38/38 (SQL dev externo); fluxos-http 0 falhas; CT complementar 34/34; regressão varredura 42/42 (1 skip documentado BUG-067 devolução); regressão webhooks 10/10 (SSRF); bug015/016/017 PASS; Playwright não executado (spawn cmd EBUSY neste host) | **PASS local; VPS pendente (032/033/044/048/054/076/085/091)** | migrations corrigidas (Onda2/Onda4), `EntrarAsync` detach, `TokenService` AsNoTracking, pareamento normalizado, job export com bypass |
| 2026-12-19 (verificação computer use + correções) | BUG-093..098 (ACH-01..08) | verificação via browser + baterias (ver `docs/RELATORIO-VERIFICACAO-2026-12-19.md`); correções: datas pt-BR (CA/admissão), feedback R07/limiar, R05 período mínimo, aliases de importação, baterias E2E autossuficientes; build 0 erros; unitários 190/190; integração 39/39 (novo teste R05); fluxos-http 0; CT complementar 34/34; varredura 43/43; webhooks 10/10; PWA 28/28; biometria-admin 0 falhas; entrega-online 0 falhas | **PASS local; VPS pendente (032/033/044/048/054/076/085/091)** | `docs/RELATORIO-VERIFICACAO-2026-12-19.md`, `tests/e2e/{biometria-admin,entrega-online-biometria,ct-complementar,fluxos-http,regressao-webhooks}.mjs`, evidências em `tests/evidence/verificacao-2026-12-19/` |
| 2026-12-25 (análises Qwen+Sonnet, Fases 0–4) | BUG-099..116 | build Release 0 erros; vulneráveis 0; unitários 190/190; integração 41/41 (incl. `JobsTenantTests` 2/2); EF sem pendências; composes dev/prod OK; `caddy validate` OK; fluxos-http 0; CT complementar 34/34; varredura 43/43; webhooks 10/10; PWA 0; entrega-online/biometria-admin 0 (stub); simulações Fase1-R03/Fase2-seguranca/Fase3-integridade 0 falhas (como operador) | **PASS local; VPS/smoke-prod pendentes (032/033/044/048/054/076/085/091)** | `docs/web IA/PLANO-CORRECAO-2026-12-25.md`, migrations `Fase1R03Supervisor`/`Fase3SaldoUnicoSemCa`, `tests/e2e/simulacao-fase{1-r03,2-seguranca,3-integridade}.mjs`, `tests/NewWebEpi.Tests.Integration/JobsTenantTests.cs`, CI `smoke-prod` |
| 2026-12-30 (validação web IA round 3) | BUG-117..130 (registrados ABERTOS; **sem correção de código**) | revisão estática item a item contra o commit `58247b9` + `bugs.md`; repositório confirmado público via API do GitHub; nenhum build/teste executado nesta rodada | **documentado** — 14/14 REAIS; correções aguardam aprovação | `docs/web IA/VALIDACAO-2026-12-30.md` |
| 2026-12-30 (correção BUG-117, 118, 119, 121, 122, 123, 128, 129, 130 — "Fase 5") | 9 bugs corrigidos; 120/124/125/126/127 seguem ABERTOS | build Release 0 erros; unitários 191/191; integração 50/50 (SQL Express local; 9 novos `AnaliseWebR3Tests`); EF `has-pending-model-changes` = No changes; `fluxos-http` 0; CT 34/34; varredura 43/43; webhooks 10/10; biometria-admin 0; entrega-online 0; simulações Fase 1/2/3 0; PWA 0; bug079 4/4; bug015/016/017 OK (baterias espaçadas >60s por causa do BUG-125/429) | **PASS local; VPS/smoke-prod pendentes (032/033/044/048/054/076/085/091); caddy validate no CI** | `tests/NewWebEpi.Tests.Integration/AnaliseWebR3Tests.cs`, migration `Fase5TrocaR03Desligado`, `deploy/Caddyfile.prod`, `docs/manuais/*` |
| 2026-12-30 (validação da auditoria `plano_auditoria_correcoes.md`) | NEW-01..17 → BUG-131..148 (registrados ABERTOS; **sem correção de código**) | revisão estática item a item contra o commit `3f52f06` + `bugs.md`; verificação empírica .NET 10 de `Uri.Host`/`IPAddress` no NEW-03; `git ls-files` reconfirmando o BUG-120; nenhum build/teste executado nesta rodada (o build Release do `3f52f06` já havia sido validado no gate de 2026-12-30: 0 erros) | **documentado** — 16 reais + 1 parcial (BUG-140); 4 sub-alegações improcedentes; 8 melhorias confirmadas; correções aguardam aprovação | `docs/web IA/VALIDACAO-AUDITORIA-2026-12-30.md` |
| 2026-12-30 (correção da auditoria — "Fase 6") | BUG-120/124/125/126/127 + BUG-131..148 (18 corrigidos; pendência operacional: repo privado/rotação do 120) | build Release 0 erros; unitários 216/216; integração 71/71 (21 novos `AuditoriaFase6Tests`); EF `has-pending-model-changes` = No changes; `py_compile` OK; E2E: fluxos-http 0, CT 34/34, varredura 43/43, webhooks 11/11, biometria-admin 0, entrega-online 0, simulações Fase 1/2/3 0, PWA 0, bug079 4/4, bug015/016/017 OK; smoke de interface 0 falhas | **PASS local; VPS/smoke-prod pendentes (032/033/044/048/054/076/085/091)** | `tests/NewWebEpi.Tests.Integration/AuditoriaFase6Tests.cs`, `AuditoriaFase6UnitTests.cs`, `WebhookSeguranca.cs`, `transacoes` policy em `Program.cs` |
| _(próximas rodadas)_ | | | | |
