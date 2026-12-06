# Backup e restauração

Como o backup funciona, como deixá-lo criptografado e como restaurar. Aceite da C1.12.

## O que é salvo, onde e por quanto tempo

| O quê | Onde (`BACKUP_DIR` = `G:\Meu Drive\PulsarHabits-backup`) | Quando |
|---|---|---|
| Banco (pg_dump) | `banco\sistema-yyyyMMdd-HHmm.7z` (criptografado) ou `.dump` (sem 7-Zip/senha) | toda noite, 2h30 (ou quando o PC ligar) |
| Fotos e mídia | `midia\midia-yyyyMM.7z`, um por mês, só com os arquivos novos | junto com o banco |
| Disco da nuvem fora | `%LOCALAPPDATA%\PulsarHabits\backup-reserva\banco\` (só o banco) | e chega um aviso |

- **Retenção do banco:** 7 diários e 4 semanais (o mais novo de cada semana anterior). Arquivos com outro nome, como os `.db` antigos do SQLite, não são apagados.
- **Teste mensal:** depois do backup, a cada 30 dias, o worker restaura o backup da noite num banco temporário (`sistema_teste_restauracao`), compara tabelas e linhas com o banco atual, avisa no Telegram e apaga o temporário. Se falhar, tenta de novo na noite seguinte.

## Preparar a criptografia (uma vez)

1. Instale o 7-Zip:
   ```powershell
   winget install --id 7zip.7zip -e
   ```
2. Rode o preparo (como o seu usuário, sem administrador):
   ```powershell
   powershell -ExecutionPolicy Bypass -File scripts\preparar-backup.ps1   # na pasta do repositório
   ```
   O `cmdkey` pede a senha do backup e a guarda no Gerenciador de Credenciais do Windows (credencial genérica `PulsarHabits-backup`). O script testa criptografar e abrir com essa senha, e confirma que uma senha errada é recusada.
3. **Guarde a senha fora deste PC** (gerenciador de senhas ou papel). Se o PC morrer, o Gerenciador de Credenciais vai junto, e sem a senha os `.7z` no Drive não abrem.

Use só letras sem acento, números e símbolos comuns na senha: ela passa pela entrada padrão do 7-Zip, e acentos podem mudar de codificação no caminho.

Enquanto o 7-Zip ou a senha faltarem, o backup continua saindo sem criptografia e o aviso da noite diz o que falta.

## Restaurar (passo a passo)

Use a senha de administrador do PostgreSQL ou a do `pulsar_app` (as duas estão no `config.json`, que fica fora do repositório).

1. **Escolha o arquivo** em `G:\Meu Drive\PulsarHabits-backup\banco\` (ou na reserva local).
2. **Se for `.7z`, extraia o `.dump`.** O 7-Zip pede a senha:
   ```powershell
   & "C:\Program Files\7-Zip\7z.exe" x "G:\Meu Drive\PulsarHabits-backup\banco\sistema-AAAAMMDD-HHMM.7z" -o"$env:TEMP\restauracao"
   ```
3. **Restaure num banco novo** (nunca por cima do atual sem antes conferir):
   ```powershell
   $bin = "C:\Program Files\PostgreSQL\18\bin"
   $env:PGPASSWORD = (Get-Content "$env:LOCALAPPDATA\PulsarHabits\config.json" -Raw | ConvertFrom-Json).POSTGRES_APP_PASSWORD
   & "$bin\psql.exe" -h 127.0.0.1 -U pulsar_app -d postgres -c "CREATE DATABASE sistema_restaurado"
   & "$bin\pg_restore.exe" --no-owner --no-privileges -h 127.0.0.1 -U pulsar_app -d sistema_restaurado "$env:TEMP\restauracao\sistema-AAAAMMDD-HHMM.dump"
   ```
4. **Confira as contagens** das tabelas no banco restaurado (por exemplo, `select count(*) from nutricao.refeicao`).
5. **Para usar o restaurado de verdade:**
   1. Pare o serviço: `Stop-Service PulsarHabits`.
   2. Renomeie o banco atual e o restaurado. Conecte como `postgres`:
      ```sql
      ALTER DATABASE pulsar_habits RENAME TO pulsar_habits_antigo;
      ALTER DATABASE sistema_restaurado RENAME TO pulsar_habits;
      ```
   3. Suba de novo: `Start-Service PulsarHabits`. As migrations que faltarem são aplicadas ao iniciar.
6. **Mídia:** extraia os `midia-yyyyMM.7z` dentro de `%LOCALAPPDATA%\PulsarHabits\midia` (cada um já traz a pasta `yyyy\MM`).
7. Apague o `.dump` extraído em `%TEMP%\restauracao`.

**Banco do zero (sem backup):** crie o banco vazio e suba o serviço. As migrations criam tudo ao iniciar.

## Restaurações feitas

| Data | O quê | Resultado |
|---|---|---|
| 06/12/2026 | `sistema-20261205-0230.dump` restaurado em `sistema_restauracao_manual` (passos 3 e 4) | `pg_restore` em 3 s, sem erro. 16 tabelas conferidas (`core`, `nutricao`, `corpo`, `treino`; o `ingles` ficou fora dessa conferência manual, o teste mensal confere todos) com as contagens de 05/12 (ex.: 100 mensagens enviadas, 6 refeições, 9 itens, 5 fotos). A 17ª, `core.rotina`, foi criada em 06/12, depois do backup. Banco temporário apagado. |
| 06/12/2026 | Banco do zero: script de todas as migrations aplicado num banco vazio | 20 tabelas, iguais às do banco atual; as 5 rotinas iniciais criadas. Banco temporário apagado. |
