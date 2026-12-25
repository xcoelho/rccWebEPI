<#
.SYNOPSIS
  Garante o proxy do teste remoto (porta 18099) rodando como tarefa agendada.
.DESCRIPTION
  Registra/atualiza a tarefa "WebEPI Teste Remoto - Proxy" apontando para
  proxy-tunel.mjs (mesma pasta), inicia a tarefa e valida que o proxy responde.
  Sai com codigo 0 somente se o proxy estiver no ar.
.NOTES
  Chamado pelo iniciar-teste-remoto.cmd (sem elevacao necessaria).
#>
$ErrorActionPreference = 'Stop'

$taskName = 'WebEPI Teste Remoto - Proxy'
$port     = 18099
$here     = Split-Path -Parent $MyInvocation.MyCommand.Path
$proxyJs  = Join-Path $here 'proxy-tunel.mjs'

if (-not (Test-Path $proxyJs)) {
    Write-Error ("proxy-tunel.mjs nao encontrado em: {0}" -f $here)
    exit 1
}

$node = (Get-Command node -ErrorAction SilentlyContinue).Source
if (-not $node) {
    Write-Error "Node.js nao encontrado no PATH."
    exit 1
}

# Encerra instancia anterior do proxy que esteja ocupando a porta (sem derrubar outros node).
$listener = Get-NetTCPConnection -LocalPort $port -State Listen -ErrorAction SilentlyContinue | Select-Object -First 1
if ($listener) {
    $dono = Get-Process -Id $listener.OwningProcess -ErrorAction SilentlyContinue
    if ($dono -and $dono.ProcessName -eq 'node') {
        Stop-Process -Id $dono.Id -Force -ErrorAction SilentlyContinue
        Start-Sleep -Seconds 1
    }
}

$action   = New-ScheduledTaskAction -Execute $node -Argument ('"{0}" {1}' -f $proxyJs, $port) -WorkingDirectory $here
$settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries `
    -ExecutionTimeLimit ([TimeSpan]::Zero) -MultipleInstances IgnoreNew -RestartCount 3 -RestartInterval (New-TimeSpan -Minutes 1)
$trigger  = New-ScheduledTaskTrigger -Once -At (Get-Date).AddMinutes(1)

Register-ScheduledTask -TaskName $taskName -Action $action -Settings $settings -Trigger $trigger -Force | Out-Null
Start-ScheduledTask -TaskName $taskName

for ($i = 1; $i -le 10; $i++) {
    Start-Sleep -Seconds 1
    try {
        $r = Invoke-WebRequest -Uri ("http://127.0.0.1:{0}/entrar" -f $port) -UseBasicParsing -TimeoutSec 4
        if ($r.StatusCode -eq 200) {
            Write-Host ("Proxy OK (HTTP 200) apos {0}s." -f $i)
            exit 0
        }
    } catch { }
}
Write-Error ("Proxy nao respondeu na porta {0} apos 10s. Veja a tarefa '{1}' no Agendador." -f $port, $taskName)
exit 1
