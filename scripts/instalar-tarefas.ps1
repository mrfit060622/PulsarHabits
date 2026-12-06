# Registra bridge e worker no Agendador de Tarefas do Windows:
# iniciam ao ligar o PC (com senha) ou ao fazer login (sem senha), reiniciam sozinhos em caso de falha.
# Rode no PowerShell como o SEU usuário (o mesmo em que o Claude Code está logado).
$ErrorActionPreference = "Stop"
$raiz = Split-Path $PSScriptRoot -Parent
$usuario = "$env:USERDOMAIN\$env:USERNAME"

$python = Join-Path $raiz "bridge\.venv\Scripts\python.exe"
$bridge = Join-Path $raiz "bridge\claude_bridge.py"
$worker = "C:\PulsarHabits\app\PulsarHabits.exe"
if (-not (Test-Path $python)) { throw "Rode scripts\publicar.ps1 antes (cria a venv do bridge)." }
if (-not (Test-Path $worker)) { throw "Rode scripts\publicar.ps1 antes (publica o worker)." }

$senhaSegura = Read-Host "Sua senha do Windows (para iniciar mesmo sem login) [Enter = iniciar ao fazer login]" -AsSecureString
$senha = [Runtime.InteropServices.Marshal]::PtrToStringAuto([Runtime.InteropServices.Marshal]::SecureStringToBSTR($senhaSegura))

$config = New-ScheduledTaskSettingsSet `
    -RestartCount 999 -RestartInterval (New-TimeSpan -Minutes 1) `
    -ExecutionTimeLimit ([TimeSpan]::Zero) `
    -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -StartWhenAvailable `
    -MultipleInstances IgnoreNew

function Registrar($nome, $acao, $atraso) {
    Unregister-ScheduledTask -TaskName $nome -Confirm:$false -ErrorAction SilentlyContinue
    if ($senha) {
        $gatilho = New-ScheduledTaskTrigger -AtStartup
        $gatilho.Delay = $atraso
        Register-ScheduledTask -TaskName $nome -Action $acao -Trigger $gatilho -Settings $config `
            -User $usuario -Password $senha -RunLevel Limited | Out-Null
    } else {
        $gatilho = New-ScheduledTaskTrigger -AtLogOn -User $usuario
        $gatilho.Delay = $atraso
        Register-ScheduledTask -TaskName $nome -Action $acao -Trigger $gatilho -Settings $config `
            -User $usuario -RunLevel Limited | Out-Null
    }
    Write-Host "Tarefa registrada: $nome"
}

$acaoBridge = New-ScheduledTaskAction -Execute $python -Argument "`"$bridge`"" -WorkingDirectory (Split-Path $bridge)
$acaoWorker = New-ScheduledTaskAction -Execute $worker -WorkingDirectory (Split-Path $worker)

Registrar "PulsarHabits - Bridge" $acaoBridge "PT30S"
Registrar "PulsarHabits - Worker" $acaoWorker "PT60S"

Start-ScheduledTask -TaskName "PulsarHabits - Bridge"
Start-Sleep -Seconds 5
Start-ScheduledTask -TaskName "PulsarHabits - Worker"
Write-Host "Bridge e worker iniciados. Logs: bridge\logs e %LOCALAPPDATA%\PulsarHabits\logs"
Write-Host "Lembrete: plano de energia sem suspensão (powercfg /change standby-timeout-ac 0)."
