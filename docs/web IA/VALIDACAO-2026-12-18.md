# Validação das análises web IA — 2026-12-18

> Método: li as 6 análises (`gpt.txt`, `grok.txt`, `mimo-v2.6-pro.txt`, `minimax-3.1-max.md`,
> `qwen4-max.txt`, `step5.md`) e conferi **cada achado linha a linha contra o código atual**
> (commit `8b45ae8`) e contra o `bugs.md` (BUG-001..047). **Nenhum código foi alterado** — este
> documento só valida, classifica e propõe plano. A análise do Sonnet (`sonnet.txt`, hoje vazia)
> será validada separadamente quando chegar.
>
> Legenda: **REAL** = confirmado no código · **PARCIAL** = procede com ressalva · **NÃO** = não
> se confirma no código atual. Severidade própria (Crítica/Alta/Média/Baixa) e veredito no `bugs.md`.

## 1. Resumo executivo

- **Confirmados reais e relevantes (registrados como BUG-048+ ABERTOS):** 34 IDs (1 Crítico,
  11 Altos, 16 Médios, 6 Baixos), incluindo 1 item de decisão de negócio pendente (política da troca, BUG-055).
- **Regressões verdadeiras:** nenhuma limpa. Há 2 correções anteriores **incompletas** (BUG-020 e
  BUG-032), 1 item marcado CORRIGIDO sem teste dedicado que reaparece (BUG-041/job diário) e
  vários achados que derivam de correções anteriores feitas "no entorno" (BUG-021→elegibilidade
  após troca, BUG-022→CA na ficha, BUG-025→período, BUG-037→idempotência parcial).
- **Achados que os modelos erraram ou exageraram:** ver §4 (não viram bug).
- **Padrão dos erros:** quase tudo é **lacuna de cobertura**, não quebra do que foi corrigido —
  os testes existentes exercitam o caminho feliz/adjacente, não o cenário-limite.

## 2. Tabela de validação por fonte

### GPT (`gpt.txt`)

| # | Achado | Veredito | Evidência (código atual) |
|---|---|---|---|
| G1 | Motor facial aprova qualquer rosto; guarda por nome contornável; deploy reconstrói stub | **REAL · Crítica** (= BUG-048) | `deploy/face-engine/main.py` (`verificar` ignora `template`, score 96, `liveness=True` fixo); `/health` ecoa `FACE_ENGINE_NAME`/`MODEL_VERSION` do env; `BiometriaContratos.IndicaPlaceholder` só procura a substring "placeholder"; `docker-compose.prod.yml` tem `image:` **e** `build:` no mesmo serviço e `deploy-vps.sh` roda `up -d --build face-engine` |
| G2 | Devolução/troca misturam CAs (agrupa sem CA, usa o da retirada mais recente) | **REAL · Alta** (= BUG-049) | `FiltrosHelper.ElegiveisAsync` agrupa por `(ProdutoId,TamanhoId)` e pega o item da retirada mais recente; `QuantidadeRetiradaDisponivelAsync` idem; views `Devolucoes/Nova` e `Trocas/Nova` postam esse único CA |
| G3 | Produto inativo ainda é entregue | **REAL · Alta** (= BUG-050) | `RetiradaPreparoService.PrepararAsync` não filtra `Produto.Ativo`; `ConstruirValidarAsync` nunca checa `Ativo`. (Troca/movimentação filtram na UI, mas o serviço aceita POST forçado.) Manual l.319 diz que inativo "não aparece" |
| G4 | Autorização de supervisor (R03) é texto livre, sem autenticação | **REAL · Média** (= BUG-051) | Views `Retiradas/Nova`/`PontoEntrega/Preparar` têm checkbox + texto "Autorizado por"; `ConstruirValidarAsync` só exige campos preenchidos. **Contrasta** com o fallback do Ponto de Entrega, que autentica de verdade (BUG-038) |
| G5 | Devoluções/trocas sem idempotência | **REAL · Média** (= BUG-052) | `Retirada` tem `ChaveIdempotencia` + `UX_Retiradas_Idempotencia`; `Devolucao`/`Troca` não têm campo nem hidden nas views. (O applock por funcionário evita excesso, não duplicata dentro do saldo) |
| G6 | Validade do CA não validada na entrega ("a confirmar") | **REAL · por decidir** (registrado em BUG-050, decisão de negócio) | `ProdutoCertificado.DataValidade` existe e é exibido/cadastrado, mas nenhum caminho de entrega o consulta |
| G7 | `UX_SaldosEstoque_Chave` filtrado só p/ `CertificadoId IS NOT NULL` | **REAL · Média** (= BUG-053) | Confirmado em `AppDbContext` (índice único com filtro) + `EntrarAsync` não enxerga saldo criado no mesmo `SaveChanges` |
| — | LGPD/backup/implantação "antes da produção" | **Procede** (genérico) | Ver BUG-048 (sonda), BUG-056 (chave DP no backup), BUG-054 (logins dedicados) |

