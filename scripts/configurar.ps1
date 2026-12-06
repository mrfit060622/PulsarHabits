# Cria %LOCALAPPDATA%\PulsarHabits\config.json com token, chat_id e pasta de backup.
# O arquivo fica no seu perfil do Windows (só o seu usuário lê). Nunca vai para o git.
$ErrorActionPreference = "Stop"

$pasta = Join-Path $env:LOCALAPPDATA "PulsarHabits"
New-Item -ItemType Directory -Force -Path $pasta | Out-Null
$arquivo = Join-Path $pasta "config.json"

$tokenSeguro = Read-Host "Token do bot (BotFather)" -AsSecureString
$token = [Runtime.InteropServices.Marshal]::PtrToStringAuto([Runtime.InteropServices.Marshal]::SecureStringToBSTR($tokenSeguro))
$chatId = Read-Host "Seu chat_id (número)"
$backup = Read-Host "Pasta de backup sincronizada (ex.: G:\Meu Drive\PulsarHabits-backup) [Enter = sem backup]"

if ($backup) { New-Item -ItemType Directory -Force -Path $backup | Out-Null }

# Mantém o que já existe (senhas do PostgreSQL, token do bridge) e só atualiza estes campos.
$config = [ordered]@{}
if (Test-Path $arquivo) {
    (Get-Content $arquivo -Raw | ConvertFrom-Json).PSObject.Properties | ForEach-Object { $config[$_.Name] = $_.Value }
}
$config["TELEGRAM_TOKEN"] = $token
$config["CHAT_ID"] = $chatId
$config["BRIDGE_URL"] = "http://127.0.0.1:8765"
$config["BACKUP_DIR"] = $backup
if (-not $config["BRIDGE_TOKEN"]) {
    # segredo compartilhado entre worker e bridge (cabeçalho X-Bridge-Token)
    $bytes = New-Object byte[] 32
    [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
    $config["BRIDGE_TOKEN"] = [Convert]::ToBase64String($bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_')
}
$config | ConvertTo-Json | Set-Content -Path $arquivo -Encoding UTF8
Write-Host "Configuração gravada em $arquivo"

# Teste rápido do token
try {
    $me = Invoke-RestMethod "https://api.telegram.org/bot$token/getMe"
    Write-Host "Bot OK: @$($me.result.username)"
} catch {
    Write-Warning "Não consegui validar o token: $($_.Exception.Message)"
}
