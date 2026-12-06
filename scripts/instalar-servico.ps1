# C1.11: instala o worker como serviço do Windows "PulsarHabits".
# - Roda com o SEU usuário (mesmos dados em %LOCALAPPDATA%\PulsarHabits e o mesmo config.json).
# - Início automático (atrasado) depois do PostgreSQL, sem precisar de login.
# - Se o processo cair, o Windows religa: 10 s, 30 s, depois 60 s.
# - Seu usuário ganha permissão de parar/iniciar o serviço sem ser administrador (para o publicar.ps1).
# - A tarefa agendada "PulsarHabits - Worker" é desativada (não apagada). O bridge continua na tarefa dele (ADR 0003).
#
# Uso (PowerShell COMO ADMINISTRADOR):  scripts\instalar-servico.ps1
# Voltar para a tarefa agendada:        scripts\instalar-servico.ps1 -Remover
# A senha é pedida numa janela do Windows e não é gravada em lugar nenhum.
param([switch]$Remover)
$ErrorActionPreference = "Stop"

$nome = "PulsarHabits"
$exe = "C:\PulsarHabits\app\PulsarHabits.exe"
$tarefa = "PulsarHabits - Worker"

$admin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
    [Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $admin) { throw "Abra o PowerShell como administrador e rode de novo." }

function Remover-Servico {
    $s = Get-Service $nome -ErrorAction SilentlyContinue
    if ($s) {
        if ($s.Status -ne "Stopped") { Stop-Service $nome -Force; $s.WaitForStatus("Stopped", "00:00:30") }
        sc.exe delete $nome | Out-Null
        Start-Sleep -Seconds 2
        Write-Host "Serviço removido."
    }
}

if ($Remover) {
    Remover-Servico
    Enable-ScheduledTask -TaskName $tarefa | Out-Null
    Start-ScheduledTask -TaskName $tarefa
    Write-Host "Worker de volta na tarefa agendada."
    return
}

if (-not (Test-Path $exe)) { throw "Rode scripts\publicar.ps1 antes (publica o worker em $exe)." }

# Usuário que roda o serviço: quem está logado (o mesmo do Claude Code e do config.json).
$usuario = "$env:USERDOMAIN\$env:USERNAME"
$credencial = Get-Credential -UserName $usuario -Message "Senha do Windows de $usuario (o serviço roda com este usuário)"
$sid = (New-Object Security.Principal.NTAccount($usuario)).Translate([Security.Principal.SecurityIdentifier]).Value

# 1) Direito "Fazer logon como serviço" para o usuário (sem ele o serviço não sobe: erro 1069).
$tmp = Join-Path $env:TEMP "sp-secpol"
New-Item -ItemType Directory -Force $tmp | Out-Null
secedit /export /cfg "$tmp\atual.inf" /areas USER_RIGHTS | Out-Null
$linhas = Get-Content "$tmp\atual.inf"
$atual = $linhas | Where-Object { $_ -like "SeServiceLogonRight*" }
if (-not $atual -or $atual -notmatch [regex]::Escape("*$sid")) {
    $nova = if ($atual) { "$atual,*$sid" } else { "SeServiceLogonRight = *$sid" }
    @("[Unicode]", "Unicode=yes", "[Version]", 'signature="$CHICAGO$"', "Revision=1", "[Privilege Rights]", $nova) |
        Set-Content "$tmp\novo.inf" -Encoding Unicode
    secedit /configure /db "$tmp\novo.sdb" /cfg "$tmp\novo.inf" /areas USER_RIGHTS | Out-Null
    Write-Host "Direito 'Fazer logon como serviço' concedido a $usuario."
}
Remove-Item $tmp -Recurse -Force

# 2) Tira o worker da tarefa agendada (senão rodariam dois).
Stop-ScheduledTask -TaskName $tarefa -ErrorAction SilentlyContinue
Disable-ScheduledTask -TaskName $tarefa -ErrorAction SilentlyContinue | Out-Null

# 3) Cria o serviço.
Remover-Servico
$parametros = @{
    Name = $nome
    DisplayName = "PulsarHabits (worker)"
    Description = "Bot do Telegram, rotinas e regras do PulsarHabits. Logs em %LOCALAPPDATA%\PulsarHabits\logs."
    BinaryPathName = "`"$exe`""
    Credential = $credencial
    StartupType = "Automatic"
}
$postgres = @(Get-Service "postgresql*" -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Name)
if ($postgres.Count -gt 0) { $parametros.DependsOn = $postgres }  # só sobe depois do banco
New-Service @parametros | Out-Null
sc.exe config $nome start= delayed-auto | Out-Null
sc.exe failure $nome reset= 86400 actions= restart/10000/restart/30000/restart/60000 | Out-Null
sc.exe failureflag $nome 1 | Out-Null   # religa também quando sai com erro, não só quando trava

# 4) Seu usuário pode iniciar/parar/consultar o serviço sem ser administrador.
$sddl = (sc.exe sdshow $nome | Where-Object { $_ -match "^D:" }) -join ""
if ($sddl -notmatch [regex]::Escape($sid)) {
    $ace = "(A;;RPWPLCRCLOCCDT;;;$sid)"
    $novo = $sddl -replace "^D:", "D:$ace"
    sc.exe sdset $nome $novo | Out-Null
}

# 5) Sobe.
Start-Service $nome
(Get-Service $nome).WaitForStatus("Running", "00:00:30")
Write-Host "Serviço '$nome' rodando com $usuario (início automático, religa se cair)."
Write-Host "Teste: reinicie o PC e, sem fazer login, confira o 'Voltei' no Telegram."
