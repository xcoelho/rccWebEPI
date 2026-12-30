# NewWebEpi — Gestão de EPI (SaaS multi-tenant)

Sistema web de gestão de EPIs: estoque, retiradas/devoluções/trocas, funcionários,
fichas em PDF (QuestPDF), relatórios, notificações, API somente leitura e área
AdminRC. Stack: .NET 10 (MVC + Razor), EF Core 10 + SQL Server 2022 Express,
Hangfire, Serilog, FluentValidation — sem Blazor/MediatR/CDN.

Plano completo: `plano-execucao-newwebepi.md` · Estado/etapas: `CHECKLIST.md`

## Pré-requisitos

- .NET SDK 10 **ou** Docker + Docker Compose v2
- SQL Server local já rodando em `127.0.0.1:14330` (container `newwebepi-mssql`) para dev sem compose

## Dev rápido (sem Docker)

```powershell
dotnet run --project src/NewWebEpi.Web   # http://empresa-a.localhost:5080
```

Usa `appsettings.Development.json` (banco `127.0.0.1,14330`, `MigrarNoStartup=true`,
seed ligado). **Credenciais apenas de desenvolvimento (seed demo)**: tenant `admin` / `Admin@2026!`;
AdminRC no host raiz `admin@adminrc.local` / `AdminRC@2026!` (ver `SeedService`).
Em produção não há senha fixa: o primeiro AdminRC é criado no seed de bootstrap com
`SEED_ADMINRC_PASSWORD` (ver seção Produção).

## Dev com Docker (Etapa 0)

```bash
cp .env.example .env
# em dev, para carregar os dados de demonstração do seed:
#   ajuste SEED_ENABLED=true no .env (senão o .env.example vem com false)
docker compose -f deploy/docker-compose.dev.yml up -d --build
curl -H "Host: empresa-a.localhost:5080" http://127.0.0.1:5080/health/ready
```

Sobe `mssql` (Express, teto 1800 MB) → `face-engine` (motor real DeepFace/ONNX,
pesos baixados no build) → `migrate` one-shot (`--migrate`, exit 0) → `web`
(não-root, atrás do Caddy). Web exposta em `127.0.0.1:5080` só no dev.

## Testes

```bash
dotnet test tests/NewWebEpi.Tests.Unit              # regras R02/R08/R09/R17/R18 + validators + biometria
NEWWEBEPI_TEST_CONNSTR="Server=127.0.0.1,14330;Database=NewWebEpiTests;User Id=sa;Password=NewWebEpi!Pass2026;TrustServerCertificate=True;Encrypt=False;MultipleActiveResultSets=True" \
  dotnet test tests/NewWebEpi.Tests.Integration     # RLS, cross-tenant, estoque, PDF, entrega online/biometria
bash ops/scripts/smoke.sh                           # smoke HTTP (app rodando em :5080)
node tests/e2e/fluxos-http.mjs                      # fluxos ponta a ponta via HTTP (flag de biometria desligada)
node tests/e2e/biometria-admin.mjs                  # cadastro/revogação/params/pontos/pareamento/cabeçalhos
node tests/e2e/entrega-online-biometria.mjs         # fluxo completo do Ponto de Entrega (stub facial)
node tests/e2e/pwa-camera-unit.mjs                  # câmera.js/sw.js em sandbox Node (HTTPS, getTracks, cache só estáticos)
# Playwright com câmera falsa (requer: cd tests/e2e && npm install && npx playwright install chromium)
#   npx playwright test entrega-camera-falsa.spec.mjs --project=chromium-1440
dotnet ef migrations has-pending-model-changes --project src/NewWebEpi.Infrastructure --startup-project src/NewWebEpi.Web
```

CI (`.github/workflows/ci.yml`): sobe SQL Server para os testes de integração, roda os testes
unitários e o script Node de câmera/service worker, e no job `smoke` sobe o compose dev
(`mssql` + `face-engine` + `migrate` + `web`) executando `smoke.sh`, `fluxos-http.mjs`,
`biometria-admin.mjs` e `entrega-online-biometria.mjs` (nesta ordem, com banco limpo).

