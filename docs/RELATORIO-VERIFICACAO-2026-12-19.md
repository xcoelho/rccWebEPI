# Relatório de verificação completa — NewWebEpi (2026-12-19)

> Roteiro: `docs/VERIFICACAO-COMPUTER-USE.md` · Método: browser (`agent-browser`) + baterias HTTP/Playwright de apoio (§14.1) · **Nenhuma correção de código nesta rodada** (conforme pedido).
> Ambiente: stack dev Docker (`deploy/docker-compose.dev.yml`, MSSQL na **14331** porque já havia um container avulso ocupando `127.0.0.1:14330` — fato previsto no §1.1 do roteiro), `FaceEngine__UseStub=true` via override em scratchpad para as baterias com stub, Mailpit (`--profile test`, :8025). Evidências em `tests/evidence/verificacao-2026-12-19/`.

## 1. Resumo por seção

| Seção | Resultado | Observação curta |
|---|---|---|
| 1 Ambiente | **PASS c/ ressalva** | Stack sobe e `/health/ready` 200 nos 3 hosts; colisão de porta 14330 com container antigo (avulso) exige `MSSQL_HOST_PORT=14331`. O web sobe com `FaceEngine__UseStub=false` do compose (stub só via `appsettings.Development.json`), o que quebra as baterias `biometria-admin`/`entrega-online-biometria` se rodadas “como estão” (ver ACH-02). |
| 2 Massa fictícia | **PASS** | Estrutura, armazéns, 6 funcionários, 6 produtos (incl. inativo), usuários/níveis criados pela UI/HTTP. Ressalva: data de admissão digitada no modal de criação não persistiu (ver ACH-05). |
| 3 Login/conta | **PASS** | 3.1, 3.2, 3.3, 3.4 (lockout 5→bloqueio→reset no banco→volta), 3.5 (inativo genérico), 3.8 (troca de senha errada/correta mantendo sessão), 3.9 (2FA TOTP completo + reauth p/ desativar), 3.10 (AdminRC: slug reservado/duplicado rejeitado, CNPJ inválido rejeitado, criar/ativar/desativar empresa + 403 quando inativa). Não executados: 3.6 (esqueci-senha via Mailpit ponta a ponta — fluxo de redefinição foi exercitado via link dev nas criações de usuário), 3.7 (convite reutilizado), 3.11 (permissão trocada sem relogar — BUG-039 coberto pela integração). |
| 4 Cadastros-base | **PASS** | Setores (vazio rejeitado; excluir com vínculo bloqueado), funções, centros de custo, grupos (vínculo produto), níveis (fail-closed sem setor rejeitado). 4.4/4.5 (treinamento/máquina com arquivo) e 4.6 (CNPJ alfanumérico na tela de empresa) **não exercitados** nesta rodada. 4.7 regras conferidas (retirada obrigatória ON, bloqueio tamanho ON). |
| 5 Funcionários | **PASS c/ achado** | Criação individual (6), filtros, duplicidade de matrícula na importação, abas Acesso/Tamanhos/Bloqueios, inativar Diego. Achado: **validade do CA não persiste** (ACH-01) e **data de admissão do modal não persiste** (ACH-05). 5.4 (403 supervisor fora do escopo) coberto pela bateria `regressao-varredura` (A3). 5.6 (excluir com ficha bloqueado) coberto por `regressao-varredura` (A2) + integração. |
| 6 Produtos/estoque | **PASS c/ achado** | Produtos com tamanhos/CAs/mínimos, imagem 68×68 na lista (via HTTP, ACH-03), legacy inativo fora do preparo, entradas/ajuste/transferência com débito/crédito conferidos nos dois saldos. **Ajuste de saldo aceita valor absoluto qualquer (ex.: 999999)** — por desenho de “ajuste”, mas sem teto/alerta (observação, não bug do §6.5, que é de saída). Saída > saldo no serviço coberta por CT-05 + R06 observado nas retiradas. |
| 7 Operações EPI | **PASS c/ observação** | Retirada Bruno M×2, Ana G, R03 recusando divergente, R01 Diego, produto fora do grupo/inativo recusado, devolução (qtd certa + excesso recusado — **feedback silencioso** no excesso, ACH-04), troca luva M→M registrada. **R05**: a repetição imediata da Ana foi registrada porque o grupo marca “A vencer (30 dias)” — o período do grupo (30d) é o mesmo do produto (30d); o bloqueio R05 “antes do período mínimo” não disparou nesse desenho (observação de regra, não necessarily defeito — ver ACH-06). |
| 8 Importar/Exportar | **PASS** | Modelo XLSX (PK), simulação sem gravar com relatório por linha, gravação, reimportação em modo atualizar sem duplicar matrícula, erros por linha (duplicada/setor inexistente), `.txt` rejeitado, auditoria registra Importar. Exportações: CSV/XLSX abrem (PK/text-csv), filtro por setor preservado pelo link `@qsExport`. **Armadilha de gabarito**: o importador espera cabeçalhos **sem acento** (`Matricula`, `Situacao`…), diferentes do CSV exportado (com acento) — quem montar CSV a partir da exportação leva “Nome e Matrícula obrigatórios” (ACH-07, usabilidade/documentação). |
| 9 Ponto de Entrega/Biometria | **PASS c/ achados de teste** | 9.1.1 bloqueio do legado, 9.1.2 limiar 69/96 não persiste (feedback silencioso), 9.1.3 cadastro c/ consentimento (sem consentimento 400), 9.1.4 revogar/recadastrar, 9.1.5 versão forjada ignorada, 9.2 pareamento com código **completo** (16 hex) + cookie + uso único, 9.3 preparo→facial (stub score 96)→commit atômico (`EPI-XXXX-XXXX`)→comprovante, reconfirmar idempotente, desafio inválido recusado, 9.4.3 `sem_cadastro`, 9.4.4 fallback senha (errada recusa/certa confirma), 9.4.5 fallback supervisor, 9.4.7 cancelar. **Divergência de teste (não de produto)**: as baterias `biometria-admin`/`entrega-online-biometria` capturam o código de pareamento com regex de **12 caracteres** (`[A-Z0-9-]{4,12}`) e esperam formato `XXXX-XXXX` (8 hex), mas o sistema gera **16 hex** (`XXXX-XXXX-XXXX-XXXX`, BUG-092.2) — por isso retornavam 400/`parear` falho (ACH-02). Não executados com motor real: taxa de aprovação legítima/outra pessoa/spoof (9.4.1/9.4.2/13.1) e engine fora (9.5.2) — exigem câmera/rosto real; com stub o verify sempre aprova o dono. |
| 10 Fichas/PDF | **PASS** | Emitir retorna `application/pdf` (%PDF); código público em Fichas Emitidas; verificação pública deslogada confirma “Ficha autêntica” com funcionário/código/hash; leitura (`verif.leitura`) recebe **403 no POST de emitir** (10.6, BUG-057). Não conferidos nesta rodada: editor completo (10.1), lote ZIP/QR (10.5), tamanho A4/Letter (10.2) — cobertos pelos testes de integração `FichaPdfGeneratorTests`. |
| 11 Dashboard/relatórios/logs/API | **PASS** | Dashboard contém operações VERIF; relatórios base 200; `/hangfire` tenant 403; `/api/docs` anônimo→login/autenticado→200; API v1: sem chave 401, com Bearer 200 `items`, `page=2147483647` 200 (clamp), chave de A no host B 401. Exportação agendada (8.3) coberta por `fluxos-http` (XLSX PK). Webhooks cobertos por `regressao-webhooks` (10/10, loopback rejeitado). Alertas/e-mail (11.5) e webhooks com receptor externo (11.6) não exercitados ponta a ponta nesta rodada (bateria de webhooks cobriu SSRF/HMAC/retry de forma isolada). |
| 12 Segurança/operação | **PASS** | Isolamento B (sem VERIF/9001), CSRF sem token →400, `Permissions-Policy: camera=(self)`, CSP com `worker-src/manifest-src 'self'`, `/health/ready` 200. PWA (`pwa-camera-unit` 28/28) e varredura (42) verdes. |

