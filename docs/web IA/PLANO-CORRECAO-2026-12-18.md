# Plano de correção consolidado — BUG-048..092 (2026-12-18)

> Consolida as validações round 2 (`VALIDACAO-2026-12-18.md`, BUG-048..082) e Sonnet
> (`VALIDACAO-SONNET-2026-12-18.md`, BUG-084..092). **43 bugs abertos** no total
> (1 Crítico, 13 Altos, 22 Médios, 7 Baixos). Nenhuma correção foi executada — este é o mapa.
>
> Convenções: **P** = pequeno (1 arquivo/1 método), **M** = médio (vários arquivos/sem migration),
> **G** = grande (migration + telas + processo) — esforço relativo, não prazo.
> Cada item lista a correção mínima + o teste que a acompanha (a lição do round 2: sem teste do
> entorno, o bug volta pela porta adjacente). Decisões de negócio estão marcadas **DECIDIR**.

## Decisões pendentes (bloqueiam itens abaixo)

| # | Decisão | Afeta | Recomendação |
|---|---|---|---|
| D1 | Troca reinicia o relógio de vencimento (R02/R09)? | BUG-055 | **Sim** — troca conta como entrega; R02 deixa de cobrar o item substituído |
| D2 | CA vencido (`DataValidade`) bloqueia entrega? | BUG-050 | Bloquear com mensagem clara (ou avisar se preferir só alertar) |
| D3 | Autorização R03 autenticada de verdade ou só registrada? | BUG-051 | Autenticada (espelhar fallback do Ponto de Entrega) |
| D4 | R01 limita quantidade/repetição no período? | (K5, não-bug) | Hoje UI diz "Sugerido" — documentar como flexibilidade intencional ou limitar; decidir |
| D5 | Motor facial real homologado ou biometria desligada em prod? | BUG-048 | Sem motor real, manter `ExigirConfirmacao=false` |

## P0 — antes de produção/biometria (bloqueantes)

| Bug | Correção | Esforço |
|---|---|---|
| **048** | Sonda comportamental do engine no boot (inscrever A → verificar B deve falhar); tirar `build:` do `face-engine` no compose prod e fixar `image:` por digest; `deploy-vps.sh` sem `--build` do stub; CI sem publicar o stub como `latest`; fixar `engine="placeholder"` no código do stub (não em env). **DECIDIR D5** | M |
| **067** | `SetorPermitido` nos 3 `Detalhes` (retiradas/devoluções/trocas) + estender o teste A3 p/ os 3 endpoints | P |
| **065** | Gravar `"Devolucao"` (sem cedilha) em `FichaService` e normalizar `Inclui()`; teste de conteúdo do PDF com 1 devolução | P |
| **066** | URL base de configuração no job de lote (hoje `null`) + imprimir `UrlVerificacao` no PDF | P/M |
| **049+060** | Elegibilidade/R07 por `(produto,tamanho,CA)` **e** somar o lado novo da troca como disponível; telas mostram/postam CA por item; teste integração "2 CAs" + "devolução após troca" | M |
| **055** | **DECIDIR D1**; se sim: "última entrega" = retiradas ∪ trocas-novo na R02 e no snapshot | M |
| **079** | `app.js`: montar `<option>` com `createElement`/`textContent` (sem `innerHTML`); teste com payload `<img onerror>` | P |

## P1 — próximo ciclo (segurança + corretude)

| Bug | Correção | Esforço |
|---|---|---|
| **064** | Período no SQL **antes** do `Take` (7 pontos) + sinalizar truncamento no nome/cabeçalho; teste com volume > teto | M |
| **050** | Filtrar `Produto.Ativo` no preparo + rejeitar no servidor (retirada/troca-novo); **DECIDIR D2** (validade do CA) | P |
| **052** | `ChaveIdempotencia` em `Devolucao`/`Troca` + índice único filtrado (migration) + hidden `idempotencyKey` + retorno idempotente | M |
| **057** | Exigir `PodeEditar("modelos_ficha")` em Emitir/Lote POST (alinhar GETs) | P |
| **068** | Mapa `tipo → permissão` em `/relatorios/agendar` + filtrar opções na UI | P |
| **051** | **DECIDIR D3**: autorização R03 autenticada (conta de supervisor + registro quem/quando) | M |
| **070** | Neutralizar `= + - @` iniciais no CSV (prefixo `'`); testes de fórmula | P |
| **080** | Fonte única de auditoria: suprimir o automático p/ entidades com evento manual (ou vice-versa); teste de contagem = 1/operação | M |
| **061** | CA e tempo máximo na ficha p/ devolução/troca (resolver pelo dicionário de certificados) | P |
| **084** | Engine devolve **422** p/ frame inválido (não conta no breaker); controller valida base64/tamanho (hoje só o cadastro limita 4MB); breaker conta só falha de transporte real | P/M |
| **086** | Predicado explícito `EmpresaId` na API v1/serviços (hoje só RLS+filtro EF); RLS fail-closed com flag de bypass separada (só AdminRC/jobs/seed) | M |
| **082** | Revogar tokens anteriores ao emitir; consumo atômico condicional (`UsadoEmUtc IS NULL`) na mesma transação do reset; não reativar no reset | M |
| **090** | CNPJ alfanumérico: novo formato + DV (Receita, desde jul/2026), mantendo o numérico; revisar `MaxLength`/unicidade | M |

## P2 — endurecimento (operar bem sem susto)

