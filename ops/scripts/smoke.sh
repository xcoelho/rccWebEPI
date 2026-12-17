#!/usr/bin/env bash
# Smoke test HTTP do NewWebEpi (login + navegação principal) via curl.
# Uso: ops/scripts/smoke.sh [host_header] [base_url] [usuario] [senha]
# Padrão: empresa-a.localhost:5080 http://127.0.0.1:5080 admin 'Admin@2026!'
set -u

HOST_HEADER="${1:-empresa-a.localhost:5080}"
BASE_URL="${2:-http://127.0.0.1:5080}"
USUARIO="${3:-admin}"
SENHA="${4:-Admin@2026!}"

TMPD="$(mktemp -d)"
trap 'rm -rf "$TMPD"' EXIT
COOKIES="$TMPD/cookies.txt"
FALHAS=0

req() {
  # req <metodo> <caminho> <arquivo_saida> [dados...]
  local metodo="$1" caminho="$2" saida="$3"; shift 3
  curl -s -b "$COOKIES" -c "$COOKIES" -H "Host: $HOST_HEADER" -X "$metodo" \
    -o "$saida" -w "%{http_code}" "$@" "$BASE_URL$caminho"
}

check() {
  # check <descricao> <status> <esperado>
  local desc="$1" got="$2" exp="$3"
  if [ "$got" = "$exp" ]; then
    printf 'OK   %-52s %s\n' "$desc" "$got"
  else
    printf 'FAIL %-52s esperado=%s obtido=%s\n' "$desc" "$exp" "$got"
    FALHAS=$((FALHAS + 1))
  fi
}

echo "== NewWebEpi smoke =="
echo "Host: $HOST_HEADER | Base: $BASE_URL | Usuario: $USUARIO"

code=$(curl -s -o "$TMPD/live.json" -w "%{http_code}" -H "Host: $HOST_HEADER" "$BASE_URL/health/live")
check "GET /health/live" "$code" "200"

code=$(req GET "/entrar" "$TMPD/login.html")
check "GET /entrar" "$code" "200"

TOKEN=$(grep -o 'name="__RequestVerificationToken"[^>]*value="[^"]*"' "$TMPD/login.html" | sed 's/.*value="\([^"]*\)".*/\1/' | head -1)
if [ -z "$TOKEN" ]; then
  echo "FAIL token antiforgery ausente em /entrar"
  exit 1
fi

code=$(req POST "/entrar" "$TMPD/login-post.html" \
  --data-urlencode "__RequestVerificationToken=$TOKEN" \
  --data-urlencode "Usuario=$USUARIO" --data-urlencode "Senha=$SENHA")
check "POST /entrar" "$code" "302"

code=$(req GET "/" "$TMPD/dash.html")
check "GET / (dashboard autenticado)" "$code" "200"
if grep -q "Dashboard" "$TMPD/dash.html"; then printf 'OK   %-52s\n' "Dashboard renderizado"; else printf 'FAIL %-52s\n' "Dashboard renderizado"; FALHAS=$((FALHAS + 1)); fi

PAGINAS=(
  "/setores" "/centros-custo" "/funcoes" "/funcionarios" "/produtos" "/armazens" "/movimentacoes"
  "/grupos" "/maquinas" "/treinamentos" "/retiradas" "/retiradas/nova" "/devolucoes" "/devolucoes/nova"
  "/trocas" "/trocas/nova" "/retiradas/relatorio" "/devolucoes/relatorio" "/trocas/relatorio"
  "/relatorios" "/relatorios/registros-treinamento" "/relatorios/tempo-uso" "/exportacoes"
  "/fichas" "/fichas/emitir" "/fichas/lote" "/fichas/emitidas"
  "/usuarios" "/niveis-acesso" "/integracao-api" "/notificacoes" "/empresa" "/regras-negocio"
  "/logs-auditoria" "/logs-operacionais" "/conta" "/api/docs"
)
for p in "${PAGINAS[@]}"; do
  code=$(req GET "$p" "$TMPD/page.html")
  check "GET $p" "$code" "200"
done

code=$(req GET "/hangfire" "$TMPD/page.html")
check "GET /hangfire como tenant (403 esperado)" "$code" "403"

code=$(curl -s -o /dev/null -w "%{http_code}" -H "Host: $HOST_HEADER" "$BASE_URL/api/v1/produtos")
check "GET /api/v1/produtos sem chave (401)" "$code" "401"

code=$(curl -s -o /dev/null -w "%{http_code}" -H "Host: empresa-b.localhost:5080" "$BASE_URL/entrar")
check "GET /entrar empresa-b (200)" "$code" "200"

echo "== Falhas: $FALHAS =="
exit $([ "$FALHAS" -eq 0 ] && echo 0 || echo 1)