### Grok (`grok.txt`)

| # | Achado | Veredito | Evidência |
|---|---|---|---|
| K1 | Devolução/troca creditam o CA errado | **REAL** = mesmo item de G2/BUG-049 | idem |
| K2 | Troca não reinicia tempo de uso; R02 cobra item antigo | **REAL · Alta** (= BUG-055, com decisão) | `RegistrarTrocaAsync` grava só `Troca`; `RecalcularTempoUsoAsync` e o histórico R02 leem só `Retiradas`. Ver §3.2 |
| K3 | Saldo sem CA duplicável; motor enxerga uma linha | **REAL** = G7/BUG-053 | idem |
| K4 | Só-ver (`PodeVer`) emite ficha e dispara webhook/lote | **REAL · Média** (= BUG-057) | `FichasControllers.Emitir`/`Lote` POST: `!PodeEditar && !PodeVer` nega só quem não tem nenhum dos dois |
| K5 | R01 não limita quantidade/repetição no período | **PARCIAL** (ver §4) | Procede o fato (aceita qualquer qtd>0), mas a UI rotula "Sugerido" e o plano define R01 como "produtos previstos, quantidade e período" sem afirmar teto — divergência spec×código a decidir; não registrado como bug |
| K6 | Webhook SSRF; `ex.Message` vazando na tela | **SSRF REAL · Média** (= BUG-058). **Vazamento NÃO** (ver §4) | `CriarWebhook` valida só esquema; `WebhookService` posta com redirects ligados. Mas `RespostaHttp` **não é exibida em nenhuma view** — fica só no banco |
| K7 | Job diário engole falha por empresa (`catch {}`) | **REAL · Média** (= BUG-059) | `ManutencaoJobs.ExecutarDiario` sem `ILogger`, `catch { }` mudo (ver §3.4) |

### Mimo (`mimo-v2.6-pro.txt`) — escopo parcial assumido pelo modelo

| # | Achado | Veredito | Evidência |
|---|---|---|---|
| M1 | `EntrarAsync`: movimentação com `EmpresaId=Guid.Empty` se qtd<0; fallback `Local.FirstOrDefault()` frágil | **REAL · Baixa** (= BUG-062) | `EstoqueService.cs`: `var empresa = quantidade >= 0 ? saldo.EmpresaId : Guid.Empty;` e fallback via change-tracker. Hoje sem chamador com qtd<0 (latente), mas é código errado |
| M2 | Elegibilidade ignora CA | **REAL** = BUG-049 | idem |
| M3 | `Devolucao`/`Troca` sem `RowVersion` (retirada/entrega têm) | **REAL · Baixa** (= BUG-062) | Confirmado nos modelos de domínio. Impacto prático baixo (há applock por funcionário), mas a inconsistência existe |
| M4a | `RetiradaItem.TotalUnidades` default 1 sem garantia de consistência | **PARCIAL** | Os serviços sempre recalculam (`qtd × UnidadesPorEmbalagem`); risco residual é baixíssimo — não virou bug |
| M4b | `AllowedUserNameCharacters = null!` frágil | **PARCIAL** | É intencional (logins com `:`/`@` internos); não é bug |
| M4c | `LocalFileStorageService.Caminho`: `StartsWith(_root)` sem separador final | **REAL · Baixa** (= BUG-062) | Permite prefixo de diretório irmão (`storage-evil`). Chaves hoje são internas, risco baixo |
| M4d | `SeedService` define bypass e nunca restaura | **PARCIAL** | Correto no seed (escopo de serviço dedicado, roda no boot/migrate); vira risco só se reutilizado em request — não registrado |
| — | "Estado geral sólido; 119 unitários/27 integração" | **Desatualizado** | Hoje são 146 unitários / 32 integração (números da rodada BUG-032..047) |