### Baterias automatizadas (§14.1)

| Bateria | Resultado |
|---|---|
| `fluxos-http.mjs` | **PASS** (0 falhas) |
| `ct-complementar.mjs` | **33/34** — 1 FAIL: `CT-08 item elegível p/ devolução` (seed limpo sem item devolvível no ponto onde o CT procura; ver ACH-08) |
| `regressao-varredura.mjs` | **PASS** (42, 0 falhas, 1 SKIP esperado) |
| `regressao-webhooks.mjs` | **PASS** (10/10) |
| `pwa-camera-unit.mjs` | **PASS** (28/28) |
| `bug015-produto-imagem.mjs` | **PASS** (0 falhas) |
| `dotnet test` unitários | **PASS** (190/190) |
| `biometria-admin.mjs` (com stub) | **23/26** — 3 FAILs são do regex/formato do script (ACH-02), produto OK |
| `entrega-online-biometria.mjs` (com stub) | **44/49** — FAILs em cadeia do mesmo regex do código de pareamento (ACH-02), produto OK quando digitado completo |

> Integração (38) **não reexecutada** nesta rodada (exige `NEWWEBEPI_TEST_CONNSTR`); o `bugs.md` registra 38/38 na rodada das Ondas 1–4.

## 2. Achados (sem correção nesta rodada)

