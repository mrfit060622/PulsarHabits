# Aceite da C2.08: manda as 20 frases de tests\treinei.json pelo mesmo caminho do /treinei
# (agente Treino no bridge real + validação do catálogo) e compara com o esperado. Meta: 20/20.
# Não mexe no worker em execução; usa o bridge e a config de %LOCALAPPDATA%\PulsarHabits\config.json.
# Uso: powershell -ExecutionPolicy Bypass -File scripts\testar-treinei.ps1
$ErrorActionPreference = "Stop"
$raiz = Split-Path $PSScriptRoot -Parent
$env:DOTNET_ENVIRONMENT = "Production"
dotnet run --project (Join-Path $raiz "src\PulsarHabits") -c Release -- --aceite-treinei (Join-Path $raiz "tests\treinei.json")
exit $LASTEXITCODE
