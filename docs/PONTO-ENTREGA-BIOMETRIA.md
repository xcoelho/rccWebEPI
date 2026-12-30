# Ponto de Entrega Online com confirmação facial

> Estado: implementação concluída em código (Fases 0–3 do plano), com motor facial real
> no container `face-engine` (DeepFace/ONNX: Facenet512 + YuNet + MiniFASNet) e stub
> determinístico apenas em Development/testes (`FaceEngine:UseStub=true` ou
> `FACE_ENGINE_ALLOW_STUB=1`). LGPD/RIPD/DPO e piloto em tablet real permanecem como
> etapas operacionais antes do rollout em produção.

## 1. Visão geral

O fluxo ocorre em duas etapas com estado persistido:

1. **Preparação** (`EntregaPendente`): operador escolhe funcionário/itens, o servidor
   pré-valida com as mesmas regras de `TransacaoService` (R01/R02/R03/R05/R06/R07,
   setor, situação, estoque) e persiste o rascunho com expiração (padrão 15 min).
   Nenhum estoque é movimentado aqui.
2. **Confirmação** (câmera + commit atômico): o tablet captura 3 frames JPEG da câmera
   frontal, envia ao backend, que chama o `face-engine` interno e grava uma linha em
   `VerificacaoFacial` (uma por tentativa, desafio de uso único/60 s, limite padrão de
   5 tentativas). Só após `Aprovada` (score ≥ limiar, vivacidade quando exigida,
   template ativo) — ou fallback autorizado — o `TransacaoService` cria `Retirada`,
   `RetiradaItem`, `ConfirmacaoEntrega` (código `EPI-XXXX-AAAA`), baixa estoque e
   confirma a sessão dentro de uma única transação SQL.

Nenhum frame/imagem é persistido; o único dado biométrico guardado é o template
cifrado (Data Protection, propósito `NewWebEpi.BiometriaTemplate.v1`).

## 2. Rotas e permissões

| Rota | Acesso | Função |
|---|---|---|
| `GET /entrega` | `PontoEntregaDeviceFilter` + `PodeEditar("ponto_entrega")` | Fila de entregas pendentes do posto |
| `GET/POST /entrega/parear` | `[AllowAnonymous]` (código de pareamento) | Pareia o tablet ao posto via cookie `epi_ponto_entrega` |
| `GET/POST /entrega/preparar` | posto + `ponto_entrega` | Seleciona funcionário/itens, pré-valida e cria `EntregaPendente` |
| `GET /entrega/{id}/confirmar` | posto + `ponto_entrega` | Conferência + câmera (cria desafio `VerificacaoFacial` pendente) |
| `POST /entrega/{id}/facial` | posto + `ponto_entrega` + antiforgery + rate limit `facial` | JSON `{ desafioId?, frames[3] }` → `{ aprovado, score, vivacidade, motivo, verificacaoId, expiraEm }` |
| `POST /entrega/{id}/confirmar` | posto + `ponto_entrega` + antiforgery + rate limit `confirmacao` | JSON `{ verificacaoId }` → commit atômico, idempotente em reenvio |
| `POST /entrega/{id}/fallback` | posto + `ponto_entrega` + antiforgery + rate limit `confirmacao` | JSON `{ metodo: "senha"|"supervisor", ... }` → commit com fallback validado (limite `Entrega:MaxTentativasFallback`, padrão 5) |
| `POST /entrega/{id}/cancelar` | posto + `ponto_entrega` + antiforgery | Cancela a sessão pendente |
| `GET /entrega/{id}/comprovante` | posto + `ponto_entrega` | Recibo com dados, método, evidência e código; CSS print |
| `GET /biometria` | `PodeEditar("biometria")` | Admin: lista/detalhe, consentimento, captura/revogação, parâmetros, pontos |
| `POST /biometria/{funcionarioId}/capturar` | `biometria` + antiforgery + rate limit `facial` | JSON `{ consentimentoAceito, consentimentoVersao, frames[3] }` |
| `POST /biometria/{funcionarioId}/revogar` | `biometria` | Apaga template (`TemplateProtegido = ""`) e registra auditoria |
| `POST /biometria/config` | `biometria` | Limiar 83–95, vivacidade, `ExigirConfirmacao`, fallbacks |
| `POST /biometria/pontos/salvar` | `biometria` | Cria/atualiza ponto de entrega (nome + armazém) |
| `POST /biometria/pontos/{id}/codigo` | `biometria` | Gera código temporário (15 min, uso único, exibido uma vez) |
| `POST /biometria/pontos/{id}/revogar` | `biometria` | Inativa posto, apaga token/código e desconecta o tablet |