Formato sugerido para virar entradas em `bugs.md` a partir de **BUG-093**, se você aprovar a abertura.

### ACH-01 — Validade do CA não persiste (Severidade sugerida: Média)
- **Onde:** Produtos → detalhe → aba Certificados.
- **Passos:** cadastrar certificado preenchendo número e validade (ex.: 31/12/2028) → salvar.
- **Esperado:** validade exibida na lista e gravada (`DataValidade`).
- **Obtido:** toast “Certificado adicionado”, mas a lista mostra `—` e `ProdutoCertificados.DataValidade = NULL` para todos os produtos VERIF (conferido via SQL com `SESSION_CONTEXT`). Afeta a regra de CA vencido (BUG-050): sem validade gravada, a checagem de vencimento perde o sentido para CAs cadastrados pela tela.
- **Evidência:** prints da luva/óculos; consulta SQL da rodada.

### ACH-02 — Baterias de biometria divergem do produto (formato do código + stub) (Severidade sugerida: Baixa — teste)
- **Onde:** `tests/e2e/biometria-admin.mjs` (regex `[A-Z0-9-]{4,12}` e assert `XXXX-XXXX`), `entrega-online-biometria.mjs` (idem), `deploy/docker-compose.dev.yml` (`FaceEngine__UseStub: "false"` fixo).
- **Passos:** rodar as baterias contra a stack dev “como está”.
- **Esperado:** baterias verdes com stub.
- **Obtido:** (a) sobem contra o motor real (compose força stub=false) → `POST /v1/enroll` 422 → `captura_recusada`; (b) mesmo com stub ligado via override, o código é capturado truncado (12 chars) → pareamento 400 → cascata de FAILs. Digitando o código completo de 16 hex (BUG-092.2), pareamento, facial e commit funcionam (provado nesta verificação e nas baterias `biometria-verif`/`entrega-verif` em scratchpad).
- **Evidência:** logs do face-engine (422), saídas das baterias antes/depois do override, `entrega-verif` 12/12.

### ACH-03 — Upload de imagem derruba a sessão do `agent-browser` (ferramenta, não produto) (Severidade: Baixa — processo)
- **Onde:** verificação via browser, submit com `multipart` de imagem de produto.
- **Obtido:** daemon do `agent-browser` cai (erro 10060) repetidamente no submit com upload; o save não persiste **via browser**. O mesmo upload via HTTP (`bug015-produto-imagem` PASS + anexo `VERIF Luva`) funciona e a miniatura 68×68 aparece — ou seja, **o produto está OK**; a limitação é da ferramenta de computer-use neste ambiente. Registrar para não repetir o ciclo em futuras verificações.

