# Verificação completa do sistema via Computer Use (IA no navegador)

> **Objetivo:** roteiro executável, passo a passo, para uma IA (computer use / browser) testar o NewWebEpi **como uma pessoa usando**, com **dados 100% fictícios**, cobrindo todas as funcionalidades principais — e concluir, com evidências, se o sistema já pode operar numa VPS com clientes reais.
>
> **Como usar:** entregue este arquivo à IA executora (ex.: sessão com `agent-browser`). Ela deve executar as seções **na ordem**, marcar cada item `[x]`/`[ ]` com evidência (print/log), registrar falhas em `bugs.md` (novo ID) e só declarar “apto para VPS” se **todos os critérios da Seção 12** forem atendidos.
>
> **Nada aqui é inventado:** rotas, telas e fluxos foram conferidos contra `src/NewWebEpi.Web/Controllers`, `Views/` e os testes existentes em `tests/e2e/`. Onde já há automação HTTP/Playwright, o item indica “apoio: script” — a execução via browser continua sendo o método principal (valida UX real).

---

## 1. Pré-condições e ambiente

### 1.1 Stack de teste (dev, isolada)
```bash
# Banco/ambiente dedicado de testes (nunca o banco de um cliente)
MSSQL_HOST_PORT=14331 SEED_ENABLED=true docker compose -f deploy/docker-compose.dev.yml up -d --build
```
- Recurso esperado: `mssql` (Express) + `face-engine` (motor real DeepFace) + `migrate` (one-shot) + `web` + `caddy`.
- **Atenção:** se `127.0.0.1:14330` já estiver ocupado (container local antigo), usar `14331` **ou** parar o container anterior. Não reutilizar banco com dados de cliente real.

### 1.2 URLs e credenciais fictícias do seed (somente dev)
| Host | URL | Usuário | Acesso |
|---|---|---|---|
| Tenant demo A | `http://empresa-a.localhost:5080` | `admin` / `Admin@2026!` | Admin da empresa A |
| Tenant demo A | (mesmo host) | `supervisora` / `Super@2026!` | Supervisor (escopo de setor) |
| Tenant demo B | `http://empresa-b.localhost:5080` | `admin` / `Admin@2026!` | Admin da empresa B (isolamento) |
| AdminRC (plataforma) | `http://localhost:5080/admin` | `admin@adminrc.local` / `AdminRC@2026!` | Plataforma (cria empresas) |

- `*.localhost` é **contexto seguro** no Chrome/Edge/Firefox → webcam funciona em HTTP **no mesmo PC**. No tablet/dispositivo separado, exige **HTTPS** (Seção 9.3).
- Termo de aceite: nenhum dado real de funcionário entra no teste. Todos os nomes/CPFs/CNPJs abaixo são fictícios.

### 1.3 Ferramenta de execução (computer use)
- Abrir o navegador, navegar, clicar/preencher por acessibilidade (`snapshot` → refs), capturando **print de cada tela-chave** e **texto visível** dos resultados.
- **Browser de teste:** preferir contexto anônimo/limpo por sessão (Admin / Supervisor / Tablet / Empresa B separados). Não misturar cookies entre perfis.
- **Capturas de evidência:** salvar em `tests/evidence/verificacao-<data>/` com nome `NN-<secao>-<item>.png` (ver Seção 11).

### 1.4 Regras de execução para a IA
1. **Uma ação por vez**, com snapshot após cada navegação/submissão. Nunca assumir sucesso sem ler a tela/toast/redirect.
2. **Dados fictícios marcados:** todo registro criado leva prefixo `VERIF ` (ex.: funcionário `VERIF João Teste`, produto `VERIF Luva Nitrílica`, armazém `VERIF Obra X`). Isso permite limpeza e prova de que é teste.
3. **IDs dinâmicos:** nunca presumir GUIDs/matrículas fixas além do seed conhecido (João `1001`, Carlos `1003`, armazém “Portaria Central”). Localizar por nome/matrícula na tela.
4. **Lockout:** 5 senhas erradas = bloqueio 15 min. Testes de senha errada **por último** na seção de login, e resetar lockout (banco de teste) antes de reexecutar baterias.
5. **Rate-limit:** baterias HTTP sequenciais podem gerar 429 no login — aguardar ~65 s ou resetar `AccessFailedCount` no banco de teste (procedimento já usado nos CTs).
6. **Falha ≠ fim:** registrar a falha, print, continuar o restante (anotar dependências quebradas). Não corrigir código durante a verificação.
7. **Não usar banco de produção/cliente** em nenhuma etapa.

---

## 2. Massa de dados fictícia a criar (ordem obrigatória)

Criar **nesta ordem** (dependências): estrutura → pessoas → catálogo → estoque → operações. Nomes fictícios, prefixo `VERIF`.

### 2.1 Estrutura da empresa (empresa A)
- [ ] Setor: **VERIF Produção**
- [ ] Setor: **VERIF Manutenção**
- [ ] Função: **VERIF Auxiliar de Obra**
- [ ] Função: **VERIF Encarregado**
- [ ] Centro de custo: **VERIF CC-OBRA-01**
- [ ] Grupo de EPI: **VERIF Mãos** (agrupa luvas)
- [ ] Grupo de EPI: **VERIF Cabeça** (capacetes)

