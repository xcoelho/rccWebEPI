#!/usr/bin/env bash
# Backup diário do banco + volume de arquivos — Etapa 13.
# Uso: bash deploy/scripts/backup-db-e-arquivos.sh [destino]
# Cron (02:00 UTC): 0 2 * * *  cd /opt/newwebepi && bash deploy/scripts/backup-db-e-arquivos.sh >> /var/log/newwebepi-backup.log 2>&1
# RPO 24h / RTO 4h. Retenção local: 30 dias. Offsite via rclone crypt (B2/R2) opcional.
set -euo pipefail

COMPOSE_FILE="${COMPOSE_FILE:-deploy/docker-compose.prod.yml}"
DESTINO="${1:-/var/backups/newwebepi}"
DB_NAME="${DB_NAME:-NewWebEpi}"
RETENCAO_DIAS="${RETENCAO_DIAS:-30}"

if [[ ! -f .env ]]; then
  echo "Arquivo .env não encontrado na raiz." >&2
  exit 1
fi
# shellcheck disable=SC1091
set -a; source .env; set +a

TS="$(date -u +%Y%m%dT%H%M%SZ)"
mkdir -p "${DESTINO}"
LOCK="${DESTINO}/.backup.lock"
exec 9>"${LOCK}"
if ! flock -n 9; then
  echo "Outro backup em andamento (lock ${LOCK})." >&2
  exit 1
fi

SA="${MSSQL_SA_PASSWORD:?defina MSSQL_SA_PASSWORD no .env}"
SQLCMD=(docker compose -f "${COMPOSE_FILE}" exec -T mssql /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P "${SA}" -C -b)

BAK_REMOTO="/var/opt/mssql/backup/${DB_NAME}-${TS}.bak"
BAK_LOCAL="${DESTINO}/${DB_NAME}-${TS}.bak"

echo "== Backup ${DB_NAME} ${TS} =="

# BUG-091: garante a pasta do .bak dentro do container (falha com mensagem clara).
docker compose -f "${COMPOSE_FILE}" exec -T mssql mkdir -p /var/opt/mssql/backup

# 1) Backup do banco com CHECKSUM + VERIFYONLY — BUG-076: ENCRYPTION quando BACKUP_ENCRYPTION_CERT/Key configurado.
if [[ -n "${BACKUP_ENCRYPTION_CERT:-}" ]]; then
  "${SQLCMD[@]}" -d master -Q "BACKUP DATABASE [${DB_NAME}] TO DISK = N'${BAK_REMOTO}' WITH INIT, CHECKSUM, COMPRESSION, ENCRYPTION BY CERTIFICATE [${BACKUP_ENCRYPTION_CERT}], NAME = N'NewWebEpi ${TS}';"
else
  "${SQLCMD[@]}" -d master -Q "BACKUP DATABASE [${DB_NAME}] TO DISK = N'${BAK_REMOTO}' WITH INIT, CHECKSUM, COMPRESSION, NAME = N'NewWebEpi ${TS}';"
  echo "AVISO: .bak sem ENCRYPTION (defina BACKUP_ENCRYPTION_CERT para cifrar)." >&2
fi
"${SQLCMD[@]}" -d master -Q "RESTORE VERIFYONLY FROM DISK = N'${BAK_REMOTO}' WITH FILE = 1, CHECKSUM;"

# 2) Traz o .bak para o host e gera SHA-256
docker compose -f "${COMPOSE_FILE}" exec -T mssql cat "${BAK_REMOTO}" > "${BAK_LOCAL}"
sha256sum "${BAK_LOCAL}" > "${BAK_LOCAL}.sha256"
"${SQLCMD[@]}" -d master -Q "DELETE FROM master.dbo.sysbackupdevices WHERE name = N'NewWebEpiTemp';" >/dev/null 2>&1 || true
docker compose -f "${COMPOSE_FILE}" exec -T mssql rm -f "${BAK_REMOTO}" || true

# 3) Volumes em tars SEPARADOS — BUG-076: keys isolado do storage; BUG-091: sem esconder erro.
TAR="${DESTINO}/arquivos-${TS}.tar.gz"
TAR_KEYS="${DESTINO}/keys-${TS}.tar.gz"
if docker run --rm -v newwebepi-prod_storage-data:/src-storage:ro -v "${DESTINO}":/dest \
  alpine:latest tar -czf "/dest/arquivos-${TS}.tar.gz" -C /src-storage . \
  && docker run --rm -v newwebepi-prod_keys-data:/src-keys:ro -v "${DESTINO}":/dest \
  alpine:latest tar -czf "/dest/keys-${TS}.tar.gz" -C /src-keys .; then
  :
elif tar -czf "${TAR}" "storage" && tar -czf "${TAR_KEYS}" "keys"; then
  :
else
  echo "ERRO: falha ao tarregar storage/keys separadamente (nomes dos volumes newwebepi-prod_*)." >&2
  exit 1
fi
[[ -f "${TAR}" ]] && sha256sum "${TAR}" > "${TAR}.sha256"
[[ -f "${TAR_KEYS}" ]] && sha256sum "${TAR_KEYS}" > "${TAR_KEYS}.sha256"

# 4) Offsite via rclone crypt (Backblaze B2 / Cloudflare R2) — BUG-076: obrigatório quando configurado.
if [[ -n "${BACKUP_OFFSITE_REMOTE:-}" ]]; then
  if ! command -v rclone >/dev/null 2>&1; then
    echo "ERRO: BACKUP_OFFSITE_REMOTE definido mas rclone ausente — backup offsite falhou." >&2
    exit 1
  fi
  echo "Enviando offsite cifrado: ${BACKUP_OFFSITE_REMOTE}"
  rclone copy "${BAK_LOCAL}" "${BACKUP_OFFSITE_REMOTE}" --checksum
  [[ -f "${TAR}" ]] && rclone copy "${TAR}" "${BACKUP_OFFSITE_REMOTE}" --checksum
  [[ -f "${TAR_KEYS}" ]] && rclone copy "${TAR_KEYS}" "${BACKUP_OFFSITE_REMOTE}" --checksum
fi

# 5) Retenção: remove backups mais antigos que RETENCAO_DIAS
find "${DESTINO}" -maxdepth 1 -type f -name "${DB_NAME}-*.bak" -mtime "+${RETENCAO_DIAS}" -delete || true
find "${DESTINO}" -maxdepth 1 -type f -name "arquivos-*.tar.gz" -mtime "+${RETENCAO_DIAS}" -delete || true
find "${DESTINO}" -maxdepth 1 -type f -name "*.sha256" -mtime "+${RETENCAO_DIAS}" -delete || true

# 6) Alerta por webhook (opcional)
if [[ -n "${ALERT_WEBHOOK_URL:-}" ]]; then
  curl -fsS -X POST -H 'Content-Type: application/json' \
    -d "{\"text\":\"NewWebEpi backup OK ${TS} (${DB_NAME})\"}" "${ALERT_WEBHOOK_URL}" >/dev/null || true
fi

echo "Backup concluído: ${BAK_LOCAL} (+ ${TAR:-})"
ls -lh "${DESTINO}" | tail -n 20
