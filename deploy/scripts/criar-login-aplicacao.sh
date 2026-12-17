#!/usr/bin/env bash
# Cria logins dedicados no SQL Server e restringe permissões — Etapa 13.
# Uso: bash deploy/scripts/criar-login-aplicacao.sh
#   webepi_migracao : db_owner (apenas migrations one-shot)
#   webepi_app      : db_datareader + db_datawriter + EXECUTE (sem DDL)
# Requer: MSSQL_SA_PASSWORD no .env (+ opcionalmente WEBEPI_APP_PASSWORD / WEBEPI_MIGRACAO_PASSWORD).
set -euo pipefail

cd "$(dirname "$0")/../.." || exit 1
COMPOSE_FILE="${COMPOSE_FILE:-deploy/docker-compose.prod.yml}"

if [[ ! -f .env ]]; then
  echo "Arquivo .env não encontrado na raiz." >&2
  exit 1
fi
# shellcheck disable=SC1091
set -a; source .env; set +a

SA="${MSSQL_SA_PASSWORD:?defina MSSQL_SA_PASSWORD no .env}"
DB_NAME="${DB_NAME:-NewWebEpi}"
APP_SENHA="${WEBEPI_APP_PASSWORD:-}"
MIG_SENHA="${WEBEPI_MIGRACAO_PASSWORD:-}"

if [[ -z "${APP_SENHA}" || -z "${MIG_SENHA}" ]]; then
  echo "Defina WEBEPI_APP_PASSWORD e WEBEPI_MIGRACAO_PASSWORD no .env (senhas fortes, distintas do sa)." >&2
  exit 1
fi

SQL=(docker compose -f "${COMPOSE_FILE}" exec -T mssql /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P "${SA}" -C -b)

echo "Criando logins webepi_app / webepi_migracao no banco ${DB_NAME} ..."

"${SQL[@]}" -d master -Q "
IF NOT EXISTS (SELECT 1 FROM sys.server_principals WHERE name = N'webepi_migracao')
  CREATE LOGIN [webepi_migracao] WITH PASSWORD = N'${MIG_SENHA}', CHECK_POLICY = ON;
IF NOT EXISTS (SELECT 1 FROM sys.server_principals WHERE name = N'webepi_app')
  CREATE LOGIN [webepi_app] WITH PASSWORD = N'${APP_SENHA}', CHECK_POLICY = ON;
"

"${SQL[@]}" -d "${DB_NAME}" -Q "
IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'webepi_migracao')
  CREATE USER [webepi_migracao] FOR LOGIN [webepi_migracao];
IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'webepi_app')
  CREATE USER [webepi_app] FOR LOGIN [webepi_app];
ALTER ROLE db_owner ADD MEMBER [webepi_migracao];
ALTER ROLE db_datareader ADD MEMBER [webepi_app];
ALTER ROLE db_datawriter ADD MEMBER [webepi_app];
GRANT EXECUTE TO [webepi_app];
"

# Verificação: nenhum dos dois é sysadmin; app não tem DDL (db_owner ausente)
"${SQL[@]}" -d master -Q "
SELECT
  CASE WHEN IS_SRVROLEMEMBER('sysadmin', 'webepi_app') = 1 THEN 'ERRO: webepi_app é sysadmin' ELSE 'OK: webepi_app não é sysadmin' END AS app_sarole,
  CASE WHEN IS_SRVROLEMEMBER('sysadmin', 'webepi_migracao') = 1 THEN 'ERRO: webepi_migracao é sysadmin' ELSE 'OK: webepi_migracao não é sysadmin' END AS mig_sarole;
"
"${SQL[@]}" -d "${DB_NAME}" -Q "
SELECT IS_ROLEMEMBER('db_owner', 'webepi_app') AS app_tem_db_owner_esperado_0,
       IS_ROLEMEMBER('db_owner', 'webepi_migracao') AS mig_tem_db_owner_esperado_1;
"

cat <<'EOF'

Próximo passo (produção): aponte o serviço `migrate` para webepi_migracao e o
serviço `web` para webepi_app nas variáveis do docker-compose.prod.yml / .env:
  ConnectionStrings__Default (web)      -> User Id=webepi_app;Password=<WEBEPI_APP_PASSWORD>
  ConnectionStrings__Default (migrate) -> User Id=webepi_migracao;Password=<WEBEPI_MIGRACAO_PASSWORD>
O `sa` continua apenas para manutenção/backup.
EOF