### 2.2 Armazéns
- [ ] **VERIF Almoxarifado Central** (tipo estoque) — entrada principal
- [ ] **VERIF Obra Externa 1** (tipo **Ponto de Entrega**) — destino do fluxo de obra

### 2.3 Funcionários (mínimo 6, além dos do seed João/Carlos)
| Matrícula fictícia | Nome | Setor | Situação inicial |
|---|---|---|---|
| 9001 | VERIF Ana Obra | Produção | Ativo |
| 9002 | VERIF Bruno Obra | Produção | Ativo |
| 9003 | VERIF Carla Obra | Manutenção | Ativo |
| 9004 | VERIF Diego Obra | Manutenção | **Inativo** (testar bloqueios) |
| 9005 | VERIF Elisa Obra | Produção | Ativo (termo de consentimento recusado depois) |
| 9006 | VERIF Fábio Obra | (sem setor) | Ativo |

- [ ] Para cada um: nome, matrícula, função, setor, centro de custo, data de admissão fictícia, CPF fictício válido no formato (dígitos).
- [ ] `VERIF Ana Obra`: definir **tamanho fixo** de luva = `G` e **senha do dispositivo** fictícia para fallback (ex.: `verif123`).
- [ ] `VERIF Bruno Obra`: **bloqueio de tamanho/porduto** configurado na aba de bloqueios (regra R03) para testar divergência.
- [ ] `VERIF Carla Obra`: deixar **sem biometria** (testar fluxo sem cadastro).

### 2.4 Produtos/EPIs (mínimo 5)
| Produto fictício | Grupo | Tamanhos | Certificado (CA) fictício | Estoque mínimo |
|---|---|---|---|---|
| VERIF Luva Nitrílica | Mãos | P, M, G, GG | `VERIF-CA-1001` | 10 |
| VERIF Capacete Branco | Cabeça | Único | `VERIF-CA-1002` | 5 |
| VERIF Óculos Proteção | Cabeça | Único | `VERIF-CA-1003` | 5 |
| VERIF Botina Couro | — | 40, 41, 42 | `VERIF-CA-1004` | 3 |
| VERIF Protetor Auricular | — | — | (sem CA) | 20 |

- [ ] Um produto com **imagem** (upload fictício) e validar miniatura na listagem (68×68px) e no detalhe.
- [ ] Registrar tempo máximo de uso (ex.: Luva = 30 dias) para o relatório Tempo de Uso.
- [ ] Criar um produto **inativo** `VERIF EPI Legado (inativo)` e confirmar que **não** aparece nas telas de retirada/preparo (BUG-050).

### 2.5 Estoque inicial (via Movimentações, Seção 6)
- [ ] Luva G: entrada de **50** no Almoxarifado Central
- [ ] Luva P/M/GG: entradas de 20 cada
- [ ] Capacete: entrada de **30**
- [ ] Botina 41: entrada de **10**
- [ ] Transferência de **20 luvas G** (e 5 capacetes) do Almoxarifado → **VERIF Obra Externa 1** (prepara o Ponto de Entrega)

### 2.6 Usuários do sistema
- [ ] `verif.operador` (permissão `ponto_entrega` Editar) — operador do tablet
- [ ] `verif.leitura` (somente leitura nos relatórios) — testar negação de escrita
- Um com **2FA obrigatório** (admin) e um sem 2FA.

### 2.7 Treinamentos e máquinas (suporte)
- [ ] Treinamento `VERIF Uso de Luva` (com arquivo/vídeo fictício pequeno, se o upload aceitar)
- [ ] Máquina `VERIF Betoneira 01` vinculada a um treinamento (para logs operacionais)

---

## 3. Login, conta e segurança de acesso

> Apoio existente: `tests/e2e/etapa-01.spec.mjs` (CT-01), `ct-complementar.mjs`. Executar **via browser** mesmo assim.

- [ ] **3.1 Login válido (tenant A)** `admin` → dashboard, sem erro, cookie de sessão presente.
- [ ] **3.2 Tenant B** `admin` no host B → dashboard **sem** dados da A (sem João/1001, sem Capacete do seed A).
- [ ] **3.3 Host desconhecido** (`empresa-x.localhost:5080`) → 404, **sem** vazar nome/marca da empresa A.
- [ ] **3.4 Senha errada** → erro inline genérico (sem revelar se usuário existe). Repetir até lockout: 6ª tentativa válida **bloqueada** por ~15 min; depois resetar no banco de teste e confirmar que volta a logar.
- [ ] **3.5 Usuário inativo** (desativar `verif.leitura`) → login recusado com mensagem genérica (não “usuário inativo” antes da senha — BUG-047).
- [ ] **3.6 Esqueci a senha** → fluxo solicita e-mail fictício; com Mailpit (`profile test`, porta 8025) ou captura do link em dev, concluir redefinição; confirmar login com a nova senha e **conta inativa continua inativa** após reset (BUG-082).
- [ ] **3.7 Convite de usuário** (criar usuário com “Enviar convite”) → link gerado/consumido uma vez; reutilizar link usado → recusado.
- [ ] **3.8 Trocar senha** (`/conta/trocar-senha`) com senha atual errada → recusado; correta → troca e mantém sessão.
- [ ] **3.9 2FA**: usuário com 2FA obrigatório faz login → desafio `/entrar/2fa`; desativar 2FA exige **reautenticação com senha atual** (BUG-092).
- [ ] **3.10 AdminRC** (`/admin`): login plataforma → criar empresa fictícia `verif-cliente` (slug válido 3–40, rejeitar `admin`/`www` e slug de 1–2 chars — BUG-043) → alternar ativa/inativa → **não** logar como tenant nela (sem shell vazando).
- [ ] **3.11 Sessões**: logout encerra; rota protegida após logout → redirect `/entrar?returnUrl=...`. Permissão alterada no banco vale **sem relogar** (BUG-039) — testar trocando o nível de um usuário logado e recarregando uma tela antes negada.

