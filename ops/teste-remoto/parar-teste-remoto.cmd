@echo off
setlocal EnableExtensions
chcp 65001 >nul
title WebEPI - Teste remoto (parar)
set "PROXY_PORT=18099"

echo Encerrando tunel e proxy do teste remoto...
taskkill /IM cloudflared.exe /F >nul 2>&1
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Parar-Proxy.ps1"
echo.
echo Teste remoto encerrado. O link publico nao responde mais.
echo (A stack Docker local continua como estava - nao foi mexida.)
pause
exit /b 0