### ACH-04 — Feedback silencioso em recusas (Severidade sugerida: Baixa — UX)
- **Onde:** (a) devolução com quantidade maior que a disponível; (b) limiar de similaridade 69/96 em `/biometria`.
- **Obtido:** o servidor recusa corretamente (nada é gravado/devolvido), mas a tela apenas volta ao formulário **sem toast/mensagem explicativa** visível. Recomendado exibir o motivo (como já ocorre em outros fluxos, ex.: R03/R06 com toast).

### ACH-05 — Data de admissão do modal de criação não persiste (Severidade sugerida: Baixa)
- **Onde:** Funcionários → Novo funcionário (spinbuttons Dia/Mês/Ano).
- **Passos:** preencher 15/03/2024 e cadastrar.
- **Obtido:** na edição seguinte, os spinbuttons voltam zerados (admissão vazia). A importação com `DataAdmissao` funciona (provado na Seção 8). Vale conferir se o hidden/composto da data do modal está ligado ao model.

### ACH-06 — R05 (período do grupo) × repetição imediata (Severidade sugerida: Baixa — regra/observação)
- **Onde:** Retirada da Ana (`VERIF Luva`, grupo `VERIF Mãos` período 30d; produto tempo máximo 30d).
- **Obtido:** a 2ª retirada imediata foi **registrada**; o preparo mostra “A vencer (30 dias) · Retirada obrigatória”. Com período do produto = período do grupo, o item já nasce “a vencer” — o bloqueio R05 “antes do período mínimo” não atua nesse desenho. Não é necessariamente defeito (pode ser intenção: grupo manda), mas merece decisão registrada: se a intenção é bloquear repetição dentro do período, o preparo/serviço deveria sinalizar o bloqueio (item desabilitado com rótulo R05, como pede o §7.3).

### ACH-07 — Gabarito de importação ≠ exportação (Severidade sugerida: Baixa — usabilidade/docs)
- **Onde:** Funcionários importação × exportação CSV.
- **Obtido:** a exportação CSV usa cabeçalhos com acento/espaço (`Matrícula`, `E-mail`, `Situação`…); o importador espera chaves **sem acento** (`Matricula`, `Email`, `Situacao`, `DataAdmissao`…). Um CSV montado a partir da exportação falha com “Nome e Matrícula são obrigatórios” em todas as linhas. O modelo XLSX baixado está correto; falta documentar/avisar na tela de importar que o gabarito é o do **modelo**, não o da exportação (ou aceitar os dois conjuntos de cabeçalhos).

### ACH-08 — CT-08 frágil contra seed limpo (Severidade sugerida: Baixa — teste)
- **Onde:** `tests/e2e/ct-complementar.mjs` → `CT-08 item elegível p/ devolução`.
- **Obtido:** com o banco recém-semeado, o CT não encontra item elegível onde procura (33/34). Nas execuções com histórico prévio passava. Sugestão: o CT montar o pré-requisito (retirada antes da devolução) em vez de depender do estado do banco.

### Observações (não são defeitos)
- **Ajuste de saldo** aceita qualquer valor absoluto (999999) — é a semântica de “ajuste”, mas vale considerar teto/alerta para erro de digitação.
- **Login AdminRC retornou 500** durante a verificação porque o container `mssql` havia caído (exit 255 em restart do Docker); religado, voltou a 200. **Ambiente, não produto** — registrado para não virar falso bug.
- **Rate-limit de login (429)** apareceu após baterias sequenciais (comportamento esperado, §1.4.5 do roteiro; bastou aguardar ~70s).

## 3. Veredito (Seção 13)