---

## 4. Cadastros-base (organização e catálogo)

> Para cada item: criar → listar → editar → validar duplicidade/vazio → (quando houver) excluir/inativar com bloqueio honesto.

- [ ] **4.1 Setores** (`/setores`): criar os 2 fictícios; nome vazio rejeitado; renomear; **não** excluir setor com funcionários (ou bloquear com mensagem).
- [ ] **4.2 Funções** (`/funcoes`) e **Centros de custo** (`/centros-custo`): criar/editar/nome vazio rejeitado.
- [ ] **4.3 Grupos de EPI** (`/grupos` + detalhe): criar `VERIF Mãos`/`VERIF Cabeça`, vincular produtos, nome vazio rejeitado; exportar grupos (1 caso na Seção 8).
- [ ] **4.4 Treinamentos** (`/treinamentos` + detalhe): criar, anexar arquivo fictício, abrir detalhe/vídeo (range) sem travar; tamanho exibido em MB formatado (BUG-028).
- [ ] **4.5 Máquinas** (`/maquinas` + detalhe): criar `VERIF Betoneira 01`, vincular treinamento; exportar (Seção 8).
- [ ] **4.6 Empresa** (`/empresa`): editar dados fictícios; CNPJ numérico válido aceito; CNPJ **alfanumérico** válido (formato RFB novo) aceito e inválido rejeitado (BUG-090).
- [ ] **4.7 Regras de negócio** (`/regras-negocio`): ligar/desligar *Retirada obrigatória*, bloqueio por tamanho (R03 global), etc.; salvar e reconferir na tela; guardar valores para a Seção 6.
- [ ] **4.8 Níveis de acesso** (`/niveis-acesso`): criar nível “VERIF Operador” (só `ponto_entrega` Editar + ver estoque) e “VERIF Leitura”; nível **sem setores** com “Todos os setores = não” deve ser **rejeitado** (fail-closed, BUG-020).

---

## 5. Funcionários — ciclo completo

- [ ] **5.1 Criação individual** dos 6 fictícios (Seção 2.3) via tela; busca por nome/matrícula; filtros por setor/situação.
- [ ] **5.2 Matrícula duplicada** rejeitada; CPF inválido rejeitado; campos obrigatórios sinalizados.
- [ ] **5.3 Edição completa** (`/funcionarios/editar/{id}`): dados básicos, aba **Acesso** (senha do dispositivo de Ana), aba **Tamanhos** (tamanho fixo luva G de Ana), aba **Bloqueios** (Bruno bloqueado p/ determinado produto/tamanho ≤ 10 itens — 11º rejeitado, BUG-026).
- [ ] **5.4 Drawer/detalhe** na listagem abre sem erro; funcionário fora do escopo de setor do supervisor → **403** (usar `supervisora` do seed, escopo Produção, tentando abrir `VERIF Carla` de Manutenção).
- [ ] **5.5 Inativar** Diego → aparece como inativo; tentar retirada para inativo → **bloqueado** (R01).
- [ ] **5.6 Exclusão com histórico:** excluir funcionário **com** ficha emitida deve ser **bloqueado** com mensagem (BUG-023) — a ficha continua acessível/verificável depois.
- [ ] **5.7 Importação** (Seção 8.1) e **Exportação** (Seção 8.2) de funcionários.

---

## 6. Produtos, estoque e movimentações

- [ ] **6.1 Criar produtos** da Seção 2.4 (com tamanhos, CAs com validade fictícia, grupo, estoque mínimo, tempo máximo de uso, imagem em um deles).
- [ ] **6.2 Produto inativo** não aparece em retirada/preparo/troca-novo (BUG-050); CA **vencido** fictício é rejeitado na entrega (validar comportamento esperado/documentado).
- [ ] **6.3 Saldo por armazém:** detalhe do armazém (`/armazens/detalhe/{id}`) mostra saldo por produto/tamanho/CA; **estoque mínimo por saldo** tem precedência sobre o do produto sobre o padrão da empresa (BUG-063).
- [ ] **6.4 Entradas** (`/movimentacoes/nova` → executar): entradas da Seção 2.5; conferir saldo antes/depois.
- [ ] **6.5 Saída maior que o saldo** (999999) → **rejeitada**, saldo não fica negativo (CT-05).
- [ ] **6.6 Ajuste e transferência:** ajustar saldo com motivo; **transferir** 20 luvas G + 5 capacetes Almoxarifado → Obra Externa 1; conferir débito/crédito nos dois saldos e no histórico de movimentações.
- [ ] **6.7 Duplo envio:** submeter a mesma movimentação 2× (F5/reenvio) → saldo movimentado **uma** vez (idempotência quando houver chave; no mínimo sem duplicar saldo).
- [ ] **6.8 Armazém inativo** (`Ativo=false`): não é oferecido em telas de operação (BUG-063).
- [ ] **6.9 Exportar** estoque e movimentações (Seção 8).

---