### Qwen (`qwen4-max.txt`)

| # | Achado | Veredito | Evidência |
|---|---|---|---|
| Q1 | EPI recebido por troca **nunca** pode ser devolvido/trocado (R07 só olha retiradas) | **REAL · Alta** (= BUG-060) | `QuantidadeRetiradaDisponivelAsync` = retiradas − devolvido − trocado-devolvido; o lado novo da troca nunca soma. `ElegiveisAsync` também só agrupa `RetiradaItens`. Reproduz com o seed (Botina 41→42): a 42 não aparece e POST é rejeitado |
| Q2 | Troca não reinicia tempo de uso → R02 bloqueia | **REAL** = K2/BUG-055 | idem |
| Q3 | Ficha: devolução e troca saem 節 com Certificado/TempoMax = "-" | **REAL · Alta** (= BUG-061) | `FichaService.GerarAsync`: devolução grava `Certificado="-"`, `TempoMaxUso="-"` (sem `Include` de `Certificado`); troca idem, apesar de `CertificadoNovoId` existir |
| Q4a | `Produto.Ativo` não impede entrega | **REAL** = G3/BUG-050 | idem |
| Q4b | `Armazem.Ativo` é flag morta (sem ação de editar; troca/movimentação não checam) | **REAL · Baixa** (= BUG-063) | `ArmazensController` só tem Criar/Detalhe/Excluir/Exportar; badge "Ativo/Inativo" é decorativo |
| Q5 | Alerta "Erro de Retirada" nunca dispara em produção | **REAL · Baixa** (= BUG-063) | `NotificacaoService` busca `StatusEntrega==Falha‖Status==Cancelada`; grep confirma que **só o seed** grava esses status. Falhas reais de confirmação não geram `Retirada` |
| Q6a | `EstoqueMinimo` do **saldo** ignorado por alerta/webhook/exportação (tela do armazém prioriza) | **REAL · Baixa** (= BUG-063) | `SaldoEstoque.EstoqueMinimo` existe; a tela (`ArmazensController.Detalhe`) usa `saldo ?? produto ?? padrão`, mas alerta/webhook/exportação usam só `produto ?? padrão`. Hoje ninguém grava o campo (sempre NULL) |
| Q6b | Job diário `catch {}` sem log (BUG-041 não corrigiu este) | **REAL** = K7/BUG-059 | idem |
| Q6c | `EntrarAsync` frágil (Guid.Empty, sem validar qtd>0, fallback Local) | **REAL** = M1/BUG-062 | idem |
| Q6d | `switch (confirmacao.Metodo)` sem `default:` → fail-open teórico | **REAL · Baixa** (= BUG-062) | Confirmado: valor de enum fora do intervalo pularia a verificação (não explorável via HTTP hoje) |
| Q6e | `TotalUnidades` da devolução usa `UnidadesPorEmbalagem` atual (troca congela na retirada) | **PARCIAL** | Verdadeiro no código, mas é divergência cosmética de relatório/ficha (B-3) — não registrado como bug; anotar se um dia importar |
| Q6f | E-mail p/ N destinatários: falha no 2º marca Falha embora 1º tenha ido | **PARCIAL** | Verdadeiro; impacto: registro `Falha` enganoso. Severidade baixa — não registrado |

