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
seed ligado). Login tenant: `admin` / `Admin@2026!` · AdminRC no host raiz:
`admin@adminrc.local` / `AdminRC@2026!` (ver `SeedService`).

## Dev com Docker (Etapa 0)

```bash
cp .env.example .env
docker compose -f deploy/docker-compose.dev.yml up -d --build
curl -H "Host: empresa-a.localhost:5080" http://127.0.0.1:5080/health/ready
```

Sobe `mssql` (Express, teto 1800 MB) → `migrate` one-shot (`--migrate`, exit 0) →
`web` (não-root, atrás do Caddy). Web exposta em `127.0.0.1:5080` só no dev.

## Testes

```bash
dotnet test tests/NewWebEpi.Tests.Unit              # regras R02/R08/R09/R17/R18 + validators
bash ops/scripts/smoke.sh                           # smoke HTTP (app rodando em :5080)
node tests/e2e/fluxos-http.mjs                      # fluxos ponta a ponta via HTTP
dotnet ef migrations has-pending-model-changes --project src/NewWebEpi.Infrastructure --startup-project src/NewWebEpi.Web
```

## Produção (VPS Locaweb 8 GB)

```bash
cp .env.example .env   # preencher MSSQL_SA_PASSWORD, BASE_DOMAIN, EMAIL_*, SEED_ENABLED=false
docker compose -f deploy/docker-compose.prod.yml up -d --build
```

Só o Caddy (80/443, TLS + wildcard `*.BASE_DOMAIN`) é público. Scripts de
hardening/backup/rollback: Etapa 13 (`deploy/scripts/`).