| Critério | Veredito | Evidência |
|---|---|---|
| C1 Fluxos completos | **PASS** | Saldos antes/depois conferidos (Almoxarifado/Obra), CA correto nas movimentações, retirada/devolução/troca registradas; R03/R01/R06 recusando; ficha com código público. |
| C2 Ponto de Entrega | **PASS c/ ressalva** | Pareamento, facial (stub), fallbacks senha/supervisor, `sem_cadastro`, idempotência — tudo provado via HTTP+UI. **Ressalva**: aprovação legítima/outra pessoa/spoof **com motor real e câmera** (9.4.1/9.4.2/13.1) **não executados** nesta rodada de computer-use (é o gating de homologação facial). |
| C3 Importar/Exportar | **PASS** | Modelo (PK), simulação sem gravar, erros por linha, reimportação sem duplicar, exports CSV/XLSX. Ressalva ACH-07 (gabarito). |
| C4 PDFs | **PASS** | PDF emitido (%PDF), verificação pública, POST negado p/ leitura. Lote/QR e editor cobertos por integração já registrada (não reexecutados). |
| C5 Segurança/isolamento | **PASS** | Login/lockout/2FA, tenant B, CSRF 400, headers, erros genéricos sem vazamento. |
| C6 Dashboard/relatórios | **PASS** | Dashboard com operações VERIF; relatórios 200; API v1 consistente (total=19). |
| C7 Pendências VPS (032/033/044/048/054/076/085/091) | **PENDENTE (esperado)** | Validação é **na VPS** (checklist de deploy). Nada disso é testável na stack dev local. |
| C8 LGPD operacional | **PARCIAL** | Consentimento 1.0 forçado no servidor (v999 ignorado), revogação/recadastro OK. RIPD/políticas/retenção são documentos/processo — fora do escopo executável aqui. |
| C9 Sem regressões | **PASS c/ ressalvas** | Unit 190/190, fluxos-http 0 falhas, varredura 42, webhooks 10/10, PWA 28/28, bug015 PASS. Ressalvas: CT complementar 33/34 (ACH-08) e baterias de biometria com FAIL de **script** (ACH-02). Integração 38 não reexecutada (registrada 38/38 no `bugs.md`). |

**Veredito geral: APTO COM RESSALVAS (C7/C8 pendentes)** — com duas condições objetivas antes de declarar “apto” sem ressalvas:
1. **Homologação facial com motor real** (Seção 13.1: ≥90% aprovação legítima, zero outra-pessoa, spoof foto/tela) — não é defeito encontrado; é cobertura que **faltou** nesta rodada.
2. **Checklist de VPS** (C7) validado no destino + decisões documentadas em RIPD/retenção (C8).

Nenhum FAIL em C1–C6 que bloqueie por si só. Os achados ACH-01 (validade do CA) é o único de produto com impacto funcional direto (CA vencido); os demais são UX/teste/processo.

## 4. Itens não executados (SKIP consciente)

- **9.4.1/9.4.2/9.5.2/13.1** — outra pessoa/spoof/engine fora com **motor real + câmera**: exigem rosto/câmera reais do executor; com stub o verify aprova por desenho. Fica como homologação presencial.
- **9.5.3** — sessão/desafio expirado por tempo (15 min/60 s): não aguardado; o vencimento de desafio inválido foi provado (`desafio_invalido`).
- **3.6** — “esqueci a senha” ponta a ponta via Mailpit (o fluxo de redefinição por link foi exercitado nas criações de `verif.operador`/`verif.leitura`).
- **3.7** — convite reutilizado; **3.11** — permissão sem relogar (BUG-039) — cobertos por integração/baterias existentes.
- **4.4/4.5** — treinamento com arquivo/vídeo e máquina vinculada/exportar; **4.6** — CNPJ alfanumérico na tela.
- **8.2.3** — CSV injection como nome de funcionário (`=1+1`…) — o `CsvCampo` está coberto por unitários (`CsvInjectionTests`) e pela revisão do código; **8.2.4** — parcial (leitura negada no POST de ficha; export de auditoria pela leitura não tentado).
- **10.1/10.2/10.5** — editor de modelo/página, órfão de teste-PDF, lote ZIP/QR — cobertos por `FichaPdfGeneratorTests`/integração.
- **11.5/11.6** — alertas/e-mails ponta a ponta e webhook com receptor externo (bateria webhooks cobriu SSRF/HMAC/retry isoladamente).