## 7. Operações de EPI (fluxo web legado, com flag desligada)

> Pré-condição: `ExigirConfirmacao=false` em `/biometria` para a empresa A. Cada operação: **preparar → conferir quantidade/tamanho/CA → registrar → conferir listagem/detalhe/saldo**.

- [ ] **7.1 Retirada obrigatória (R02):** Ana com EPI vencido/expirando → tela marca itens devidos; registrar → retirada na lista, saldo baixa, ficha reflete.
- [ ] **7.2 Retirada normal:** Bruno retira Luva M (tamanho livre dele) ×2 → saldo −2.
- [ ] **7.3 Bloqueio R05 (período):** tentar retirar Luva G de Ana **antes** do período mínimo → recusado com motivo R05; itens bloqueados no preparo aparecem desabilitados com rótulo.
- [ ] **7.4 Bloqueio R03 (tamanho):** Bruno com bloqueio configurado tenta tamanho divergente → recusado; com tamanho liberado/fixo → aceito. Supervisor autorizado (conta+senha ≠ operador) libera quando aplicável (BUG-051).
- [ ] **7.5 Estoque insuficiente (R06):** pedir quantidade maior que o saldo → recusado no preparo.
- [ ] **7.6 Funcionário inativo (R01):** Diego → retirada recusada.
- [ ] **7.7 Produto inativo / CA vencido** → recusado (Seção 6.2).
- [ ] **7.8 Devolução:** devolver 1 luva de Bruno → disponível R07 volta; devolver **mais** que o retirado (999) → recusado (CT-08); devolver item **já trocado** → não elegível (BUG-021); devolver com **dois CAs** do mesmo produto/tamanho credita no CA certo (BUG-049).
- [ ] **7.9 Troca:** trocar Botina 41→42 (ou luva defeito): devolvido credita no CA devolvido, **novo** entra com CA/tamanho corretos; saldo certificado sem linha `NULL` duplicada (BUG-022/053/060); item recebido na troca fica **elegível** a nova devolução/troca; tempo de uso reinicia no item novo (BUG-055); troca para inativo/bloqueado recusada (BUG-035).
- [ ] **7.10 Idempotência e concorrência (mínimo visual):** duplo clique/reenvio na retirada/devolução/troca não duplica (BUG-052); dois navegadores retirando a última unidade ao mesmo tempo → uma vence, outra recebe erro de negócio (não 500 — BUG-069).
- [ ] **7.11 Detalhes por setor:** supervisor de Produção abre detalhe de retirada/devolução/troca de funcionário de Manutenção → **403** (BUG-067); dentro do escopo → 200.
- [ ] **7.12 Filtro “Confirmado por” nas retiradas:** com a Seção 9 ligada depois, conferir coluna/filtro/exportação (Seção 9.6) — aqui, com flag desligada, coluna mostra `-`/legado.

---

## 8. Importar / Exportar (CSV/XLSX) e exportações agendadas

### 8.1 Importação — modelo, simulação, erros e gravação
Para **Funcionários** (`/funcionarios/Importar`, modelo `/funcionarios/Modelo`) e **Produtos** (`/produtos/Importar`, modelo `/produtos/Modelo`), e para um catálogo genérico (ex.: Setores/Grupos via `CatalogoBaseController`):
- [ ] **8.1.1 Baixar o modelo XLSX** e abrir: cabeçalhos/exemplo coerentes com a tela.
- [ ] **8.1.2 Simular (`simular=true`)** arquivo fictício válido (5 funcionários `VERIF Imp-*` / 3 produtos): relatório prévio **sem gravar** (conferir contadores linha a linha).
- [ ] **8.1.3 Gravar** o mesmo arquivo: criados conferidos na listagem; **reimportar** com modo atualizar → atualiza sem duplicar matrícula.
- [ ] **8.1.4 Linhas com erro:** arquivo com (a) matrícula duplicada, (b) CPF inválido, (c) setor inexistente, (d) quantidade `1,5` pt-BR (não pode virar 15 — BUG-092), (e) linha vazia → erros por linha, válidas gravam, inválidas não.
- [ ] **8.1.5 Arquivos inválidos:** sem arquivo, extensão `.txt`, arquivo > 10 MB → mensagens claras, nada gravado.
- [ ] **8.1.6 Auditoria:** `/logs-auditoria` registra Importar/Exportar com contadores (criados/atualizados).

### 8.2 Exportação imediata (CSV e XLSX) — tela × arquivo
Para cada entidade com botão Exportar (funcionários, produtos, estoque, movimentações, retiradas, devoluções, trocas, grupos, máquinas, registros de treinamento, tempo de uso, logs de auditoria, logs operacionais):
- [ ] **8.2.1** Exportar **sem filtro** e **com filtro** (busca/setor/período/produto/ação/origem/máquina): arquivo abre, linhas = tela filtrada (**BUG-025/064** — período filtrado **antes** do teto, arquivo com sufixo de truncamento sinalizado quando aplicável).
- [ ] **8.2.2** XLSX: assinatura `PK`; CSV: Cabeçalho + encoding legível no Excel pt-BR.
- [ ] **8.2.3** **CSV injection:** funcionário/produto fictício com nome iniciando `=1+1`, `+cmd`, `-2+3`, `@SUM(...)` → CSV sai prefixado com `'` (não executa fórmula — BUG-070); XLSX normal.
- [ ] **8.2.4** Usuário **somente leitura** (`verif.leitura`) tentando exportar log de auditoria → negado quando a permissão do tipo não basta (BUG-068).