### MiniMax (`minimax-3.1-max.md`) — auditoria mais completa; números de build/testes conferem

| # | Achado | Veredito | Evidência |
|---|---|---|---|
| C-1 | Barreira de biometria contornável (mesmo de G1) | **REAL · Crítica** = BUG-048 | idem + README afirma que "derruba o boot" (falso p/ o caminho documentado) |
| A-1 | Exportações: filtro de período **depois** do `Take` (7 pontos) → arquivo vazio/truncado silencioso | **REAL · Alta** (= BUG-064) | `ExportacaoDadosService`: `OrderByDescending(...).Take(50000/10000)` e só depois `Where(NoPeriodo)`. Tela filtra em SQL — divergem |
| A-2 | Devoluções somem de **todas** as fichas PDF (cedilha × singular) | **REAL · Alta** (= BUG-065) | `FichaService` grava `Tipo="Devolução"` (cedilha); `FichaPdfGenerator.Inclui` compara `OrdinalIgnoreCase` com `"devolucao"` (sem cedilha) e o fallback exige plural `"devolucoes"` — que nenhum template produz (editor só oferece `devolucao`). Preview mostra, PDF final omite |
| A-3 | QR das fichas em **lote** sem URL (job passa `urlBase=null`) + URL nunca impressa | **REAL · Alta** (= BUG-066) | `ExportacaoDadosService.ExecutarLoteFichasAsync` chama `GerarAsync(..., null, ...)`; `FichaService` então codifica só o código; `FichaPdfGenerator` nunca renderiza `UrlVerificacao` |
| A-4 | Detalhes de retiradas/devoluções/trocas **sem** filtro de setor (vazamento entre setores) | **REAL · Alta** (= BUG-067) | Os 3 `Detalhes` em `TransacoesControllers` só checam `PodeVer` + `EmpresaId`; listas e escritas aplicam `SetorPermitido`. Incompletude do BUG-020 (§3.1) |
| M-1 | `/relatorios/agendar` ignora permissão do tipo (ex.: `logs_auditoria` sem `logs_auditoria`) | **REAL · Média** (= BUG-068) | `RelatoriosController.Agendar` valida só a lista de tipos + `PodeVer("relatorios")`; UI expõe as 11 opções incondicionalmente |
| M-2 | Só-leitura emite ficha/lote/webhook | **REAL** = K4/BUG-057 | idem |
| M-3 | Timeout de lock de estoque → 500 genérico (`Baixar/Entrar` lançam; `Ajustar` converte) | **REAL · Média** (= BUG-069) | `EstoqueMotor.BaixarAsync/EntrarAsync` lançam `InvalidOperationException`; `catch` genérico relança → middleware devolve "Erro interno" |
| M-4 | Troca sem ordenação determinística de locks + sem conversão de exceções → deadlock/500 | **REAL · Média** (= BUG-069) | `RegistrarTrocaAsync` adquire locks na ordem dos itens e o `catch` só faz rollback+throw (transferência ordena e converte) |
| M-5 | CSV injection | **REAL · Média** (= BUG-070) | `CsvCampo` não neutraliza `= + - @` iniciais. XLSX não afetado |
| M-6 | Webhook SSRF (+ sem timestamp/nonce anti-replay) | **REAL** = K6/BUG-058 | idem |
| M-7 | Alerta "Tempo máximo de uso" ignora Produtos Monitorados | **REAL · Média** (= BUG-071) | `NotificacaoService` caso `TempoMaximoUso` não aplica `alerta.Produtos` (o de estoque baixo aplica) |
| M-8 | Job diário sem log | **REAL** = K7/BUG-059 | idem |
| M-9 | Lote de fichas: ZIP em RAM + `ToArray()` + O(N) sequencial | **REAL · Média** (= BUG-072) | `MemoryStream` + `ms.ToArray()`; ~3+8 queries/funcionário. Risco de OOM/timeout em tenants grandes |
| M-10 | Versão de consentimento LGPD aceita do cliente (`"v999"`) | **REAL · Média** (= BUG-073) | `BiometriaController.Capturar` usa `req.ConsentimentoVersao` se vier preenchida; servidor publica uma única versão (`"1.0"`) |
| M-11 | Guardas leem ambientes diferentes (`ASPNETCORE_ENVIRONMENT` × host `DOTNET_ENVIRONMENT`) | **REAL · Média** (= BUG-074) | `DependencyInjection` lê `cfg["ASPNETCORE_ENVIRONMENT"]`; `Program.cs` usa `app.Environment.IsProduction()`. Com `DOTNET_ENVIRONMENT=Production`, o guarda de DI é pulado (hoje mitigado pelo probe de boot, mas perde defesa em profundidade e a proteção nos runs `--migrate`) |
| B-1 | API v1: `page` sem teto → overflow → `Skip(negativo)` → 500 | **REAL · Baixa** (= BUG-075) | `Paginacao` usa `Math.Max(1,page)` sem teto; `(p-1)*ps` transborda `int` |
| B-2 | Chaves Data Protection em claro no volume + backup no mesmo tar sem cifra | **REAL · Baixa** (= BUG-076) | `backup-db-e-arquivos.sh` empacota storage+keys no mesmo `tar.gz`; `rclone crypt` é opcional. Quem lê o backup decifra templates/segredos |
| B-3 | Limite de tentativas faciais é por sessão (re-preparar zera o contador) | **REAL · Baixa** (= BUG-077) | Contador escopado em `EntregaId` (`PontoEntregaController.Facial`) |
| B-4 | Desafio expirado (60s) consome tentativa | **REAL · Baixa** (= BUG-077) | Expiração grava `Recusada`/`desafio_expirado` e conta no limite de 5 |
| B-5 | Fallback consome tentativa antes de validar o método | **REAL · Baixa** (= BUG-077) | `ExecuteUpdateAsync` incrementa antes do `switch` de método |
| B-6 | NRE latente no interceptor (`OriginalValue.Equals` com null) | **REAL · Baixa** (= BUG-078) | `Interceptors.cs:96` — hoje inalcançável, mas é o aviso CS8602 |
| B-7 | Sync-over-async no login (`.Result`) | **REAL · Baixa** (= BUG-078) | `AccountController.TrocarSenha` GET usa `_users.GetUserAsync(User).Result` |