## Ponto de Entrega com confirmação facial

Rota `/entrega` (PWA de tablet, sem app nativo) prepara a entrega, confere os itens,
captura 3 frames da câmera frontal e só registra a retirada após verificação facial
1:1 + vivacidade no servidor (ou fallback autorizado). A flag por empresa
`ConfiguracaoBiometria.ExigirConfirmacao` vem **desligada**; quando ligada, o fluxo
legado (`/retiradas/nova`/`/retiradas/registrar` e `TransacaoService.RegistrarRetiradaAsync`)
recusa a operação e aponta para o Ponto de Entrega.

- Admin: **Configurações › Biometria facial** (`/biometria`) — consentimento, captura/revogação
  do template (cifrado via Data Protection `NewWebEpi.BiometriaTemplate.v1`, sem imagens),
  parâmetros (limiar 83–95, vivacidade, fallbacks) e pontos de entrega com código de pareamento.
- Operador: **Transações › Ponto de Entrega** (`/entrega`) — acessa após parear o tablet
  (`/entrega/parear`) e exige permissão `ponto_entrega`.
- Reconhecimento facial: contrato `IFaceBiometriaService`. Em Development/testes
  `FaceEngine:UseStub=true` usa `DevFaceBiometriaService` (determinístico, marcadores
  `DEV_LIVENESS_FAIL`/`DEV_LOW_SCORE`/`DEV_ERROR`). Em produção o stub é bloqueado e o web
  chama o container interno `face-engine` (motor real **DeepFace/ONNX** — Facenet512 +
  YuNet + MiniFASNet — em `deploy/face-engine`, `FaceEngine:BaseUrl` + `FaceEngine:ApiKey`);
  indisponibilidade falha fechada, sem bypass. Na subida em Production o web consulta
  `/health` do engine e **recusa iniciar** se o engine/modelo reportarem `placeholder`
  (escape consciente: `FaceEngine:PermitirPlaceholderEmProducao=true`).
- PWA: manifest/service worker (`wwwroot/manifest.webmanifest`, `wwwroot/sw.js`) cacheiam
  apenas estáticos; câmera exige HTTPS (`Permissions-Policy: camera=(self)`).
- Guia técnico/operacional e LGPD: `docs/PONTO-ENTREGA-BIOMETRIA.md`.
- **Verificação completa via computer use (operar em VPS?): `docs/VERIFICACAO-COMPUTER-USE.md`**
  — roteiro passo a passo para uma IA testar tudo pelo navegador com dados fictícios
  (logins, cadastros, dashboard, estoque, ponto de entrega/biometria, importar/exportar,
  PDFs), com critérios de aceite C1–C9 para declarar “apto para VPS”.

## Produção (VPS Locaweb 8 GB)

```bash
cp .env.example .env   # preencher segredos fortes: MSSQL_SA_PASSWORD, BASE_DOMAIN, CADDY_EMAIL,
                       # FACE_ENGINE_API_KEY, FACE_ENGINE_NAME/MODEL_VERSION (motor homologado), EMAIL_*
# Primeiro deploy (banco vazio): criar apenas o AdminRC
#   SEED_ENABLED=true e SEED_ADMINRC_PASSWORD=... no .env
# Depois do bootstrap, voltar SEED_ENABLED=false.
docker compose -f deploy/docker-compose.prod.yml up -d --build
```

Só o Caddy (80/443) é público e emite TLS on-demand por host (HTTP-01) via
`/internal/caddy/ask`; o certificado wildcard DNS-01 exige imagem Caddy customizada com
plugin DNS (ver `docs/RUNBOOK-DEPLOY.md`). `face-engine` sobe na rede interna sem portas
públicas rodando o motor DeepFace/ONNX (pesos embarcados na imagem via
`FACE_ENGINE_IMAGE`; sem eles o serviço falha fechado — stub só com
`FACE_ENGINE_ALLOW_STUB=1`, proibido em produção sem o escape consciente acima).
Scripts de hardening/backup/rollback: Etapa 13 (`deploy/scripts/`).
