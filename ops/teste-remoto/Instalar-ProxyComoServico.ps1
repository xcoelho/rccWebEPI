<#
.SYNOPSIS
  Instala o proxy do teste remoto (ops\teste-remoto\proxy-tunel.mjs) como servico do Windows.
.DESCRIPTION
  O servico roda sem sessao de usuario, sobrevive a fechar janelas e pode ser
  iniciado automaticamente. Como o proxy e uma funcao de transporte (forward
  HTTP com reescrita de Host), roda como LocalSystem, sem credenciais.
.NOTES
  Executar ELEVADO (como administrador), uma unica vez.
#>
#Requires -RunAsAdministrator
$ErrorActionPreference = 'Stop'

$serviceName = 'WebEpiTesteRemotoProxy'
$port        = 18099
$here        = Split-Path -Parent $MyInvocation.MyCommand.Path
$proxyJs     = Join-Path $here 'proxy-tunel.mjs'
$node        = (Get-Command node -ErrorAction Stop).Source

$existing = Get-Service -Name $serviceName -ErrorAction SilentlyContinue
if ($existing) {
    Write-Host "Servico ja existe. Recriando..."
    Stop-Service -Name $serviceName -Force -ErrorAction SilentlyContinue
    sc.exe delete $serviceName | Out-Null
    Start-Sleep -Seconds 2
}

$binPath = '"{0}" "{1}" {2}' -f $node, $proxyJs, $port
sc.exe create $serviceName binPath= $binPath start= auto DisplayName= "WebEPI Teste Remoto - Proxy" | Out-Null
sc.exe description $serviceName "Proxy local do teste remoto: reescreve o Host para empresa-a.localhost e encaminha ao WebEPI (porta 5080)." | Out-Null
sc.exe failure $serviceName reset= 60 actions= restart/5000/restart/5000/restart/5000 | Out-Null

Start-Service -Name $serviceName
Start-Sleep -Seconds 2
$svc = Get-Service -Name $serviceName
Write-Host ("Servico {0}: {1}" -f $serviceName, $svc.Status)
if ($svc.Status -eq 'Running') {
    try {
        $r = Invoke-WebRequest -Uri "http://127.0.0.1:$port/entrar" -UseBasicParsing -TimeoutSec 8
        Write-Host ("Proxy respondendo: HTTP {0} em 127.0.0.1:{1}" -f $r.StatusCode, $port)
    } catch {
        Write-Warning ("Servico rodando, mas o proxy nao respondeu: {0}" -f $_.Exception.Message)
    }
} else {
    Write-Warning "O servico nao iniciou. Veja em Eventos (services.msc) ou no log do SCM."
}

Write-Host ""
Write-Host "Para remover:  sc.exe delete $serviceName"
