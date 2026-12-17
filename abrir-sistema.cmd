@echo off
chcp 65001 >nul
setlocal DisableDelayedExpansion
cd /d "%~dp0"

title NewWebEpi - Iniciador local

echo ============================================================
echo   NewWebEpi - Gestao de EPI
echo   Iniciador do ambiente local (dev)
echo ============================================================
echo.
echo   Tenant Empresa A : http://empresa-a.localhost:5080
echo   AdminRC (raiz)   : http://localhost:5080
echo   Login            : admin / Admin@2026!
echo.

rem ---------------------------------------------------------------- .env (opcional em dev)
set "SA_PASSWORD=NewWebEpi!Pass2026"
if exist ".env" (
    for /f "usebackq tokens=1,* delims==" %%A in (".env") do (
        if /i "%%A"=="MSSQL_SA_PASSWORD" set "SA_PASSWORD=%%B"
    )
)

where dotnet >nul 2>nul
if errorlevel 1 (
    echo [ERRO] O comando dotnet nao foi encontrado.
    echo Instale o .NET 10 SDK ou abra o terminal no ambiente correto.
    goto :erro
)

docker info >nul 2>nul
if errorlevel 1 (
    echo [ERRO] O Docker nao esta respondendo.
    echo Abra o Docker Desktop e aguarde ele ficar pronto.
    goto :erro
)

if not exist "src\NewWebEpi.Web\NewWebEpi.Web.csproj" (
    echo [ERRO] Projeto Web nao encontrado em src\NewWebEpi.Web.
    echo Execute este arquivo a partir da raiz do repositorio.
    goto :erro
)

rem ---------------------------------------------------------------- banco
set "DB_RUNNING="
for /f "tokens=*" %%S in ('docker inspect -f "{{.State.Running}}" newwebepi-mssql 2^>nul') do set "DB_RUNNING=%%S"

if /i not "%DB_RUNNING%"=="true" (
    echo Iniciando o container do SQL Server ^(newwebepi-mssql^)...
    docker start newwebepi-mssql >nul 2>nul

    if errorlevel 1 (
        echo Container nao encontrado. Criando pelo Docker Compose ^(porta 14330^)...
        set "MSSQL_HOST_PORT=14330"
        set "MSSQL_SA_PASSWORD=%SA_PASSWORD%"
        set "BASE_DOMAIN=localhost"
        set "SEED_ENABLED=true"
        docker compose --env-file .env -f deploy\docker-compose.dev.yml up -d mssql 2>nul
        if errorlevel 1 (
            set "MSSQL_HOST_PORT=14330"
            docker compose -f deploy\docker-compose.dev.yml up -d mssql
        )
        if errorlevel 1 (
            echo [ERRO] Nao foi possivel criar o container do SQL Server.
            goto :erro
        )
    )
)

echo Aguardando o SQL Server ficar saudavel...
powershell -NoProfile -ExecutionPolicy Bypass -Command "$ok=$false; for($i=0;$i -lt 60;$i++){ $s=(docker inspect -f '{{.State.Health.Status}}' newwebepi-mssql 2>$null); if($s -eq 'healthy'){ $ok=$true; break }; Start-Sleep -Seconds 2 }; if(-not $ok){ exit 1 }"
if errorlevel 1 (
    echo [AVISO] O container nao reporta healthcheck. Verificando a porta 14330 no Windows...
)

echo Aguardando a porta 14330 responder no Windows...
powershell -NoProfile -ExecutionPolicy Bypass -Command "$ok=$false; for($i=0;$i -lt 30;$i++){ if(Test-NetConnection -ComputerName '127.0.0.1' -Port 14330 -InformationLevel Quiet){ $ok=$true; break }; Start-Sleep -Seconds 2 }; if(-not $ok){ exit 1 }"
if errorlevel 1 (
    echo [ERRO] A porta 14330 nao respondeu no host.
    echo Verifique o proxy de portas do Docker Desktop.
    echo Ultimas linhas do container:
    docker logs --tail 25 newwebepi-mssql
    goto :erro
)

rem ---------------------------------------------------------------- check
if /i "%~1"=="--check" (
    echo [OK] dotnet, Docker e SQL Server estao prontos.
    exit /b 0
)

rem ---------------------------------------------------------------- porta
powershell -NoProfile -Command "if (Get-NetTCPConnection -LocalPort 5080 -State Listen -ErrorAction SilentlyContinue) { exit 0 } else { exit 1 }" >nul 2>nul
if not errorlevel 1 (
    echo O sistema ja esta rodando na porta 5080.
    echo Abrindo o navegador...
    start "" "http://empresa-a.localhost:5080"
    exit /b 0
)

rem ---------------------------------------------------------------- aplicacao
rem appsettings.Development.json ja traz: ConnectionStrings padrao do dev,
rem Tenant__BaseDomain=localhost, MigrarNoStartup=true e Seed__Enabled=true.
rem Basta fixar o ambiente Development e a URL.
set "ASPNETCORE_ENVIRONMENT=Development"

echo Iniciando a aplicacao em uma janela separada...
start "NewWebEpi - Servidor" cmd /k dotnet run --project "src\NewWebEpi.Web" --no-launch-profile --urls http://127.0.0.1:5080

echo Aguardando o sistema responder...
powershell -NoProfile -ExecutionPolicy Bypass -Command "$ok=$false; for($i=0;$i -lt 90;$i++){ try { $r=Invoke-WebRequest 'http://127.0.0.1:5080/health/ready' -UseBasicParsing -TimeoutSec 2 -Headers @{Host='empresa-a.localhost:5080'}; if($r.StatusCode -eq 200){$ok=$true;break} } catch {}; Start-Sleep -Seconds 2 }; if($ok){ Start-Process 'http://empresa-a.localhost:5080'; exit 0 } else { exit 1 }"
if errorlevel 1 (
    echo.
    echo [AVISO] O sistema ainda nao respondeu.
    echo Abrindo o navegador mesmo assim. Confira a janela "NewWebEpi - Servidor".
    start "" "http://empresa-a.localhost:5080"
)

echo.
echo Pronto. A janela "NewWebEpi - Servidor" mantem o sistema ligado.
echo Para parar, feche essa janela ou pressione Ctrl+C nela.
echo.
exit /b 0

:erro
echo.
echo O iniciador nao conseguiu abrir o sistema.
pause
exit /b 1