### Step5 (`step5.md`)

| # | Achado | Veredito | Evidência |
|---|---|---|---|
| F-01 | XSS armazenado em `app.js` (nome de tamanho/CA via `innerHTML`; CSP `unsafe-inline`) | **REAL · Alta** (= BUG-079) | `app.js` monta `<option>` com template strings sem escape; dados vêm de `Produtos` (trocas/movimentações/máquinas). `JsonSerializer` escapa `<` no JSON, mas `JSON.parse`+`innerHTML` reativam |
| F-02 | App conecta como `sa` em produção (+ `Encrypt=False`) | **REAL · Alta** (= BUG-054) | `docker-compose.prod.yml` usa `User Id=sa`; o próprio arquivo nota a pendência e referencia `criar-login-aplicacao.sh` (existe, não aplicado por padrão) |
| F-03 | CSV injection | **REAL** = M-5/BUG-070 | idem |
| F-04 | SSRF webhook | **REAL** = M-6/BUG-058 | idem |
| F-05 | Auditoria duplicada (interceptor + manual) | **REAL · Média** (= BUG-080) | Interceptor audita `Retirada`/`Devolucao`/`Troca` (não estão em `Ignorados`) e os controllers registram `Audit.RegistrarAsync("Criar", ...)` na mesma operação → 2 logs |
| F-06 | Recálculo sem transação: delete+insert sem lock → janela vazia/violação de índice único | **REAL · Média** (= BUG-081) | `RecalcularTempoUsoAsync` faz `ExecuteDelete` + `AddRange` + `SaveChanges` sem transação/lock por empresa |
| F-07 | Tokens: não revoga anteriores, consumo não atômico, reset reativa (`Ativo=true`) | **REAL · Média** (= BUG-082) | `TokenService.CriarAsync` só insere; `ValidarAsync` lê sem lock e `MarcarUsadoAsync` vem depois do reset; `AccountController` redefine com `user.Ativo = true` |
| F-08 | Falhas de e-mail/jobs silenciosas; sucesso informado sem enviar | **REAL · Média** (= BUG-059/083) | `EnviarEmailAsync` (config) captura sem log e o chamador diz "enviado"; job diário idem (ver K7) |
| F-09 | `.Result`, avisos CS, QuestPDF obsoleto | **REAL · Baixa** (= BUG-078) | Mesmos pontos de B-6/B-7 + avisos de build já conhecidos |
| — | `/health/ready` público com escrita em disco a cada chamada; `/internal/caddy/ask` consultável | **PARCIAL** | Verdadeiro, mas impacto baixo (endpoint de prontidão; escrita é um `.tmp` pequeno). Não registrado como bug; endurecimento opcional no plano |