| Bug | Correção | Esforço |
|---|---|---|
| **054** | Logins dedicados `webepi_migracao`/`webepi_app` (script existe, ninguém chama); tirar `sa` do runtime; TLS SQL validado; etapa no deploy | M (operacional) |
| **058** | Webhook: bloquear loopback/privadas/link-local/metadata (resolver DNS na entrega), desligar/revalidar redirects; timestamp/nonce na assinatura HMAC | M |
| **059** | `ILogger` no job diário (+ `ChangeTracker.Clear()` entre empresas p/ não contaminar em cascata) e no envio de e-mail; não reportar sucesso sem envio | P |
| **069** | Timeout de applock → `OperacaoResultado.Falha` (como `AjustarAsync`); locks ordenados (retirada e troca); converter `DbUpdate*`/1205 em erro de negócio | M |
| **071** | Aplicar `alerta.Produtos` no alerta de tempo de uso | P |
| **072** | ZIP de lote em streaming p/ storage (sem `ToArray()` em RAM) + processamento em lotes | M |
| **073** | Fixar `ConsentimentoVersao = VersaoConsentimentoAtual` no servidor (ignorar o do cliente) | P |
| **074** | `IHostEnvironment.EnvironmentName` no DI (hoje lê `cfg["ASPNETCORE_ENVIRONMENT"]`) | P |
| **081** | Recálculo transacional (delete+insert na mesma tx) + applock por empresa | P/M |
| **053** | Unicidade p/ saldo sem CA (chave alternativa/coluna computada) e/ou `EntrarAsync` enxergar saldo pendente; tratar duplicata com CA como erro de negócio (com BUG-092.8) | M |
| **085** | Bloquear `/internal/*` no Caddyfile público (`respond 404`); o ask interno segue via rede Docker | P |
| **087** | Desafio facial: prazo desde `ConcluidaEmUtc` + criar por POST (não no GET); tentativas por funcionário/ponto excluindo falhas de infra; conter `AccessFailedAsync` do supervisor (amplia BUG-077) | M |
| **088** | Alerta de estoque baixo: enfileirar Hangfire + dedup por (alerta, produto/armazém, janela) em vez de SMTP síncrono na retirada | M |
| **089** | Vídeo via `AbrirLeituraAsync` (stream) com range processing (hoje 110MB em memória/req) | P |
| **091** | Backup: garantir pasta do `.bak`, não esconder erro do tar (sem `2>/dev/null` cego); hardening SSH só desliga senha com chave autorizada presente | P |

## P3 — higiene (fácil, junto com o que tocar)

| Bug | Correção | Esforço |
|---|---|---|
| **062** | `EntrarAsync`: validar `quantidade>0`, `EmpresaId` sempre do tenant (sem fallback tracker/`Guid.Empty`); `default:` no switch de confirmação; `RowVersion` em Devolucao/Troca; separador final em `Caminho()` do storage | P |
| **063** | Decidir por item: `Armazem.Ativo` funcional ou remover; alerta `ErroRetirada` com fonte real (gravar retirada falhada) ou remover; unificar `EstoqueMinimo` (saldo×produto) | P/M |
| **075** | Teto/clamp de `page` na API v1 (+ offset em `long`) | P |
| **076** | Proteger key-ring DP (certificado) e separar/cifrar o artefato no backup; `.bak` com `ENCRYPTION`; offsite cifrado obrigatório quando configurado | M (operacional) |
| **077** | (absorvido pelo BUG-087) | — |
| **078** | `OriginalValue?.Equals`; tornar `TrocarSenha` GET assíncrono; limpar avisos CS/QuestPDF | P |
| **092** | Parse pt-BR/rejeitar inválido ("1,5"→15; retirada defaultando 1); pareamento normalizado (sem `-`/espaço) + mais entropia; código da ficha 64 bits reais ou doc=60; rótulos R06/R09 no plano; scheduler no-op com `ServerEnabled=false`; msg de lockout uniforme; reauth em `Desativar2FA`; unificar GHCR owner + documentar rollback sem reverter migrations | P (vários) |

## Ordem de execução sugerida (ondas)

1. **Onda 1 (P0 rápido):** 067, 065, 066, 079, 050, 057, 070, 061 — correções pequenas, alto impacto, já com teste do entorno.
2. **Onda 2 (P0/P1 estrutural):** 048 (+decisão D5), 049+060, 055 (D1), 064, 052, 084, 086, 082, 090.
3. **Onda 3 (P1/P2):** 051 (D3), 068, 080, 054, 058, 059, 069, 074, 081, 053, 085, 087, 088, 089, 071/072/073, 091.
4. **Onda 4 (P3):** 062, 063, 075, 076, 078, 092 — junto do que cada onda tocar.

## Testes a adicionar (fecha a causa-raiz do §3.4)

- **PDF/ficha:** conteúdo (devolução presente, CA de troca/devolução, QR com URL) — não só `MediaBox`.
- **Exportações:** período×`Take` (volume sintético), truncamento sinalizado, paridade tela×arquivo.
- **Setor:** A3 estendido p/ os 3 `Detalhes` de transações.
- **Estoque:** 2 CAs do mesmo produto/tamanho; devolução após troca; saldo sem CA duplicado na mesma tx; troca com locks cruzados; timeout → erro de negócio.
- **Biometria/boot:** sonda comportamental (inscrever A → verificar B falha); entrada inválida não abre o breaker; tentativas por funcionário.
- **Tokens/CNPJ:** concorrência/reuso/revogação de token; reset não reativa; CNPJ numérico + alfanumérico.
- **Jobs:** falha de uma empresa não derruba as demais e é logada; recálculo sob concorrência.

— Plano montado em 2026-12-18. **Ondas 1–4 executadas** (D1=sim, D2=bloquear CA vencido, D3=autenticada, D5=sonda anti-stub); reteste de integração/E2E/VPS pendente (sem stack). Plano concluído.