## 5. Evidências

- Pasta: `tests/evidence/verificacao-2026-12-19/` (prints numerados por seção + `modelo-funcionarios.xlsx`, `export-funcionarios.{csv,xlsx}` gerados).
- Scripts de apoio desta rodada (scratchpad da sessão): `anexar-imagem-luva.mjs`, `criar-produtos-verif.mjs`, `completar-produtos-verif.mjs`, `estoque-verif4.mjs`, `operacoes-verif2/3.mjs`, `import-debug.mjs`, `import-erros-verif.mjs`, `biometria-verif.mjs`, `entrega-verif.mjs`, `entrega-carla-fallback.mjs`, `secoes-10-12.mjs`.
- Logs citados: `docker logs newwebepi-dev-web-1` (erro 11001 do restart do Docker), `docker logs newwebepi-dev-face-engine-1` (422 do enroll sem stub).

> **Estado ao final:** massa VERIF permanece no banco dev (prefixo `VERIF`), empresa `verif-cliente` criada e **ativa**, usuários `verif.operador`/`verif.leitura` ativos (2FA do operador **desativado** ao final, senha restaurada), exigência de confirmação facial **desligada** (legado liberado), senha do dispositivo da Ana = `verif123`. Nenhum arquivo de código-fonte foi alterado nesta verificação.

## 6. Correções aplicadas e retestes (2026-12-19, rodada 2)

Todos os achados ACH-01..08 foram corrigidos e retestados (registrados como **BUG-093..098** no `bugs.md`):

| ACH→BUG | Correção | Reteste |
|---|---|---|
| ACH-01 → BUG-093 | `AdicionarCertificado` aceita ISO e pt-BR, erro visível se inválida (antes: binding `DateOnly?` descartava pt-BR) | CA `31/12/2028` gravado no banco ✔ |
| ACH-05 → BUG-095 | `TentarData` ISO+pt-BR em `Criar`/`SalvarBasico` de funcionários | admissão `15/03/2024` persistida ✔ |
| ACH-07 → BUG-097 | importação aceita cabeçalhos da exportação (com acento) além dos do modelo | CSV acentuado importou (`VERIF Imp-Acento`) ✔ |
| ACH-04 → BUG-094 | `novalidate` + toast do sistema (R07 na devolução, limiar 70–95 na biometria) via `mostrarToast` | toasts exibidos nos dois forms ✔ |
| ACH-06 → BUG-096 | R05 período mínimo do grupo no `ConstruirValidarAsync` (bloqueia fora da janela; libera “a vencer”/vencido) | teste dedicado PASS; repetição real recusada com mensagem R05 ✔ |
| ACH-02/08 → BUG-098 | regex do código de pareamento (16 hex), assert `sw.js`, `FACE_ENGINE_USE_STUB` no compose, CT-08/fluxos/webhooks autossuficientes (funcionário temporário) | `biometria-admin` 0 falhas; `entrega-online` 0 falhas (49/49); CT 34/34; fluxos 0; webhooks 10/10 ✔ |

**Regressão completa pós-correções:** build 0 erros · unitários **190/190** · integração **39/39** (novo teste do R05) · `fluxos-http` 0 · CT complementar **34/34** · varredura **43/43** · webhooks **10/10** · PWA **28/28** · `biometria-admin` 0 · `entrega-online-biometria` 0.

> Nota de ambiente: a stack dev permaneceu com `FaceEngine__UseStub=true` via `FACE_ENGINE_USE_STUB=true` (novo parâmetro do compose). As baterias de biometria/entrega foram feitas com stub (contrato HTTP), não com motor real/câmera — a homologação facial presencial (§13.1) continua pendente, assim como o checklist de VPS (C7).
