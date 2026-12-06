# ADR 0005: migra UMA VEZ a instalação "SistemaPessoal" para "PulsarHabits".
# - Para serviço e tarefas antigos; renomeia banco (sistema_pessoal → pulsar_habits) e usuário (sistema_app → pulsar_app);
#   move %LOCALAPPDATA%\SistemaPessoal e C:\SistemaPessoal; publica; recria tarefas e serviço com o nome novo.
# - Pode rodar de novo: cada passo pula o que já foi feito.
# - Antes de tudo faz um pg_dump em %LOCALAPPDATA%\PulsarHabits-migracao.dump.
#
# Uso (PowerShell COMO ADMINISTRADOR, na pasta do repositório):
#   powershell -ExecutionPolicy Bypass -File scripts\migrar-para-pulsarhabits.ps1
# A senha do Windows é pedida pelos scripts de tarefas e de serviço (duas vezes) e não é gravada.
$ErrorActionPreference = "Stop"
$raiz = Split-Path $PSScriptRoot -Parent
$admin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
    [Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $admin) { throw "Abra o PowerShell como administrador e rode de novo." }

$dadosVelho = Join-Path $env:LOCALAPPDATA "SistemaPessoal"
$dadosNovo = Join-Path $env:LOCALAPPDATA "PulsarHabits"
$appVelho = "C:\SistemaPessoal"
$appNovo = "C:\PulsarHabits"
$pgBin = "C:\Program Files\PostgreSQL\18\bin"

function Passo($t) { Write-Host "`n== $t" -ForegroundColor Cyan }

# 0) Configuração e acesso ao banco conferidos ANTES de parar qualquer coisa
$pastaConfig = if (Test-Path (Join-Path $dadosNovo "config.json")) { $dadosNovo } else { $dadosVelho }
$cfg = Get-Content (Join-Path $pastaConfig "config.json") -Raw -Encoding UTF8 | ConvertFrom-Json
if (-not $cfg.POSTGRES_ADMIN_PASSWORD) { throw "POSTGRES_ADMIN_PASSWORD não está no config.json." }
$env:PGPASSWORD = $cfg.POSTGRES_ADMIN_PASSWORD
& "$pgBin\psql.exe" -h 127.0.0.1 -U postgres -d postgres -tA -c "select 1" | Out-Null
if ($LASTEXITCODE -ne 0) { throw "Não consegui entrar no PostgreSQL como postgres. Nada foi alterado." }
Remove-Item Env:PGPASSWORD

# 1) Para tudo o que é antigo
Passo "Parando serviço e tarefas antigos"
$s = Get-Service SistemaPessoal -ErrorAction SilentlyContinue
if ($s -and $s.Status -ne "Stopped") { Stop-Service SistemaPessoal -Force; $s.WaitForStatus("Stopped", "00:00:30") }
foreach ($t in "SistemaPessoal - Bridge", "SistemaPessoal - Worker") {
    Get-ScheduledTask -TaskName $t -ErrorAction SilentlyContinue | Stop-ScheduledTask -ErrorAction SilentlyContinue
}
Get-CimInstance Win32_Process -Filter "Name like 'python%'" |
    Where-Object { $_.CommandLine -like "*claude_bridge.py*" } |
    ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
Start-Sleep -Seconds 3