## 3. Regressão × incompletude (cruzamento com `bugs.md`)

### 3.1 Correções incompletas (o bug "voltou" por uma porta adjacente)

- **BUG-020 (setor) → BUG-067:** a varredura aplicou o filtro em detalhe de funcionário,
  escritas e fichas, mas **não** nos três `Detalhes` de transações. O teste A3 só exercita
  `/funcionarios/detalhes`, então a lacuna passou.
- **BUG-032 (placeholder) → BUG-048:** a correção barra o stub **pela identidade declarada**
  (`engine`/`modelVersion` contendo "placeholder"). Como o stub lê essas strings do ambiente e o
  compose de produção **exige** preenchê-las, o caminho documentado de deploy neutraliza a
  guarda — e o `deploy-vps.sh` ainda reconstrói o stub local com `--build`. Não é regressão de
  código revertido; é correção nominal.
- **BUG-021 (elegibilidade) → BUG-049/060:** o BUG-021 subtraiu trocas do disponível, mas (a) o
  agrupamento continuou sem CA e (b) o lado novo da troca nunca foi somado. Ou seja: corrigiu-se
  "devolver duas vezes o mesmo item" e criou-se "não conseguir devolver o item trocado".
- **BUG-022 (CA da troca) → BUG-061:** o certificado passou a ser gravado no banco, mas a **ficha**
  continua imprimindo "-" para devolução/troca.
- **BUG-025 (filtros de exportação) → BUG-064:** os filtros passaram a ser aplicados, porém **em
  memória, depois do `Take`** — em volume, o resultado é arquivo vazio/truncado sem aviso.
- **BUG-037 (idempotência) → BUG-052:** idempotência foi entregue só para retiradas; devoluções e
  trocas ficaram de fora (o applock cobre excesso, não duplicata).

### 3.2 Decisão de negócio pendente (não é "bug de código" puro)

- **Troca × tempo de uso/R02 (K2/Q2 → BUG-055):** o plano define R09 como "última retirada +
  PeriodoDias" e R02 lê só retiradas. Resultado: trocar um EPI vencido gera um item novo que
  **nasce vencido** no relatório/alerta e **trava a próxima retirada** via R02. Precisa de decisão:
  ou a troca passa a contar como entrega para vencimento (e a R02 deixa de cobrar o item
  substituído), ou documenta-se explicitamente que "não reinicia" e aceita-se o efeito. Recomendo
  tratar como entrega — é o comportamento que o operador espera.

### 3.3 Não-regressão (achados fora do escopo das correções anteriores)

BUG-048 (sonda comportamental), BUG-050..054, 057..059, 061, 064..082 são **lacunas novas** —
fluxos nunca cobertos por teste, não quebras do que foi corrigido. Resumo rápido marca o resto.

### 3.4 Por que não foram encontrados antes (causa-raiz do processo)

1. **Testes assertam o caminho feliz/adjacente:** o teste A3 só cobre detalhe de funcionário; os
   testes de PDF só conferem `MediaBox` e assinatura PNG; `FichaService` é testado sem devolução/
   troca no período; exportações não têm teste nenhum.
