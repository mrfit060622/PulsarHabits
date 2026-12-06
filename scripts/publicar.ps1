# Testa, publica o worker em C:\PulsarHabits\app e prepara a venv do bridge.
$ErrorActionPreference = "Stop"
$raiz = Split-Path $PSScriptRoot -Parent
Set-Location $raiz

Write-Host "== Testes .NET"
dotnet test PulsarHabits.sln -c Release
if ($LASTEXITCODE -ne 0) { throw "Testes falharam; nada foi publicado." }

Write-Host "== Publicando worker"
$destino = "C:\PulsarHabits\app"
# Para o worker (senão os arquivos ficam travados). Serviço (C1.11) ou, antes dele, a tarefa agendada.
$servico = Get-Service PulsarHabits -ErrorAction SilentlyContinue
if ($servico) {
    if ($servico.Status -ne "Stopped") { Stop-Service PulsarHabits; $servico.WaitForStatus("Stopped", "00:00:30") }
} else {
    Get-ScheduledTask -TaskName "PulsarHabits - Worker" -ErrorAction SilentlyContinue | Stop-ScheduledTask -ErrorAction SilentlyContinue
    Start-Sleep -Seconds 3
}
dotnet publish src\PulsarHabits\PulsarHabits.csproj -c Release -o $destino
if ($LASTEXITCODE -ne 0) { throw "Publish falhou." }
if ($servico) { Start-Service PulsarHabits; Write-Host "Serviço PulsarHabits religado." }

Write-Host "== Bridge (venv)"
$venv = Join-Path $raiz "bridge\.venv"
if (-not (Test-Path $venv)) { py -3 -m venv $venv }  # "python" nesta máquina é o atalho da Microsoft Store
& "$venv\Scripts\python.exe" -m pip install -q -r bridge\requirements.txt pytest==9.2.0
# Pasta temporária própria: o "pytest-current" em %TEMP% às vezes fica travado e o pytest sai com erro na limpeza.
& "$venv\Scripts\python.exe" -m pytest -q bridge\tests --basetemp bridge\.pytest-tmp
if ($LASTEXITCODE -ne 0) { throw "Testes do bridge falharam." }

if ($servico) { Write-Host "Pronto. Worker publicado em $destino e rodando como serviço." }
else { Write-Host "Pronto. Worker em $destino. Para subir com o Windows: scripts\instalar-servico.ps1 (como administrador)." }
