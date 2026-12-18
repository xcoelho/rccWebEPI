# Runbook — Deploy, Rollback, Backup e Monitoramento (VPS Locaweb)

> Ambiente alvo: **Locaweb Servidor VPS 8 GB Linux** (4 vCPU / 200 GB SSD, Ubuntu 24.04), Docker + Compose v2, Caddy com TLS (raiz + `*.dominio`), SQL Server 2022 Express.

## 0. Pré-requisitos

```bash
# na VPS, como usuário admin com sudo
sudo bash deploy/scripts/hardening-vps.sh   # ufw 22/80/443, fail2ban, SSH só chave, Docker
cp .env.example .env                        # preencher segredos (chmod 600 .env)
```

DNS: `sistema.seudominio.com.br` e `*.sistema.seudominio.com.br` → IP da VPS. SMTP (587 STARTTLS ou 465) com SPF/DKIM configurados no provedor.

Variáveis-chave do `.env`: `MSSQL_SA_PASSWORD` (forte), `DB_NAME`, `BASE_DOMAIN`, `CADDY_EMAIL`, `SEED_ENABLED=false`, `SEED_ADMINRC_PASSWORD` (somente no bootstrap), `FACE_ENGINE_API_KEY`, `FACE_ENGINE_NAME`, `FACE_ENGINE_MODEL_VERSION`, `EMAIL_*`, `WEB_IMAGE` (GHCR por SHA), opcionais `WEBEPI_APP_PASSWORD`/`WEBEPI_MIGRACAO_PASSWORD`, `BACKUP_OFFSITE_REMOTE`, `ALERT_WEBHOOK_URL`.

> **Bootstrap do AdminRC (primeiro deploy, banco vazio):** antes de subir, defina `SEED_ENABLED=true`
> e `SEED_ADMINRC_PASSWORD` (senha forte, mínimo 10 com maiúscula/minúscula/número/símbolo).
> Com banco vazio, o seed de Production cria **apenas o AdminRC** (não cria empresas/usuários demo).
> Depois do primeiro login, volte `SEED_ENABLED=false` e remova a senha do `.env`.
> O motor facial em Production deve reportar engine/modelo homologados; o web recusa subir se
> o `/health` do `face-engine` indicar `placeholder` (escape consciente: `FACE_ENGINE_PERMITIR_PLACEHOLDER=true`).

## 1. Logins dedicados do banco (Etapa 13)

```bash
bash deploy/scripts/criar-login-aplicacao.sh
```

Cria `webepi_migracao` (`db_owner`, só migrations) e `webepi_app` (`db_datareader`+`db_datawriter`+`EXECUTE`, sem DDL) e valida `IS_SRVROLEMEMBER`. Depois, aponte `migrate` → `webepi_migracao` e `web` → `webepi_app` no compose/`.env`. O `sa` fica só para manutenção/backup.

## 2. Deploy (primeiro e seguintes)

```bash
bash deploy/scripts/deploy-vps.sh <tag-sha>
# fluxo: backup -> pull GHCR:<sha> -> migrate one-shot -> web -> /health/ready 200 -> caddy (TLS)
```

Verificações pós-deploy:

```bash
curl -sf https://sistema.seudominio.com.br/health/ready
curl -sf https://empresa-a.sistema.seudominio.com.br/entrar
docker compose -f deploy/docker-compose.prod.yml ps   # web/mssql sem portas públicas; só caddy 80/443
```

## 3. Rollback

```bash
bash deploy/scripts/deploy-vps.sh --rollback <tag-anterior>
```

O volume `mssql-data` não é tocado; apenas a imagem do `web` volta. Se a migration da versão nova for irreversível, restaure o backup anterior (passo 4) antes do rollback do app.

## 4. Backup e restore

```bash
# manual
bash deploy/scripts/backup-db-e-arquivos.sh

# cron diário 02:00 UTC (raiz do projeto na VPS, ex.: /opt/newwebepi)
# 0 2 * * *  cd /opt/newwebepi && bash deploy/scripts/backup-db-e-arquivos.sh >> /var/log/newwebepi-backup.log 2>&1
```

- Banco: `BACKUP DATABASE ... WITH CHECKSUM` + `RESTORE VERIFYONLY` (falha = deploy abortado).
- Arquivos: volumes `storage-data` + `keys-data` em `tar.gz`; SHA-256 de ambos; retenção local de 30 dias.
- Offsite (produção): defina `BACKUP_OFFSITE_REMOTE` (ex.: `crypt-b2:newwebepi-backup`) — cópia via `rclone crypt` (Backblaze B2 ou Cloudflare R2). **RPO 24h / RTO 4h.**
- Teto do Express: 10 GB por banco — monitorado; planeje upgrade/arquivamento antes de estourar.

Restore em ambiente limpo (homologação):

```bash
docker compose -f deploy/docker-compose.prod.yml up -d mssql
# copie o .bak para dentro do container e restaure:
docker compose -f deploy/docker-compose.prod.yml exec -T mssql /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P "$MSSQL_SA_PASSWORD" -C -d master \
  -Q "RESTORE DATABASE NewWebEpi FROM DISK = N'/var/opt/mssql/backup/NewWebEpi-<TS>.bak' WITH REPLACE, CHECKSUM;"
# restaure storage/keys do tar.gz nos volumes e suba web+caddy
```

Teste de restore mensal em homologação com base anonimizada/fictícia (nunca produção em claro).

## 5. Monitoramento

```bash
bash deploy/scripts/monitoramento.sh   # cron a cada 5 min
```

Checa `/health/ready` (HTTPS), disco (alerta ≥ 85%), tamanho do banco vs teto Express (10 GB) e validade do TLS (< 15 dias). Alertas via `ALERT_WEBHOOK_URL` (JSON `{"text": ...}`).

## 6. Gate automatizado (CI/local)

```bash
bash ops/scripts/gate.sh etapa-13
```

Build Release → unitários → integração (SQL Server real) → vulneráveis = 0 → smoke HTTP (se stack dev no ar) → Playwright (se instalado). Relatório em `tests/evidence/etapa-13/RELATORIO.md`.

CI (`.github/workflows/ci.yml`): build + testes + vulneráveis (bloqueante) + imagem GHCR por SHA/latest + smoke com SQL Server real.

## 7. Problemas comuns

| Sintoma | Ação |
|---|---|
| `migrate` falha | Ver `docker compose logs migrate`; confira credenciais/senha do `sa` e saúde do `mssql`. |
| `/health/ready` 503 | Banco ou storage indisponível — `docker compose ps` + logs do `web`. |
| TLS não emite | DNS do host apontando para a VPS; portas 80/443 livres; `CADDY_EMAIL` válido. O Caddy emite **on-demand por host** (HTTP-01) após consultar `/internal/caddy/ask` (empresa ativa); ver `docker compose logs caddy`. Certificado wildcard DNS-01 exigiria imagem Caddy customizada com plugin DNS. |
| Login 429 | Rate-limit de login (10/min por tenant+IP) — aguardar a janela. |
| Disco/teto Express | Acionar `monitoramento.sh`; avaliar arquivamento/backup e upgrade do plano. |