Permissões novas (backfill na migration para empresas existentes e no `SeedService`):
`ponto_entrega` (Transações — níveis com `retiradas` Editar recebem Ver/Editar) e
`biometria` (Configurações — níveis administrativos com edição em usuários/níveis/regras/empresa).

O cookie do posto é `HttpOnly`, `SameSite=Strict` e `Secure` fora de Development; o
`TokenHash` (SHA-256) fica em `PontosEntrega`. Revogar o ponto invalida o cookie; JSON
retorna `401 { ok:false, erro:"posto_nao_pareado" }` e navegação redireciona para
`/entrega/parear`.

## 3. Configuração

`appsettings.json`:

```json
"FaceEngine": { "UseStub": false, "BaseUrl": "", "ApiKey": "", "TimeoutSeconds": 15 },
"Entrega": { "ExpiracaoMinutos": 15, "MaxTentativasFaciais": 5 }
```

- `FaceEngine:UseStub=true` (apenas Development/testes) → `DevFaceBiometriaService`.
  Em **Production** o stub é bloqueado na inicialização (`InvalidOperationException`).
- Cliente HTTP: `HttpFaceBiometriaService` com timeout configurável (`FaceEngine:TimeoutSeconds`)
  e circuit breaker (`FaceEngine:CircuitBreakerEnabled`, `...FalhasConsecutivas` padrão 5,
  `...AbertoSegundos` padrão 30). Conta só falhas de transporte/5xx — 4xx (regra de negócio)
  não abre o circuito; aberta, falha fechada sem tocar a rede e tenta meia-abertura após a pausa.
- Fora do stub, o web chama `HttpFaceBiometriaService` em `FaceEngine:BaseUrl`
  (`/v1/enroll`, `/v1/verify`) com `X-API-Key`; timeout/falha → `VerificacaoFacial`
  com `Resultado=Erro`, sem bypass silencioso.
- Compose dev/prod define `FaceEngine__UseStub=false`,
  `FaceEngine__BaseUrl=http://face-engine:8000` e `FaceEngine__ApiKey` vindo de
  `FACE_ENGINE_API_KEY` (obrigatório no `.env` de produção). O `face-engine` usa
  `expose: 8000` (sem porta pública), healthcheck `/health` e limites de memória/CPU.
- Flag por empresa: `ConfiguracaoBiometria.ExigirConfirmacao` (default `false`,
  preenchida por migration para empresas existentes e pelo seed).
  - Desligada: `/retiradas/nova`, `/retiradas/registrar` e
    `TransacaoService.RegistrarRetiradaAsync` continuam funcionando como antes.
  - Ligada: essas rotas/serviço recusam com mensagem apontando para o Ponto de Entrega;
    somente `RegistrarRetiradaConfirmadaAsync` (fluxo `/entrega`) grava a retirada.

## 4. Dados e segurança

Migration `AddPontoEntregaBiometria` cria: `FuncionarioBiometrias`, `ConfiguracoesBiometria`,
`PontosEntrega`, `EntregasPendentes`, `EntregaPendenteItens`, `VerificacoesFaciais`,
`ConfirmacoesEntrega` (+ índices únicos: template ativo por funcionário, entrega/retirada/código
únicos em `ConfirmacoesEntrega`, desafio único), e faz backfill da configuração default e
das permissões. Todas estão em `SqlSeguranca.TabelasTenant` (RLS `FILTER`+`BLOCK`) e o
`AuditSaveChangesInterceptor` não inclui `TemplateProtegido`, `TokenHash` nem
`CodigoPareamentoHash` nos snapshots de auditoria.

- `OrigemTransacao.PontoEntrega = 4` nas retiradas confirmadas; vínculo em
  `ConfirmacaoEntrega.RetiradaId`.