### 8.3 Exportação agendada (background/Hangfire)
- [ ] **8.3.1** Agendar exportação (`/relatorios/agendar`, ex.: retiradas XLSX) → aparece em `/exportacoes` processando → concluída → **baixar** retornando XLSX válido (assinatura `PK`).
- [ ] **8.3.2** Lote de fichas (ZIP) agendado (Seção 10) não estoura memória — conferir que conclui com ≥ 5 funcionários.

---

## 9. Ponto de Entrega + Biometria facial (tablet)

> Apoio existente: `tests/e2e/biometria-admin.mjs` (26 verificações) e `entrega-online-biometria.mjs` (49) — **com stub**. Via browser, executar o fluxo completo abaixo. Para câmera real no notebook: `http://empresa-a.localhost:5080` (contexto seguro). Para câmera falsa automatizada (apoio): `entrega-camera-falsa.spec.mjs` (Playwright `--use-fake-device-for-media-stream`).

### 9.1 Parâmetros e cadastro facial (admin, `/biometria`)
- [ ] **9.1.1** Ligar **Exigir confirmação** + limiar **85** + vivacidade **true** + fallbacks senha/supervisor **true**; salvar → `/retiradas/nova` e `POST /retiradas/registrar` passam a **redirecionar** para `/entrega` (bloqueio honesto do legado).
- [ ] **9.1.2** Limiar fora de 70–95 (69/96) → rejeitado.
- [ ] **9.1.3** Cadastrar biometria de **Ana** (consentimento `1.0` marcado): 3 capturas da webcam do notebook (rosto real do executor ou foto fictícia exibida à câmera) → qualidade ≥ 60 → “Biometria ativa”. Sem consentimento → 400; com <3 frames → 400.
- [ ] **9.1.4** Revogar Ana → volta a pendente/revogada; **recadastrar** → ativa de novo. Conferir que **nenhuma imagem** é listada/baixável (só template cifrado, sem endpoint de foto).
- [ ] **9.1.5** Versão de consentimento forjada pelo cliente (`v999` via POST manual, se a IA souber) → servidor ignora e grava `1.0` (BUG-073).

### 9.2 Pareamento do posto (tablet simulado no notebook)
- [ ] **9.2.1** Admin cria ponto **VERIF Obra Externa 1** vinculado ao armazém fictício → gera código (expira 15 min, uso único, exibido uma vez).
- [ ] **9.2.2** Em **outro perfil/contexto de navegador** (sem login): `/entrega/parear` → digitar código **como exibido** (`XXXX-XXXX`, com hífen — deve normalizar, BUG-092) → cookie `epi_ponto_entrega` gravado → redirect login.
- [ ] **9.2.3** Código inválido/reutilizado/expirado → recusado. Cada navegador = 1 ponto; cookie vale **180 dias** (conferir presença/atributo na sessão).
- [ ] **9.2.4** Logar como `verif.operador` no “tablet” → `/entrega` mostra fila vazia, sem erro.

### 9.3 Entrega completa face a face (cenário do supervisor em obra)
Pré-condição: transferência da Seção 6.6 feita (Obra Externa 1 com luvas/capacetes).
1. [ ] Operador **prepara** entrega para João/Ana, marca **Luva G ×1** (+ capacete), observação fictícia → sessão `AguardandoConfirmacao` (15 min), **estoque ainda não baixa**.
2. [ ] **Conferência** (`/entrega/{id}/confirmar`): itens/loja/qtde conferem; saldo do ponto de entrega suficiente → câmera abre (permissão concedida).
3. [ ] **Captura facial:** 3 frames → POST `/entrega/{id}/facial` → `aprovado=true`, score exibido, tela de sucesso com %.
4. [ ] **Confirmar** → commit atômico: retirada criada com origem Ponto de Entrega, baixa no armazém do ponto, código `EPI-XXXX-XXXX` exibido.
5. [ ] **Comprovante** (`/entrega/{id}/comprovante`): funcionário, itens, método **Biometria facial**, operador/posto, horário → **imprimir/visualizar** (CSS print) sem erro.
6. [ ] **Reuso de desafio:** repetir o mesmo `desafioId` → **409**. Reenviar confirmar → idempotente (não duplica retirada).
7. [ ] **Estoque esgotou entre preparo e confirmação:** preparar qtd acima do saldo do ponto → erro de negócio, sessão continua, **nada gravado**.

### 9.4 Negativos e fallbacks (obrigatórios)
- [ ] **9.4.1 Outra pessoa:** capturar rosto de **outra** pessoa (ou foto fictícia diferente) → `aprovado=false` (score baixo/motivo), **sem** confirmar.
- [ ] **9.4.2 Spoof:** exibir **foto impressa/tela** do cadastrado à câmera → vivacidade (MiniFASNet) deve reprovar; se aprovar, registrar como achado de homologação (Seção 12.3).
- [ ] **9.4.3 Sem cadastro:** entrega para Carla (sem biometria) → `podeFacial=false`, mensagem “Biometria facial não cadastrada”, facial retorna `motivo=sem_cadastro`.
- [ ] **9.4.4 Fallback senha do dispositivo:** senha errada recusada; correta (`verif123` de Ana) confirma; comprovante mostra “Senha do dispositivo”. Limite de 5 tentativas respeitado.
- [ ] **9.4.5 Fallback supervisor:** supervisor = operador logado → recusado; supervisor válido (`supervisora`/`Super@2026!`, ≠ operador) + senha + motivo → confirma; comprovante mostra autorizador e motivo (BUG-038/051).
- [ ] **9.4.6 Limite facial:** 5 tentativas recusadas seguidas (ex.: outra pessoa) → 6ª bloqueia (429 `limite_tentativas`); falhas de infra (engine fora) **não** consomem tentativa (BUG-084/087).
- [ ] **9.4.7 Cancelar** sessão → sai da fila, estoque intacto.

