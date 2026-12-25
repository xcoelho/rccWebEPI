@echo off
setlocal EnableExtensions
chcp 65001 >nul
title WebEPI - Teste remoto (iniciar)
set "BASE=%~dp0"
set "REPO=%BASE%..\.."
set "WORK=%TEMP%\webepi-teste-remoto"
set "PROXY_PORT=18099"
set "CFEXE=%WORK%\cloudflared.exe"
set "LOG=%WORK%\tunel.log"
set "LINK=%BASE%ultimo-link.txt"
if not exist "%WORK%" mkdir "%WORK%"

echo.
echo === WebEPI: iniciar teste remoto ===
echo.

echo [1/5] Encerrando teste remoto anterior, se houver...
taskkill /IM cloudflared.exe /F >nul 2>&1
powershell -NoProfile -ExecutionPolicy Bypass -Command "$c = Get-NetTCPConnection -LocalPort %PROXY_PORT% -State Listen -ErrorAction SilentlyContinue | Select-Object -First 1; if ($c) { Stop-Process -Id $c.OwningProcess -Force -ErrorAction SilentlyContinue }"
timeout /t 2 /nobreak >nul

echo [2/5] Verificando a stack local (Docker)...
powershell -NoProfile -ExecutionPolicy Bypass -Command "try { $r = Invoke-WebRequest -Uri 'http://empresa-a.localhost:5080/health/ready' -UseBasicParsing -TimeoutSec 5; if ($r.StatusCode -eq 200) { exit 0 } else { exit 1 } } catch { exit 1 }"
if errorlevel 1 (
  echo     Stack parada - subindo web e dependencias...
  set "MSSQL_HOST_PORT=14331"
  set "FACE_ENGINE_USE_STUB=true"
  docker compose -f "%REPO%deploy\docker-compose.dev.yml" --profile test up -d web
  timeout /t 15 /nobreak >nul
) else (
  echo     Stack OK.
)

echo [3/5] Subindo proxy local (porta %PROXY_PORT%) como tarefa em segundo plano...
powershell -NoProfile -ExecutionPolicy Bypass -File "%BASE%Iniciar-Proxy.ps1"
if errorlevel 1 (
  echo     ERRO: o proxy nao subiu. Nada foi aberto para fora.
  pause
  exit /b 1
)

echo [4/5] Preparando o tunel (Cloudflare)...
if not exist "%CFEXE%" (
  echo     Baixando cloudflared pela primeira vez...
  powershell -NoProfile -ExecutionPolicy Bypass -Command "Invoke-WebRequest -Uri 'https://github.com/cloudflare/cloudflared/releases/latest/download/cloudflared-windows-amd64.exe' -OutFile '%CFEXE%' -UseBasicParsing"
)
if exist "%LOG%" del /q "%LOG%"
powershell -NoProfile -ExecutionPolicy Bypass -Command "Start-Process -WindowStyle Hidden -FilePath '%CFEXE%' -ArgumentList @('tunnel','--url','http://127.0.0.1:%PROXY_PORT%','--no-autoupdate','--logfile','%LOG%')"

echo [5/5] Aguardando endereco publico e gerando link de acesso...
node "%BASE%gerar-link-acesso.mjs" --log "%LOG%" --saida "%LINK%"
if errorlevel 1 (
  echo.
  echo FALHOU - veja a mensagem acima. Log do tunel: %LOG%
  pause
  exit /b 1
)
echo.
echo Link salvo em: %LINK%
echo.
echo Pronto. Pode fechar esta janela: proxy e tunel continuam SEM janela, em segundo plano.
echo Para encerrar tudo, clique em parar-teste-remoto.cmd
pause
exit /b 0