2. **Estimativas de volume escondem o bug:** `Take` antes do filtro só aparece com >10k/50k linhas;
   saldo sem CA só duplica com duas entradas na mesma transação; lote em RAM só estoura em
   milhares de fichas.
3. **Seed mascara:** o seed usa 1 CA por produto (o bug de CA não aparece), grava a única retirada
   Falha/Cancelada (o alerta "funciona" em dev) e não troca item com vencimento próximo.
4. **Correções pontuais sem teste de regressão do entorno:** BUG-020/021/022/025 foram validados
   pelo cenário do relato, sem varrer os irmãos (outros `Detalhes`, lado novo da troca, período).
5. **Análises anteriores foram de comportamento, não de segurança/config:** ninguém exercitou
   `DOTNET_ENVIRONMENT`, nome do engine, `page` gigante ou payload de nome de tamanho.

## 4. Onde os modelos exageraram ou erraram (não viram bug)

- **K6 parcial:** SSRF procede; "vaza `ex.Message` na tela" **não** — `RespostaHttp` não aparece
  em view nenhuma (só no banco).
- **K5 (R01 sem teto):** fato procede, mas a UI diz "Sugerido" e o plano não afirma teto/prazo
  mínimo entre entregas. Tratar como decisão de produto (documentar ou limitar), não bug.
- **M4a/M4b/M4d:** ver tabela Mimo — ou o serviço sempre garante, ou é intencional.
- **Q6e/Q6f:** divergências cosméticas/observabilidade; registradas como anotação, não bug.
- **Step5 `/health/ready`:** endurecimento opcional — não é defeito funcional.
- **GPT §2 "Validade do CA" e "Estoque sem CA" (índice):** o primeiro vira decisão em BUG-050; o
  segundo é o BUG-053 (real).

## 5. Plano de correção (ordem sugerida, sem executar)

> Escopo: só os itens **registrados** no `bugs.md` como BUG-048+. Nível de esforço é estimativa
> relativa (P/M/G), não prazo.

### P0 — antes de biometria em produção
1. **BUG-048** (sonda comportamental do engine no boot + remover `build:`/fixar imagem do
   `face-engine` por digest no compose prod + `deploy-vps.sh` sem `--build` do stub). Esforço M.
   *Decisão:* homologar motor real ou manter biometria desligada.
2. **BUG-067** (setor nos 3 `Detalhes` de transações + estender teste A3). Esforço P.
3. **BUG-065** (normalizar tipo "Devolucao" no `FichaService`/`Inclui` + teste de conteúdo do PDF
   com devolução). Esforço P.
4. **BUG-066** (URL base de configuração no job de lote + imprimir `UrlVerificacao` no PDF). Esforço P/M.
5. **BUG-049 + BUG-060** (agrupar elegibilidade/R07 por `(produto,tamanho,CA)` **e** somar o lado
   novo da troca como disponível; telas mostram CA por item). Esforço M.
6. **BUG-055** (decidir política da troca; se reiniciar: unificar "última entrega" = retiradas ∪
   trocas-novo na R02 e no snapshot). Esforço M.

### P1 — próximo ciclo
7. **BUG-064** (período no SQL antes do `Take`; sinalizar truncamento). Esforço M.
8. **BUG-050** (filtrar `Produto.Ativo` no preparo + rejeitar no servidor; decidir validade do CA). Esforço P.
9. **BUG-052** (chave de idempotência em devolução/troca + hidden + índice único). Esforço M.
10. **BUG-057** (exigir `PodeEditar("modelos_ficha")` em Emitir/Lote). Esforço P.
11. **BUG-068** (mapa `tipo → permissão` em `/relatorios/agendar`). Esforço P.
12. **BUG-051** (autorização R03 autenticada de verdade, espelhando o fallback do Ponto de Entrega). Esforço M.
13. **BUG-070** (neutralizar `= + - @` no CSV). Esforço P.
14. **BUG-079** (montar `<option>` com `textContent` em `app.js`). Esforço P.
15. **BUG-080** (fonte única de auditoria: suprimir auto ou manual por entidade). Esforço M.
16. **BUG-061** (CA/TempoMax na ficha p/ devolução e troca). Esforço P.