### 9.5 Posto, sessão e motor (robustez)
- [ ] **9.5.1** Revogar o ponto no admin → tablet perde acesso: navegação → `/entrega/parear`; JSON facial → `401 posto_nao_pareado`; novo código volta a parear.
- [ ] **9.5.2** Desligar o container `face-engine` → facial retorna erro amigável/`Erro engine_indisponivel`, **sem bypass**; religar → volta a funcionar. (Fora do escopo browser: conferir `/health` = `mode: real`.)
- [ ] **9.5.3** Sessão expirada (>15 min)/desafio vencido (60 s) → tela oferece “Tentar novamente” com **novo** desafio; contagem não pune expiração (BUG-087).
- [ ] **9.5.4** Sem HTTPS em dispositivo separado → aviso claro de câmera (não tela branca/quebrada). No notebook via `*.localhost`, deve funcionar.

### 9.6 Evidência no legado
- [ ] Listagem `/retiradas?comConfirmacao=true` mostra a entrega do Ponto (coluna Confirmação + código); `false` exclui; exportações CSV/XLSX respeitam o filtro (coluna `Confirmação`/`Confirmado por`).
- [ ] Ficha do funcionário exibe método/código no histórico confirmado.

---

## 10. Fichas em PDF, lote e verificação pública

> Apoio: `fluxos-http.mjs` §5; `FichaPdfGeneratorTests` (conteúdo/tamanho).

- [ ] **10.1 Editor de modelo** (`/fichas/{id}/editor`): alterar título/cores/fonte/**página A4 e Letter**/margens (0–150)/seções e colunas (produto, tamanho, CA, data, qtd, devolução/troca, tempo máximo, `confirmado_por`), assinantes; salvar → recarregar confere.
- [ ] **10.2 Teste PDF** (`/fichas/{id}/teste-pdf`): retorna `application/pdf` (`%PDF`), **sem** deixar arquivo órfão no storage (BUG-029); tamanho de página = modelo (A4 595×842 / Letter 612×792 pt).
- [ ] **10.3 Emitir individual** para Ana: baixar PDF; abrir e conferir **conteúdo**: nome/matrícula/função/setor, itens com **CA preenchido** também em devoluções/trocas (BUG-061), devoluções **aparecem** (BUG-065), tempo máximo ≠ `-` quando configurado, datas em **America/Sao_Paulo** (não UTC), rodapé/cabeçalho com URL de verificação.
- [ ] **10.4 Fichas Emitidas:** código `EPI-…` (64 bits novos) + download retornam PDF; link **copiado deslogado** → `/fichas/verificar/{codigo}` (página pública) confirma “autêntica” e exibe nome; código **adulterado** → não encontrada; rajada → 429 (`publica` 30/min, BUG-045).
- [ ] **10.5 Lote:** gerar lote para ≥ 3 funcionários (incl. 1 sem movimentações) → ZIP com PDFs; **QR de cada ficha em lote** escaneável/abre URL de verificação válida (BUG-066); funcionário excluído com ficha continua verificável (BUG-023).
- [ ] **10.6 Permissão:** usuário só-leitura (`PodeVer modelos_ficha`) **não** emite/lote (403 — BUG-057); com Editar → emite.
- [ ] **10.7 XSS:** criar tamanho/CA fictício com payload `<img src=x onerror=…>` como nome → selects/listas exibem **texto** (não executa) (BUG-079).

---

## 11. Dashboard, relatórios, logs, API, notificações e webhooks

### 11.1 Dashboard (`/`, KPIs)
- [ ] **11.1.1** KPIs coerentes com as operações da Seção 7/9: retiradas hoje/semana/mês, sucesso × falha, funcionários ativos, produtos/máquinas; gráfico últimos 10 dias soma ≡ retiradas do período.
- [ ] **11.1.2** Top 5 produtos reflete as retiradas fictícias; trocar de tenant (B) zera o dashboard para dados de B.
- [ ] **11.1.3** Supervisor com escopo de setor vê KPIs **restritos** ao escopo (não o total da empresa).

### 11.2 Relatórios
- [ ] **11.2.1** Retiradas / Devoluções / Trocas (relatório + detalhe): filtros (período, funcionário, setor, produto, armazém, status) batem com a listagem; detalhe fora de escopo → 403 (BUG-067).
- [ ] **11.2.2** Registros de treinamento (`/relatorios/registros-treinamento`): filtro por treinamento/setor/funcionário; treinamento fictício aparece após registrar conclusão (se houver fluxo de registro na tela de detalhe).
- [ ] **11.2.3** Tempo de uso (`/relatorios/tempo-uso`): **Recalcular** (exige Editar; só Ver → botão/POST negado — BUG-031); EPI com >6 meses aparece e marca **Vencido** conforme tempo máximo (BUG-034); troca reinicia o relógio (BUG-055); filtro sem resultado → 200 vazio (sem erro).
- [ ] **11.2.4** Exportar cada relatório (CSV/XLSX) conferindo linhas × tela (Seção 8.2).