- `VerificacaoFacial` guarda apenas score/liveness/motivo/engine/modelVersion/timestamps.
- Fallbacks: senha do dispositivo (`SenhaDispositivo.Verificar`, PBKDF2 em tempo
  constante) e supervisor (usuário web ativo da empresa com `ponto_entrega` Editar +
  senha via `UserManager`/Identity com lockout 5 falhas/15 min + motivo). O supervisor
  autorizador deve ser diferente do operador da entrega; a senha nunca é gravada;
  registra `SupervisorUsuarioId`, `SupervisorNome` e `MotivoFallback`. Cada entrega
  admite até `Entrega:MaxTentativasFallback` (padrão 5) tentativas de fallback além do
  rate limit HTTP `confirmacao` (60/min por host+IP).
- Sessão expirada/cancelada não aceita facial/fallback/confirmar; tentativas e desafios
  vencidos são limpos por `ManutencaoJobs.LimparEntregasExpiradas` (job recorrente a
  cada 15 min e no diário).
- Cabeçalhos: `Permissions-Policy: camera=(self), microphone=(), geolocation=()`,
  CSP com `worker-src 'self'`, `manifest-src 'self'`, `media-src 'self' blob:`; service
  worker cacheia somente CSS/JS/imagem/manifest (nunca HTML autenticado/API).
- Comprovante e `Retiradas/_Detalhes` mostram método, horário, operador, posto, fallback
  e evidência; a listagem/relatório de retiradas tem coluna **Confirmação** (método + código)
  e filtro `comConfirmacao=true|false`, também aplicado às exportações XLSX/CSV (coluna
  `Confirmação`/`Confirmacao`); a ficha tem a nota de recebimento confirmado na observação
  e a coluna configurável **`confirmado_por` ("Confirmado por")** no modelo da tabela
  (método + operador/supervisor; retirada legada/devolução/troca = `-`), editável no
  editor de ficha (`ficha-editor.js`) e renderizada pelo `FichaPdfGenerator`.
- `deploy/face-engine/main.py` expõe `engine`/`modelVersion` no `/health` e nas respostas;
  use `FACE_ENGINE_NAME` e `FACE_ENGINE_MODEL_VERSION` para identificar o modelo homologado.
  Em Production o web consulta `/health` na subida e **recusa iniciar** se engine/modelo
  contiverem `placeholder` (escape consciente: `FaceEngine:PermitirPlaceholderEmProducao=true`).
- O service worker (`/sw.js?v=<app-version>`, escopo `/entrega`) usa stale-while-revalidate e
  cache versionado por deploy; estáticos das páginas usam `asp-append-version` (hash na URL).
  O circuit breaker do cliente facial não conta cancelamento do cliente e libera a sonda de
  meia-abertura em `finally`.
  `FaceEngine__BaseUrl` no compose usa `FACE_ENGINE_URL` (padrão `http://face-engine:8000`).

## 5. LGPD / privacidade (checklist antes do piloto)

- [ ] Revisar termo de consentimento (versão atual `1.0`) e fluxo de revogação/exclusão
      com DPO; texto já informa finalidade exclusiva, template protegido e ausência de
      armazenamento de imagens.
- [ ] Definir política de retenção de templates revogados e histórico de auditoria
      (`Auditoria:RetencaoDias`; default 0 = manter; job diário purga quando > 0).
- [ ] Elaborar/registrar RIPD e base legal (consentimento específico e destacado).
- [ ] Garantir TLS confiável no tablet (câmera exige contexto seguro) e bloqueio de tela/MDM.
- [x] Motor facial real no container: DeepFace/ONNX (Facenet512 + YuNet + MiniFASNet)
      em `deploy/face-engine/main.py`, pesos baixados no build (runtime offline).
- [ ] Homologar em ambiente industrial (óculos de proteção/capacete/iluminação),
      calibrar limiar e medir latência/memória na VPS; revisar licenças dos pesos.
- [ ] Piloto em uma empresa: acompanhar taxa de aprovação, falsos negativos, uso de
      fallback e latência; calibrar `LimiarSimilaridade` (inicial 85).

## 6. Operação e troubleshooting

- **Câmera negada/sem HTTPS:** `camera.js` retorna mensagem clara; a fila/confirmação mostra
  aviso quando o acesso não é HTTPS. Em produção o Caddy termina TLS; em dev use HTTPS
  local/certificado confiável para testar no tablet.
