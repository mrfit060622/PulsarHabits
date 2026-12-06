# Aceite da C1.15 (ADR 0004): manda as frases de tests\roteador.json ao agente "roteador" no bridge real
# e mede o acerto (domínio e intenção). Meta: 90% no domínio+intenção.
# Uso: powershell -ExecutionPolicy Bypass -File scripts\testar-roteador.ps1
$ErrorActionPreference = "Stop"
$raiz = Split-Path $PSScriptRoot -Parent
$config = Get-Content "$env:LOCALAPPDATA\PulsarHabits\config.json" -Raw | ConvertFrom-Json
$url = if ($config.BRIDGE_URL) { $config.BRIDGE_URL.TrimEnd('/') } else { "http://127.0.0.1:8765" }
$casos = Get-Content (Join-Path $raiz "tests\roteador.json") -Raw -Encoding UTF8 | ConvertFrom-Json
$esquema = @{
    type = "object"; required = @("dominio", "intencao", "confianca")
    properties = @{
        dominio   = @{ enum = @("nutricao", "treino", "corpo", "ingles", "sistema", "geral") }
        intencao  = @{ enum = @("registro", "pergunta", "conversa") }
        confianca = @{ type = "number"; minimum = 0; maximum = 1 }
    }
}
$acertos = 0; $acertosDominio = 0; $i = 0
foreach ($c in $casos) {
    $i++
    $corpo = @{ agente = "roteador"; prompt = "Classifique a mensagem abaixo.`n`nMENSAGEM:`n" + $c.texto; esquema_json = $esquema; timeout_s = 60 } |
        ConvertTo-Json -Depth 10
    $r = Invoke-RestMethod "$url/v2/executar" -Method Post -ContentType "application/json; charset=utf-8" `
        -Headers @{ "X-Bridge-Token" = $config.BRIDGE_TOKEN } -Body ([Text.Encoding]::UTF8.GetBytes($corpo)) -TimeoutSec 120
    if (-not $r.ok) { Write-Host ("{0,2}. ERRO {1}: {2}" -f $i, $r.erro.tipo, $c.texto); continue }
    $okD = $r.json.dominio -eq $c.dominio
    $ok = $okD -and $r.json.intencao -eq $c.intencao
    if ($okD) { $acertosDominio++ }
    if ($ok) { $acertos++ }
    $marca = if ($ok) { "ok  " } elseif ($okD) { "meio" } else { "ERRO" }
    Write-Host ("{0,2}. {1} {2}/{3} ({4:0.00}) esperado {5}/{6} {7}ms: {8}" -f $i, $marca, $r.json.dominio, $r.json.intencao,
        $r.json.confianca, $c.dominio, $c.intencao, $r.duracao_ms, $c.texto)
}
$n = $casos.Count
Write-Host ("Domínio: {0}/{1} ({2:P0}). Domínio e intenção: {3}/{1} ({4:P0}). Meta: 90%." -f $acertosDominio, $n, ($acertosDominio / $n), $acertos, ($acertos / $n))