# 3) Banco: dump de segurança e rename
Passo "Banco de dados"
$env:PGPASSWORD = $cfg.POSTGRES_ADMIN_PASSWORD
$env:PGCLIENTENCODING = "UTF8"
function Psql([string]$sql) { & "$pgBin\psql.exe" -h 127.0.0.1 -U postgres -d postgres -tA -v ON_ERROR_STOP=1 -c $sql }
$temVelho = (Psql "select count(*) from pg_database where datname = 'sistema_pessoal'") -eq "1"
if ($temVelho) {
    $dump = Join-Path $env:LOCALAPPDATA "PulsarHabits-migracao.dump"
    & "$pgBin\pg_dump.exe" -h 127.0.0.1 -U postgres -d sistema_pessoal -Fc -f $dump
    if ($LASTEXITCODE -ne 0) { throw "pg_dump falhou; nada foi alterado." }
    Write-Host "Dump de segurança: $dump"
    Psql "select pg_terminate_backend(pid) from pg_stat_activity where datname = 'sistema_pessoal' and pid <> pg_backend_pid()" | Out-Null
    Psql "alter database sistema_pessoal rename to pulsar_habits" | Out-Null
    Write-Host "Banco renomeado: pulsar_habits"
} else { Write-Host "Banco já está como pulsar_habits." }
if ((Psql "select count(*) from pg_roles where rolname = 'sistema_app'") -eq "1") {
    Psql "alter role sistema_app rename to pulsar_app" | Out-Null
    Write-Host "Usuário renomeado: pulsar_app"
}
# senha de novo (rename pode invalidar senha md5); vai por variável do psql, não pela linha de comando
$env:PH_APP_PW = $cfg.POSTGRES_APP_PASSWORD
"\getenv pw PH_APP_PW`nalter role pulsar_app password :'pw';" | & "$pgBin\psql.exe" -h 127.0.0.1 -U postgres -d postgres -q -v ON_ERROR_STOP=1 | Out-Null
if ($LASTEXITCODE -ne 0) { throw "Falha ao redefinir a senha de pulsar_app." }
Remove-Item Env:PH_APP_PW
# pg_hba.conf com nomes antigos explícitos
$hba = Psql "show hba_file"
if ($hba -and (Select-String -Path $hba -Pattern "sistema_pessoal|sistema_app" -Quiet)) {
    Copy-Item $hba "$hba.antes-pulsarhabits" -Force
    (Get-Content $hba) -replace "sistema_pessoal", "pulsar_habits" -replace "sistema_app", "pulsar_app" | Set-Content $hba -Encoding ASCII
    Psql "select pg_reload_conf()" | Out-Null
    Write-Host "pg_hba.conf atualizado (cópia em $hba.antes-pulsarhabits)."
}
Remove-Item Env:PGPASSWORD

# 4) Pastas
Passo "Pastas"
if ((Test-Path $dadosVelho) -and -not (Test-Path $dadosNovo)) { Move-Item $dadosVelho $dadosNovo; Write-Host "Dados: $dadosNovo" }
elseif (Test-Path $dadosNovo) { Write-Host "Dados já em $dadosNovo." }
if ((Test-Path $appVelho) -and -not (Test-Path $appNovo)) { Move-Item $appVelho $appNovo; Write-Host "App: $appNovo" }
if (Test-Path "$appNovo\app") { Remove-Item "$appNovo\app" -Recurse -Force }   # o publish recria com o exe novo

# 5) Remove serviço e tarefas antigos
Passo "Removendo serviço e tarefas antigos"
if (Get-Service SistemaPessoal -ErrorAction SilentlyContinue) { sc.exe delete SistemaPessoal | Out-Null; Write-Host "Serviço SistemaPessoal removido." }
foreach ($t in "SistemaPessoal - Bridge", "SistemaPessoal - Worker") {
    if (Get-ScheduledTask -TaskName $t -ErrorAction SilentlyContinue) {
        Unregister-ScheduledTask -TaskName $t -Confirm:$false; Write-Host "Tarefa removida: $t"
    }
}
if (cmdkey /list | Select-String "SistemaPessoal-backup" -Quiet) {
    Write-Host "Atenção: a credencial 'SistemaPessoal-backup' existe. Recrie com: cmdkey /generic:PulsarHabits-backup /user:backup /pass" -ForegroundColor Yellow
}

# 6) Publica e instala com o nome novo
Passo "Publicando (testes + publish + venv do bridge)"
& (Join-Path $raiz "scripts\publicar.ps1")
Passo "Tarefas (bridge) — digite sua senha do Windows"
& (Join-Path $raiz "scripts\instalar-tarefas.ps1")
Passo "Serviço do worker — digite sua senha do Windows na janela"
& (Join-Path $raiz "scripts\instalar-servico.ps1")

# 7) Conferência
Passo "Conferência"
Start-Sleep -Seconds 15
Get-Service PulsarHabits | Format-Table Name, Status, StartType -AutoSize
Get-ScheduledTask -TaskName "PulsarHabits*" | Format-Table TaskName, State -AutoSize
try { (Invoke-RestMethod "http://127.0.0.1:8765/health" -TimeoutSec 10) | Out-Null; Write-Host "Bridge respondendo." -ForegroundColor Green }
catch { Write-Host "Bridge ainda não respondeu; confira em 1 minuto." -ForegroundColor Yellow }
Write-Host "`nPronto. Mande /status no Telegram para conferir." -ForegroundColor Green