### 11.3 Logs e auditoria
- [ ] **11.3.1** `/logs-auditoria`: operações das seções anteriores aparecem **uma vez por operação** (sem duplicar — BUG-080), com usuário/empresa/ação; filtro por ação/texto/período funciona e exporta igual à tela (BUG-025).
- [ ] **11.3.2** `/logs-operacionais`: origem/máquina filtram; eventos de motor facial aparecem quando aplicável.
- [ ] **11.3.3** `/hangfire` como tenant → **403**; `/api/docs` anônimo em tenant → redirect login; autenticado com permissão → 200; AdminRC (host raiz) → 200 (BUG-030).

### 11.4 API v1 (leitura, chave Bearer)
- [ ] **11.4.1** Criar chave (`/integracao-api`) → exibida **uma vez** (`epi_…`); revogar → 401.
- [ ] **11.4.2** Com Bearer: `GET /api/v1/funcionarios|produtos|estoque|retiradas|devolucoes|trocas|treinamentos/registros?pageSize=5` → 200 `items` (retiradas com nome do tamanho — BUG-046); sem chave → 401; chave da A no host B → 401.
- [ ] **11.4.3** `page=2147483647` extremo → **não** 500 (clamp — BUG-075); IP fora da lista permitida da chave → 401/403 conforme regra.
- [ ] **11.4.4** Último uso atualiza sem gerar `AuditLog` por chamada (BUG-040).

### 11.5 Notificações, alertas e e-mails
- [ ] **11.5.1** Alertas CRUD (`/notificacoes`): criar alerta **Ativo** marcado nasce ativo; editar desmarcando → inativo (BUG-024); tipos: estoque baixo, tempo máximo de uso (respeita **Produtos Monitorados** — BUG-071), erro de retirada (com fonte real — BUG-063).
- [ ] **11.5.2** Estoque baixo após retirada → **um** alerta/e-mail (deduplicação 6h — BUG-088), sem travar a retirada (enfileirado).
- [ ] **11.5.3** E-mails de convite/reset **só** anunciam sucesso com envio confirmado (Mailpit confere recebimento — BUG-059).

### 11.6 Webhooks
- [ ] **11.6.1** Cadastrar webhook fictício apontando para receptor local controlado (ex.: `httpbin`/serviço local do executor): segredo **não** exibido em claro depois de salvo (`dp:` no banco).
- [ ] **11.6.2** URL interna/loopback/metadata (`169.254.169.254`, `localhost`, IP privado) → **rejeitada** no cadastro e na entrega (anti-SSRF — BUG-058).
- [ ] **11.6.3** Disparar retirada/ficha/estoque baixo → receptor recebe `X-Webhook-Event`, `X-Webhook-Signature` = HMAC-SHA256(segredo, corpo), payload `{evento, dados}`; endpoint 500 → retry (2 tentativas) depois 200 → entregas registradas (apoio: `regressao-webhooks.mjs` 13/13).

---

## 12. Segurança, isolamento e operação (transversais)

- [ ] **12.1 Isolamento multi-tenant:** em todas as listagens/buscas/exports, empresa B nunca vê dados `VERIF` da A e vice-versa; IDs da outra empresa → 404/403 (CT-02). `/internal/caddy/ask` público → 404 externo (enumeração — BUG-085).
- [ ] **12.2 CSRF:** POST real sem token antiforgery (ex.: `/movimentacoes/executar`) → **400** (CT-12).
- [ ] **12.3 Headers:** em `/biometria` e `/entrega`: `Permissions-Policy: camera=(self)`, CSP com `worker-src/manifest-src 'self'` e `media-src 'self' blob:`, `X-Frame-Options` do app (BUG-044/047).
- [ ] **12.4 PWA do ponto:** `/manifest.webmanifest` content-type correto; `/sw.js` só cacheia estáticos (nunca HTML/API autenticada); 390×844 sem overflow horizontal no login (CT-01-03); tema claro/escuro persiste.
- [ ] **12.5 Erros amigáveis:** rota inexistente → 404; ação sem permissão → `/acesso-negado` (403 padrão); **nenhuma** tela com stack trace/`ex.Message` cru.
- [ ] **12.6 Health:** `/health/ready` 200 com Host do tenant; containers `web`/`mssql`/`face-engine` healthy (sem porta pública do engine).
- [ ] **12.7 Auditoria imutável:** tentar apagar/editar `AuditLog` via UI/API → impossível; retenção (job diário) só purga com `Auditoria:RetencaoDias>0` configurado (default manter — BUG-040).

---

## 13. Critérios de aceite — “apto para VPS com clientes reais”

A IA executora deve preencher esta seção com **PASS/FAIL + evidência** por critério. **Regra:** qualquer FAIL em C1–C6 = **NÃO APTO** até correção + reteste.

