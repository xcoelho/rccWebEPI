#!/usr/bin/env bash
# Gate automatizado do NewWebEpi — Etapa 13.
# Uso: bash ops/scripts/gate.sh [etapa-XX]
#   ex.: bash ops/scripts/gate.sh etapa-13
#
# Executa (falha = exit != 0):
#   1. Build Release (0 erros)
#   2. Testes unitários (xUnit)
#   3. Testes de integração (SQL Server real via Testcontainers ou NEWWEBEPI_TEST_CONNSTR)
#   4. dotnet list package --vulnerable = 0
#   5. Smoke HTTP (se stack dev estiver no ar)
# Gera: tests/evidence/<etapa>/RELATORIO.md com o resultado de cada passo.
set -euo pipefail

ETAPA="${1:-etapa-13}"
RAIZ="$(cd "$(dirname "$0")/../.." && pwd)"
cd "${RAIZ}"

EVIDENCIAS="tests/evidence/${ETAPA}"
mkdir -p "${EVIDENCIAS}"

RESULTADOS=()
log() { echo "[$ETAPA] $*"; }
registrar() { RESULTADOS+=("$1|$2"); }

log "Build Release..."
if dotnet build NewWebEpi.slnx -c Release --nologo -v q > "${EVIDENCIAS}/build.log" 2>&1; then
  registrar "Build Release" "PASS"; log "Build OK"
else
  registrar "Build Release" "FAIL"; tail -n 80 "${EVIDENCIAS}/build.log"; exit 1
fi

log "Testes unitários..."
if dotnet test tests/NewWebEpi.Tests.Unit/NewWebEpi.Tests.Unit.csproj -c Release --nologo > "${EVIDENCIAS}/unit.log" 2>&1; then
  registrar "Unitários xUnit" "PASS"
else
  registrar "Unitários xUnit" "FAIL"; tail -n 80 "${EVIDENCIAS}/unit.log"; exit 1
fi

log "Testes de integração (SQL Server real)..."
if dotnet test tests/NewWebEpi.Tests.Integration/NewWebEpi.Tests.Integration.csproj -c Release --nologo > "${EVIDENCIAS}/integration.log" 2>&1; then
  registrar "Integração (Testcontainers/externo)" "PASS"
else
  registrar "Integração (Testcontainers/externo)" "FAIL"; tail -n 120 "${EVIDENCIAS}/integration.log"; exit 1
fi

log "Pacotes vulneráveis..."
if dotnet list NewWebEpi.slnx package --vulnerable --include-transitive > "${EVIDENCIAS}/vulnerable.log" 2>&1; then
  if grep -qi "tem os pacotes vulneráveis\|has the following vulnerable\|NU1903" "${EVIDENCIAS}/vulnerable.log"; then
    registrar "dotnet list package --vulnerable" "FAIL"
    grep -i "vulner" "${EVIDENCIAS}/vulnerable.log" || true
    # Não sai aqui: registra e continua para o relatório (gate falha no fim).
  else
    registrar "dotnet list package --vulnerable" "PASS"
  fi
else
  registrar "dotnet list package --vulnerable" "FAIL"
fi

# Smoke apenas se a stack dev responder (não derruba o gate local sem stack)
log "Smoke HTTP (opcional, se stack dev no ar)..."
PORTA_SMOKE="${WEB_HOST_PORT:-5080}"
if curl -sf -H "Host: empresa-a.localhost:${PORTA_SMOKE}" "http://127.0.0.1:${PORTA_SMOKE}/health/ready" >/dev/null 2>&1; then
  if bash ops/scripts/smoke.sh > "${EVIDENCIAS}/smoke.log" 2>&1; then
    registrar "Smoke HTTP" "PASS"
  else
    registrar "Smoke HTTP" "FAIL"; tail -n 60 "${EVIDENCIAS}/smoke.log" || true
  fi
else
  registrar "Smoke HTTP" "SKIP (stack dev não está no ar)"
fi

# E2E Playwright (se configurado e stack dev no ar)
log "E2E Playwright (opcional)..."
if [[ -f tests/e2e/playwright.config.mjs && -d tests/e2e/node_modules ]]; then
  if curl -sf -H "Host: empresa-a.localhost:${PORTA_SMOKE}" "http://127.0.0.1:${PORTA_SMOKE}/health/ready" >/dev/null 2>&1; then
    if (cd tests/e2e && npx playwright test --reporter=list) > "${EVIDENCIAS}/e2e.log" 2>&1; then
      registrar "E2E Playwright" "PASS"
    else
      registrar "E2E Playwright" "FAIL"; tail -n 80 "${EVIDENCIAS}/e2e.log" || true
    fi
  else
    registrar "E2E Playwright" "SKIP (stack dev não está no ar)"
  fi
else
  registrar "E2E Playwright" "SKIP (não instalado/configurado)"
fi

# Relatório
REL="${EVIDENCIAS}/RELATORIO.md"
{
  echo "# RELATORIO — ${ETAPA}"
  echo ""
  echo "- Data (UTC): $(date -u +%Y-%m-%dT%H:%M:%SZ)"
  echo ""
  echo "| Passo | Resultado |"
  echo "|---|---|"
  for r in "${RESULTADOS[@]}"; do
    echo "| ${r%%|*} | ${r##*|} |"
  done
  echo ""
  echo "Logs: build.log, unit.log, integration.log, vulnerable.log, smoke.log, e2e.log (nesta pasta)."
} > "${REL}"

TOTAL_FAIL=$(printf '%s\n' "${RESULTADOS[@]}" | grep -c '|FAIL' || true)
log "Relatório: ${REL}"
if [[ "${TOTAL_FAIL}" -gt 0 ]]; then
  log "Gate ${ETAPA}: FAIL (${TOTAL_FAIL} passo(s))"
  exit 1
fi
log "Gate ${ETAPA}: PASS"
