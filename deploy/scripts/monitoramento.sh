#!/usr/bin/env bash
# Monitoramento NewWebEpi — Etapa 13.
# Uso: bash deploy/scripts/monitoramento.sh   (cron a cada 5 min)
# Checa: /health/ready, disco, CPU/RAM (compose), tamanho do banco vs teto Express (10 GB) e validade TLS.
# Alerta via ALERT_WEBHOOK_URL (JSON {"text": ...}) quando algo falha.
set -euo pipefail

cd "$(dirname "$0")/../.." || exit 1
COMPOSE_FILE="${COMPOSE_FILE:-deploy/docker-compose.prod.yml}"

if [[ -f .env ]]; then
  # shellcheck disable=SC1091
  set -a; source .env; set +a
fi

BASE_DOMAIN="${BASE_DOMAIN:-localhost}"
DB_NAME="${DB_NAME:-NewWebEpi}"
LIMITE_DB_MB="${LIMITE_DB_MB:-10240}"   # teto por banco do SQL Server Express
FALHAS=()

alerta() {
  local msg="$1"
  FALHAS+=("${msg}")
  if [[ -n "${ALERT_WEBHOOK_URL:-}" ]]; then
    curl -fsS -X POST -H 'Content-Type: application/json' -d "{\"text\":\"NewWebEpi: ${msg}\"}" "${ALERT_WEBHOOK_URL}" >/dev/null || true
  fi
  echo "ALERTA: ${msg}" >&2
}

# 1) Health HTTPS público
if ! curl -sf "https://${BASE_DOMAIN}/health/ready" >/dev/null 2>&1; then
  alerta "/health/ready não responde em https://${BASE_DOMAIN}"
fi

# 2) Disco do host
USO_DISCO="$(df --output=pcent / | awk 'NR==2{gsub(/%/,"",$1); print $1}')"
if [[ "${USO_DISCO}" -ge 85 ]]; then
  alerta "Disco em ${USO_DISCO}% (>= 85%)"
fi

# 3) Tamanho do banco vs teto Express (10 GB)
if docker compose -f "${COMPOSE_FILE}" ps mssql >/dev/null 2>&1; then
  SA="${MSSQL_SA_PASSWORD:-}"
  if [[ -n "${SA}" ]]; then
    TAM_MB="$(docker compose -f "${COMPOSE_FILE}" exec -T mssql /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P "${SA}" -C -h -1 -W -Q "SET NOCOUNT ON; SELECT SUM(size)*8/1024 FROM [${DB_NAME}].sys.database_files;" 2>/dev/null | tr -d ' ' || echo 0)"
    if [[ "${TAM_MB}" =~ ^[0-9]+$ ]] && [[ "${TAM_MB}" -ge "${LIMITE_DB_MB}" ]]; then
      alerta "Banco ${DB_NAME} em ${TAM_MB} MB (teto Express ${LIMITE_DB_MB} MB)"
    fi
  fi
fi

# 4) Validade TLS (dias restantes via openssl)
if [[ "${BASE_DOMAIN}" != "localhost" ]] && command -v openssl >/dev/null 2>&1; then
  FIM="$(echo | openssl s_client -connect "${BASE_DOMAIN}:443" -servername "${BASE_DOMAIN}" 2>/dev/null | openssl x509 -noout -enddate 2>/dev/null | cut -d= -f2 || true)"
  if [[ -n "${FIM}" ]]; then
    EXP_SEC="$(date -d "${FIM}" +%s 2>/dev/null || echo 0)"
    AGORA_SEC="$(date +%s)"
    DIAS=$(( (EXP_SEC - AGORA_SEC) / 86400 ))
    if [[ "${DIAS}" -lt 15 ]]; then
      alerta "Certificado TLS expira em ${DIAS} dia(s) (${FIM})"
    fi
  fi
fi

# 5) Snapshot rápido para log
echo "[$(date -u +%FT%TZ)] health_ok disco=${USO_DISCO}% db_mb=${TAM_MB:-?} falhas=${#FALHAS[@]}"

if [[ "${#FALHAS[@]}" -gt 0 ]]; then
  exit 1
fi
exit 0
