<#
.SYNOPSIS
  Encerra o proxy do teste remoto (tarefa agendada + processo na porta 18099).
.NOTES
  Chamado pelo parar-teste-remoto.cmd (sem elevacao necessaria).
#>
$ErrorActionPreference = 'Continue'

$taskName = 'WebEPI Teste Remoto - Proxy'
$port     = 18099

Stop-ScheduledTask -TaskName $taskName -ErrorAction SilentlyContinue

$listener = Get-NetTCPConnection -LocalPort $port -State Listen -ErrorAction SilentlyContinue | Select-Object -First 1
if ($listener) {
    $dono = Get-Process -Id $listener.OwningProcess -ErrorAction SilentlyContinue
    if ($dono -and $dono.ProcessName -eq 'node') {
        Stop-Process -Id $dono.Id -Force -ErrorAction SilentlyContinue
    }
}

Write-Host "Proxy do teste remoto encerrado."
exit 0