### P2 — endurecimento
17. **BUG-054** (logins dedicados `webepi_migracao`/`webepi_app`; TLS SQL). Esforço M (operacional).
18. **BUG-058** (bloquear faixas privadas/link-local/loopback no webhook; revalidar redirects;
    timestamp/nonce na assinatura). Esforço M.
19. **BUG-059/083** (`ILogger` no job diário e no envio de e-mail; não reportar sucesso sem envio). Esforço P.
20. **BUG-069** (timeout de lock → `OperacaoResultado.Falha`; locks da troca ordenados; converter
    `DbUpdate*` em erro de negócio). Esforço M.
21. **BUG-071** (aplicar `alerta.Produtos` no alerta de tempo de uso). Esforço P.
22. **BUG-072** (ZIP em streaming + lotes no job de fichas). Esforço M.
23. **BUG-073** (fixar versão de consentimento no servidor). Esforço P.
24. **BUG-074** (`IHostEnvironment.EnvironmentName` no DI). Esforço P.
25. **BUG-081** (recálculo transacional + applock por empresa). Esforço P/M.
26. **BUG-082** (revogar tokens anteriores; consumo atômico; não reativar no reset). Esforço M.
27. **BUG-053** (índice único p/ saldo sem CA ou chave de unicidade alternativa + `EntrarAsync`
    enxergar saldo pendente). Esforço M.

### P3 — higiene
28. **BUG-062** (limpar `EntrarAsync`, `default:` no switch, `RowVersion` em Devolucao/Troca,
    separador final no `Caminho` do storage). Esforço P.
29. **BUG-063** (`Armazem.Ativo` funcional ou remover; alerta `ErroRetirada` útil ou remover;
    unificar `EstoqueMinimo` do saldo). Esforço P/M.
30. **BUG-075** (teto/clamp de `page` na API v1). Esforço P.
31. **BUG-076** (proteger chaves DP e separar/cifrar no backup). Esforço M (operacional).
32. **BUG-077** (contador facial por funcionário/ponto; não contar expirado/método inválido). Esforço P/M.
33. **BUG-078** (`OriginalValue?.Equals`, remover `.Result`, limpar avisos). Esforço P.

### Testes a adicionar junto (a lição do §3.4)
- PDF: conteúdo (tipos presentes, CA de troca/devolução, QR com URL) — não só `MediaBox`.
- Exportações: período×`Take` (volume sintético), truncamento sinalizado, paridade tela×arquivo.
- Setor: estender A3 para os 3 `Detalhes` de transações.
- Tokens: concorrência/reuso/revogação; consentimento forjado (`v999`).
- Estoque: saldo sem CA duplicado na mesma transação; troca com locks cruzados; timeout→erro de negócio.
- Motor facial: sonda comportamental (inscrever A → verificar B deve falhar) em teste de boot.
- Job diário/e-mail: falha de uma empresa não derruba as demais e é logada.

## 6. Limitações desta validação

- Revisão **estática** contra o código do commit `8b45ae8`; não executei build/testes nem reproduzi
  em runtime (os cenários de volume/concorrência foram validados por leitura + grep).
- Itens marcados "decisão" (BUG-050 validade do CA, BUG-055 troca×relógio, BUG-063 `Armazem.Ativo`/
  alerta inútil, K5/R01) dependem de regra de negócio — o plano assume a leitura mais útil ao
  operador; ajuste antes de codar.
- A análise do **Sonnet** ainda não existe (`sonnet.txt` vazio): quando chegar, repetir este
  procedimento (validar item a item, cruzar com `bugs.md`, registrar só o que for real).

— Validação executada em 2026-12-18 sobre o commit `8b45ae8`. Nenhum arquivo de produto foi alterado.
