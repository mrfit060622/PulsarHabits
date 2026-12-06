# Checklist do PC e monitoramento (C1.13)

O sistema roda neste PC. Esta lista é o que garante que ele fique ligado, volte sozinho e avise quando parar.

## Preparo do PC

| Item | Estado | Como conferir |
|---|---|---|
| Suspensão na tomada: nunca | ✔ conferido em 06/12 (plano "Equilibrado", CA = 0) | `powercfg /q SCHEME_CURRENT SUB_SLEEP STANDBYIDLE` |
| Hibernação na tomada: nunca | ✔ conferido em 06/12 (CA = 0) | `powercfg /q SCHEME_CURRENT SUB_SLEEP HIBERNATEIDLE` |
| Reinício do Windows Update fora das rotinas | ✔ horário ativo 18h–11h: reinício só entre 11h e 18h. Cobre 21h, 2h30 e 5h40; o lembrete das 12h pode atrasar num dia de atualização | Configurações → Windows Update → Opções avançadas → Horário ativo |
| BIOS "Restore on AC power loss" = Power On | ☐ **a conferir por você** (não dá para ler pelo Windows) | Entrar na BIOS/UEFI ao ligar (Del ou F2), em Power/APM |
| PostgreSQL, serviço `PulsarHabits` e tarefa do bridge sobem sem login | ✔ serviço automático (C1.11); bridge na tarefa com senha (ADR 0003) | Teste final: reiniciar o PC sem logar (fim do projeto) |

## Healthchecks.io (alerta por e-mail se o sistema parar)

O worker e o bridge mandam um sinal a cada 5 minutos. Se o sinal parar, o Healthchecks.io manda e-mail. A conta é gratuita e é sua: eu não crio contas.

1. Crie a conta em healthchecks.io.
2. Crie **dois checks**, `sistema-worker` e `sistema-bridge`, cada um com:
   - **Period:** 5 minutes;
   - **Grace:** 10 minutes (alerta em até 15 min, como pede o aceite).
3. Copie a **ping URL** de cada um (`https://hc-ping.com/…`). Ela funciona como senha: não cole em arquivo do repositório nem em chat.
4. Grave as URLs no `config.json`, que fica fora do repositório. No PowerShell, troque os dois textos entre aspas pelas URLs:
   ```powershell
   $arq = "$env:LOCALAPPDATA\PulsarHabits\config.json"
   $c = Get-Content $arq -Raw | ConvertFrom-Json
   $c | Add-Member -Force HEALTHCHECK_WORKER_URL "COLE_A_URL_DO_WORKER"
   $c | Add-Member -Force HEALTHCHECK_BRIDGE_URL "COLE_A_URL_DO_BRIDGE"
   $c | ConvertTo-Json | Set-Content $arq -Encoding UTF8
   ```
5. Reinicie os dois para lerem as URLs:
   ```powershell
   Restart-Service PulsarHabits
   ```
   ```powershell
   Stop-ScheduledTask "PulsarHabits - Bridge"; Start-ScheduledTask "PulsarHabits - Bridge"
   ```
6. Em uns 5 minutos, os dois checks ficam verdes no painel.

Como cada um avisa:
- **Worker:** só pinga se o banco responde. Com o worker de pé e o PostgreSQL fora, manda `/fail`, que alerta na hora.
- **Bridge:** quem pinga é o supervisor. Com o servidor sem responder ao `/health`, manda `/fail`.
- **PC desligado ou sem internet:** os pings param e o e-mail chega depois do período mais a tolerância.

**Aceite:** parar o worker (`Stop-Service PulsarHabits`) gera e-mail em até 15 min. Depois, `Start-Service PulsarHabits`.
