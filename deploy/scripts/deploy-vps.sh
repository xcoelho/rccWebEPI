#!/usr/bin/env bash
# Deploy NewWebEpi na VPS (produção) — Etapa 13.
# Uso: bash deploy/scripts/deploy-vps.sh <tag-sha-ou-latest> [rollback-tag]
#   ex.: bash deploy/scripts/deploy-vps.sh 0123abcd
#        bash deploy/scripts/deploy-vps.sh --rollback <tag-anterior>
#
# Fluxo: backup -> pull da imagem por tag -> migrate one-shot -> web -> health -> caddy.
# Rollback: reutiliza a tag anterior sem perder dados (volume mssql-data intacto).
# BUG-092.7: rollback troca só a imagem — migrations NÃO voltam; se a nova migration for
# irreversível/incompatível, restaure o backup anterior (backup-db-e-arquivos.sh) antes.
set -euo pipefail

COMPOSE_FILE="${COMPOSE_FILE:-deploy/docker-compose.prod.yml}"
SUCESSO=0

if [[ ! -f .env ]]; then
  echo "Arquivo .env não encontrado na raiz. Copie de .env.example e preencha os segredos." >&2
  exit 1
fi
# shellcheck disable=SC1091
set -a; source .env; set +a
: "${FACE_ENGINE_API_KEY:?defina FACE_ENGINE_API_KEY no .env (chave interna do face-engine)}"
: "${CADDY_EMAIL:?defina CADDY_EMAIL no .env (e-mail para ACME/TLS)}"

rollback() {
  local tag="$1"
  # BUG-092.7: owner obrigatório (sem placeholder); WEB_IMAGE_REPO tem precedência.
  : "${GHCR_OWNER:?defina GHCR_OWNER no .env (owner do GHCR, ex.: seu-usuario)}"
  local imagem="${WEB_IMAGE_REPO:-ghcr.io/${GHCR_OWNER}/newwebepi}"
  export WEB_IMAGE="${imagem}:${tag}"
  echo "ROLLBACK para ${WEB_IMAGE} ..."
  docker compose -f "${COMPOSE_FILE}" pull web migrate || true
  docker compose -f "${COMPOSE_FILE}" up -d --no-deps web caddy
  docker compose -f "${COMPOSE_FILE}" ps
}

if [[ "${1:-}" == "--rollback" ]]; then
  TAG="${2:?informe a tag anterior, ex.: --rollback abc1234}"
  rollback "${TAG}"
  exit 0
fi

TAG="${1:-latest}"
# BUG-092.7: owner obrigatório (alinha com o CI: ghcr.io/${repository_owner}/newwebepi).
: "${GHCR_OWNER:?defina GHCR_OWNER no .env (owner do GHCR, ex.: seu-usuario)}"
IMAGEM_REPO="${WEB_IMAGE_REPO:-ghcr.io/${GHCR_OWNER}/newwebepi}"
export WEB_IMAGE="${IMAGEM_REPO}:${TAG}"

echo "== Deploy NewWebEpi :: imagem ${WEB_IMAGE} =="

# 1) Backup pré-deploy (banco + arquivos) — falha bloqueia o deploy
bash deploy/scripts/backup-db-e-arquivos.sh

# 1b) BUG-054: logins dedicados (webepi_migracao/webepi_app) — etapa obrigatória (idempotente).
: "${WEBEPI_APP_PASSWORD:?defina WEBEPI_APP_PASSWORD no .env (login webepi_app)}"
: "${WEBEPI_MIGRACAO_PASSWORD:?defina WEBEPI_MIGRACAO_PASSWORD no .env (login webepi_migracao)}"
bash deploy/scripts/criar-login-aplicacao.sh

# 2) Pull da imagem por tag SHA
docker compose -f "${COMPOSE_FILE}" pull web migrate

# 2b) face-engine interno (sem portas públicas; imagem homologada via FACE_ENGINE_IMAGE — BUG-048, sem build local)
echo "Subindo face-engine (serviço interno)..."
docker compose -f "${COMPOSE_FILE}" pull face-engine || true
docker compose -f "${COMPOSE_FILE}" up -d face-engine

# 3) Migrate one-shot (login de migração via WEB_IMAGE; escola: sa neste MVP — ver criar-login-aplicacao.sh)
echo "Aplicando migrations (one-shot)..."
docker compose -f "${COMPOSE_FILE}" run --rm migrate

# 4) Sobe web e exige /health/ready 200 (via caddy publicado ou rede interna)
docker compose -f "${COMPOSE_FILE}" up -d web

BASE_DOMAIN="${BASE_DOMAIN:?defina BASE_DOMAIN no .env}"
OK=0
for i in $(seq 1 60); do
  # health dentro da rede do compose (web:8080)
  if docker compose -f "${COMPOSE_FILE}" exec -T web curl -sf -H "Host: ${BASE_DOMAIN}" http://127.0.0.1:8080/health/ready >/dev/null 2>&1; then
    OK=1; break
  fi
  sleep 3
done
if [[ "${OK}" -ne 1 ]]; then
  echo "FALHA: /health/ready não respondeu. Logs do web:" >&2
  docker compose -f "${COMPOSE_FILE}" logs --tail=200 web >&2 || true
  echo "Para reverter: bash deploy/scripts/deploy-vps.sh --rollback <tag-anterior>" >&2
  exit 1
fi

# 5) Caddy por último (TLS + wildcard)
docker compose -f "${COMPOSE_FILE}" up -d --no-deps caddy

# 6) Verificação pública HTTPS
sleep 2
curl -sfk "https://${BASE_DOMAIN}/health/ready" >/dev/null && echo "HTTPS ${BASE_DOMAIN} OK" || echo "AVISO: HTTPS público ainda não respondeu (DNS/certificado)."

docker compose -f "${COMPOSE_FILE}" ps
echo "Deploy concluído: ${WEB_IMAGE}"
echo "Rollback: bash deploy/scripts/deploy-vps.sh --rollback <tag-anterior>"