- **Sem cadastro / template revogado:** a confirmação mostra bloqueio e oferece fallback
  somente se `PermitirFallbackSenha`/`PermitirFallbackSupervisor` estiverem habilitados;
  sem fallback, orienta pedir cadastro ao administrador (não há bypass).
- **Desafio expirado/usado:** a tela oferece “Tentar novamente”; a retentativa cria novo
  desafio server-side (o campo `desafioId` é opcional).
- **Motor facial fora:** erro amigável, `VerificacaoFacial` `Erro/engine_indisponivel`,
  sem confirmação; verificar container `face-engine`, healthcheck e `FACE_ENGINE_API_KEY`.
- **Tablet desconectado:** gerar novo código no admin e parear de novo; posto revogado
  redireciona para `/entrega/parear`.
- **Estoque esgotou entre preparo e confirmação:** commit retorna falha, sessão permanece
  `AguardandoConfirmacao`, nada é gravado; revisar/cancelar a sessão.

## 7. Testes

```bash
dotnet test tests/NewWebEpi.Tests.Unit -c Release        # 119/119 (inclui biometria/senha/códigos + 7 do circuit breaker)
# com NEWWEBEPI_TEST_CONNSTR apontando para SQL Server:
dotnet test tests/NewWebEpi.Tests.Integration -c Release # 27/27 (RLS novas tabelas, commit atômico/concorrência, sessão expirada, liveness/score, fallback, pareamento, ficha "Confirmado por", cross-tenant)
node tests/e2e/pwa-camera-unit.mjs                        # 28 verificações (câmera HTTPS, getUserMedia, capture, SW só estáticos, sintaxe ficha-editor.js)
node tests/e2e/biometria-admin.mjs                        # 26 verificações (consentimento, cadastro/revogação, config, pontos, pareamento, headers)
node tests/e2e/entrega-online-biometria.mjs               # 49 verificações (stub facial, fallbacks, limite de tentativas, filtro/exportação, posto revogado)
node tests/e2e/fluxos-http.mjs                            # regressão legada com flag desligada (banco limpo)
# Playwright com câmera falsa: cd tests/e2e && npx playwright test entrega-camera-falsa.spec.mjs --project=chromium-1440
dotnet ef migrations has-pending-model-changes --project src/NewWebEpi.Infrastructure --startup-project src/NewWebEpi.Web
```

Regressões adicionais validadas em banco limpo (flag desligada): `ct-complementar.mjs` (34/34),
`bug015-produto-imagem.mjs`, `bug016-sidebar-active.mjs`, `bug017-produtos-thumb.mjs`,
`regressao-varredura.mjs` (39/39) e `regressao-webhooks.mjs` (13/13). Os scripts `ct-*` e
`bug017` foram ajustados para honrar `EPI_BASE_A`/`EPI_BASE_ROOT` e o `bug015` localiza a
Botina por nome (IDs do seed são dinâmicos).

O CI (`.github/workflows/ci.yml`) roda unitários, integração com SQL Server, o script Node de
câmera/SW e, no job `smoke`, sobe `mssql + face-engine + migrate + web` e executa
`smoke.sh`, `fluxos-http.mjs`, `biometria-admin.mjs` e `entrega-online-biometria.mjs` em
banco limpo (nessa ordem).

Stub determinístico (`DevFaceBiometriaService` e, no container, o modo
`FACE_ENGINE_ALLOW_STUB=1` de `deploy/face-engine/main.py`): aprova com score
96/vivacidade verdadeira; frames contendo `DEV_LIVENESS_FAIL` reprovam vivacidade;
`DEV_LOW_SCORE` força score abaixo do limiar; `DEV_ERROR` simula motor indisponível;
`DEV_ENROLL_FAIL` recusa cadastro. Com o motor real (DeepFace), os e2e acima devem
rodar com o stub habilitado; o motor real é validado por smoke dedicado
(`/health` com `"mode":"real"` + enroll/verify com foto real).

## 8. Rollback / desligamento

- Para voltar ao fluxo legado sem remover dados: desmarcar **Exigir confirmação no Ponto
  de Entrega** em `/biometria` (ou `UPDATE ConfiguracoesBiometria SET ExigirConfirmacao=0`).
- A migration é aditiva; rollback de schema (`Down`) remove apenas as novas tabelas
  (perde biometria/sessões/confirmações) — prefira desligar a flag e manter histórico.