| # | Critério | Evidência mínima |
|---|---|---|
| C1 | **Fluxos de negócio completos** (Seções 5–7): funcionário/produto/estoque/retirada/devolução/troca/Ficha corretos, saldos consistentes (nunca negativo, CA certo) | prints das operações + saldo antes/depois |
| C2 | **Ponto de Entrega íntegro** (Seção 9): facial aprova o dono, reprova outro pessoa e spoof básico; fallback senha/supervisor auditados; sem bypass com engine fora | prints facial/comprovante/negativos |
| C3 | **Importar/Exportar confiável** (Seção 8): modelo/simulação/erros por linha; exports == tela filtrada; CSV/XLSX abrem | arquivos gerados + diff tela×arquivo |
| C4 | **PDFs corretos** (Seção 10): conteúdo conferido (CA, devolução, vencimento), lote com QR válido, verificação pública | PDFs salvos |
| C5 | **Segurança/isolamento** (Seções 3, 12): login/lockout/2FA, tenant B isolado, CSRF 400, sem vazamento de erro | prints/fluxos negativos |
| C6 | **Dados do Dashboard/relatórios batem** com as operações (Seção 11.1–11.2) | conferência numérica registrada |
| C7 | **Pendências conhecidas de VPS tratadas:** BUG-032/033/044/048/054/076/085/091 (engine real na imagem `FACE_ENGINE_IMAGE`, logins dedicados, seed só AdminRC, Data Protection com certificado + backup cifrado/offsite, Caddy on-demand, hardening com chave SSH) validados **na VPS** | checklist de deploy (`docs/RUNBOOK-DEPLOY.md`) assinado |
| C8 | **LGPD operacional:** consentimento 1.0, revogação apaga template, RIPD/políticas registradas, retenção definida | documentos/processo |
| C9 | **Sem regressões:** baterias existentes verdes na mesma versão (unit 190, integração 38, `fluxos-http`, `ct-complementar` 34, `regressao-varredura` 42, `regressao-webhooks`, `pwa-camera-unit`, `biometria-admin`/`entrega-online-biometria` com stub, `entrega-camera-falsa` com câmera falsa) | logs anexados |

### 13.1 Homologação facial mínima (para C2)
- Taxa de aprovação legítima (dono, com supervisão presente): **≥ 90%** nas tentativas repetidas.
- **Zero** aprovações de outra pessoa (Seção 9.4.1) e, preferencialmente, zero de spoof por foto/tela (9.4.2); se o spoof passar, registrar risco aceito **somente** com supervisor presente + fallback auditável (cenário atual do projeto).
- Latência do verify ≤ 15 s (timeout configurado) e fallback ≤ 10% das entregas no piloto.

---

## 14. Registro de execução e relatório final da IA

Para **cada item** executado, registrar linha:
```
[PASS|FAIL|SKIP] <Seção.Item> — <tela/ação> — <evidência: print/logs/arquivo> — <observação>
```
Ao final, gerar relatório com:
1. **Resumo:** total/verificados, PASS/FAIL/SKIP por seção.
2. **Falhas:** novo item em `bugs.md` (ID sequencial a partir de BUG-093, severidade, passos, esperado × obtido, print). **Não corrigir código** nesta rodada.
3. **Veredito (Seção 13):** `APTO` / `APTO COM RESSALVAS (C7/C8 pendentes)` / `NÃO APTO (C1–C6)`.
4. **Evidências:** pasta `tests/evidence/verificacao-<AAAA-MM-DD>/` (prints, PDFs, XLSX/CSV gerados, logs).

### 14.1 Mapeamento — onde cada seção já tem apoio automatizado
| Seção deste plano | Apoio existente (executar antes/depois do browser) |
|---|---|
| 3 Login/conta | `tests/e2e/etapa-01.spec.mjs`, `ct-complementar.mjs` |
| 4–8 Cadastros/operações/import-export | `fluxos-http.mjs` (retirada→troca→ficha→export XLSX→API), `ct-complementar.mjs` (CT-02…CT-12) |
| 9 Biometria/Ponto | `biometria-admin.mjs`, `entrega-online-biometria.mjs` (stub), `entrega-camera-falsa.spec.mjs` (Playwright, câmera falsa) |
| 10 PDF | `FichaPdfGeneratorTests` (integração), `fluxos-http.mjs` §5 |
| 11.6 Webhooks | `regressao-webhooks.mjs` |
| 12 Segurança/PWA | `pwa-camera-unit.mjs`, `regressao-varredura.mjs`, `bug079-xss-unit.mjs` |
| Transversal | `dotnet test` unitários (190) + integração (38, com `NEWWEBEPI_TEST_CONNSTR`) |

```bash
# Comandos de apoio (stack dev no ar, empresa-a.localhost:5080)
node tests/e2e/fluxos-http.mjs
node tests/e2e/ct-complementar.mjs
node tests/e2e/biometria-admin.mjs            # exige stub (UseStub ou FACE_ENGINE_ALLOW_STUB=1)
node tests/e2e/entrega-online-biometria.mjs   # idem
node tests/e2e/regressao-varredura.mjs
node tests/e2e/regressao-webhooks.mjs
node tests/e2e/pwa-camera-unit.mjs
cd tests/e2e && npx playwright test etapa-01.spec.mjs entrega-camera-falsa.spec.mjs --project=chromium-1440
dotnet test tests/NewWebEpi.Tests.Unit -c Release
```

> **Nota de escopo:** este plano cobre **produto** (o que o usuário final usa na VPS). Procedimentos de Docker/deploy/teste de infraestrutura ficam na documentação técnica (`README.md`, `docs/PONTO-ENTREGA-BIOMETRIA.md`, `docs/RUNBOOK-DEPLOY.md`) — não misturar com os manuais do usuário final.
