# Fase 1 — Curto prazo

Esta fase tem duas partes:

- **Parte A — MVP de hoje (29 → 30/nov/2026, até as 3h):** uma fatia fina que funciona de ponta a ponta, rodando no seu PC.
- **Parte B — Evolução do MVP (dez/2026 a fev/2027):** as etapas completas, que endurecem e ampliam o que a Parte A entregou.

---

# Parte A — MVP de hoje (entrega até 3h de 30/11)

**Regra da noite:** funciona de ponta a ponta antes de ficar bonito. Tudo que não for essencial para usar amanhã cedo vai para a Parte B. Cada bloco tem horário-limite; estourou, corta o item marcado como *corte possível* e segue.

## A.1 O que entra e o que fica para depois

| Entra hoje | Fica para a Parte B |
|---|---|
| Bot no Telegram, só para o seu chat, com entrada durável e outbox | Serviço do Windows (hoje sobe pelo Agendador de Tarefas ao ligar) |
| Banco **SQLite** via EF Core (zero instalação; trocar por PostgreSQL é mudar o provider) | PostgreSQL (tarefa C1.02, primeira de dezembro) |
| Bridge `claude_sdk` com ajuste mínimo: `Read` liberado, `max_turns`, pasta dos agentes | Bridge v2 completo: sessão, JSON Schema, erros classificados, token |
| Foto de comida → itens, gramas, kcal e proteína com faixa → **Confirmar / Corrigir** → gravado | Porções habituais, conjunto de validação de 20 fotos |
| `/peso`, `/cintura`, foto do corpo com análise comparando com a anterior | Fluxo guiado de 3 poses, criptografia da mídia |
| Treino por texto livre ("supino 3x8 60") → séries gravadas | Plano de treino gerado, boxe detalhado, recordes |
| Metas simples: kcal e proteína calculadas no `/perfil` | Fases (déficit, manutenção, ganho) automáticas |
| **4 regras** de cobrança/alerta + limite de 4 por dia | As outras 8 regras e a escada de cobrança completa |
| Rotinas fixas 5h40, 12h e 21h, com recuperação simples ao ligar | Agendador com todas as políticas de recuperação |
| Backup noturno: cópia do `.db` + mídia para a pasta do Drive | 7-Zip criptografado, retenção, teste de restauração |
| — | Estudo (importação da planilha, `/estudar`, `/revisar`), relatórios semanal e mensal |

## A.2 Critério de entrega de hoje

- [x] Foto de comida enviada → estimativa com faixa → confirmada → aparece no `/hoje` (29/11)
- [x] Foto do corpo + peso + cintura gravados; a segunda foto recebe comparação com a primeira (29/11)
- [x] Treino por texto gravado e listado no `/treino` (30/11)
- [x] As 4 regras disparam com dados de teste e respeitam o limite diário (29/11, `MotorRegrasIntegracaoTests`)
- [ ] Reiniciar o PC → bot volta sozinho; mensagem enviada com ele desligado é processada ao voltar
- [x] Backup da noite gerado na pasta do Drive (29/11, recuperação ao ligar)

## A.3 Cronograma da noite

Trabalhe com o Claude Code no repositório; cada bloco traz o pedido pronto para colar.

### Bloco 0 — Preparação (19h30 → 19h50)
- [ ] Criar o bot no @BotFather e guardar o token; descobrir seu `chat_id`
- [ ] Repositório `PulsarHabits` com um projeto .NET 8 Worker, pastas por área, `appsettings` sem segredos (token em variável de ambiente)
- [ ] Copiar `Documents\Projetos\claude_sdk` para `bridge\`

> **Pedido ao Claude Code:** "Crie a solução PulsarHabits: um projeto .NET 8 Worker com EF Core SQLite e Serilog em arquivo, pastas Telegram, Nutricao, Corpo, Treino, Alertas, Rotinas, IA, Dados; e um projeto xUnit. Token do Telegram e chat_id vindos de variáveis de ambiente."

### Bloco 1 — Bridge mínimo (19h50 → 20h40)
- [ ] Novo endpoint `POST /v2/executar` mantendo o `/chat`: recebe `agente`, `prompt`, `contexto`, `arquivos` (caminhos de imagem), `max_turnos`
- [ ] `ClaudeAgentOptions` com `cwd` na pasta `agentes`, `allowed_tools=["Read"]` quando houver imagem, `max_turns` configurável, prompt do agente escolhido
- [ ] Resposta: texto do Claude (que deve ser JSON) + `ok`/`erro`; timeout de 180 s
- [ ] `agentes\CLAUDE.md` comum (português, nunca inventar número, responder só o JSON pedido, limites de saúde) + `nutricao.md` + `treino.md`

**Aceite:** `curl` com uma foto de prato devolve JSON com itens e kcal.
*Corte possível:* sem endpoint novo — usar o `/chat` com o caminho da imagem no prompt e `Read` liberado.

### Bloco 2 — Bot, banco, entrada e saída (20h40 → 21h40)
- [ ] Tabelas: `mensagem_entrada` (`update_id` único), `mensagem_saida`, `perfil`, `configuracao`, `alerta`
- [ ] *Long polling*: grava o update e só depois avança o `offset`; ignora outros chats; baixa fotos para `midia\` com hash
- [ ] Processador de pendentes (idempotente) e enviador do outbox com botões
- [ ] Cliente do bridge (`IAiEngine`): se o bridge falhar, a mensagem fica pendente e é reprocessada
- [ ] `/start`, `/ajuda`, `/pausa`

**Aceite:** mandar mensagem com o bridge desligado → ao ligar, ela é respondida.

### Pausa (21h40 → 22h00)

### Bloco 3 — Comida (22h00 → 23h00)
- [ ] `/perfil`: altura, peso, idade, dias de treino → meta de kcal (Mifflin-St Jeor × atividade − 20%, com piso) e proteína (1,6–2,2 g/kg); classe pura com teste
- [ ] Tabelas `refeicao` e `item_refeicao`
- [ ] Foto sem legenda → botões **Refeição** / **Corpo**
- [ ] Refeição → agente Nutrição → resposta com itens e faixas → **Confirmar** grava; **Corrigir** recebe texto e recalcula
- [ ] Refeição por texto ("almoço: arroz, feijão, frango 150 g")
- [ ] `/hoje`: kcal e proteína contra a meta

**Aceite:** duas refeições reais registradas e somadas no `/hoje`.

### Bloco 4 — Corpo (23h00 → 23h45)
- [ ] Tabelas `medida` e `foto_progresso`
- [ ] `/peso 92,4` e `/cintura 101`; média de 7 dias (classe pura com teste)
- [ ] Foto **Corpo** → agente Treino compara com a foto anterior + medidas → grava a análise; na primeira foto, só registra a base
- [ ] Protocolo na mensagem de resposta (mesma luz, pose, horário)

**Aceite:** primeira foto e medidas de hoje gravadas como base.
*Corte possível:* comparação de fotos vai para amanhã; hoje só grava.

### Bloco 5 — Treino (23h45 → 0h30)
- [ ] Tabelas `sessao_treino` e `serie`
- [ ] Texto livre ("supino 3x8 60kg, remada 4x10 50") → agente Treino → séries gravadas; "boxe 6 rounds" → sessão de boxe simples
- [ ] `/treino`: últimas sessões e volume da semana

**Aceite:** um treino real ou de teste registrado e listado.

### Bloco 6 — Regras e rotinas (0h30 → 1h30)
- [ ] Motor de regras mínimo: interface `IRegra`, limite de 4 proativas por dia, tempo de espera de 48 h por regra, domingo sem cobrança, rastro em `alerta`
- [ ] As 4 regras de hoje, com teste cada:

| Regra | Dispara quando |
|---|---|
| Treino perdido | Dia de treino sem registro até 8h |
| Refeição sem registro | Nenhum almoço registrado até 14h |
| Proteína baixa | Abaixo de 80% da meta em 3 dias seguidos |
| Perda rápida demais | Média de 7 dias caindo mais de 1% por semana (alerta de segurança) |

- [ ] Rotinas fixas: 5h40 lembrete de treino, 12h pedido de foto do almoço, 21h resumo do dia com cobranças pendentes
- [ ] Ao iniciar: se uma rotina do dia foi perdida, manda uma única mensagem de retomada
- [ ] Texto das cobranças gerado pelo agente do domínio a partir do evento e dos números

**Aceite:** com dados de teste, as 4 regras disparam uma vez cada e a 5ª mensagem do dia é segurada.
*Corte possível:* texto das regras por modelo fixo em vez da IA.

### Bloco 7 — Subir sozinho e backup (1h30 → 2h15)
- [ ] `dotnet publish`; Agendador de Tarefas do Windows: worker e bridge iniciam ao ligar o PC, reiniciando em falha
- [ ] Tarefa noturna (2h30): cópia do `.db` e de `midia\` para a pasta do Google Drive/OneDrive, com data no nome
- [ ] Windows sem suspensão; BIOS "Restore on AC power loss" (se der tempo)

**Aceite:** reiniciar o PC → bot avisa que voltou.

### Bloco 8 — Teste final e folga (2h15 → 3h00)
- [ ] Rodar os itens do critério de entrega (A.2) de ponta a ponta
- [ ] Anotar no fim deste arquivo o que ficou pendente
- [ ] Se sobrar tempo: importar só os cartões da planilha e um `/revisar` simples

**Atenção:** você sai às 7h. Se às 1h30 os blocos 0–5 estiverem prontos, vale encerrar com o Bloco 7 e deixar as regras (Bloco 6) para a noite seguinte — o registro de dados já funcionando é o que mais importa para amanhã.

## A.4 Dívida técnica assumida hoje (quitar na Parte B)
- SQLite → PostgreSQL (C1.02)
- Bridge mínimo → bridge v2 (C1.03–C1.05)
- Agendador de Tarefas → serviço do Windows (C1.11)
- Mídia sem criptografia (C2.13) e backup sem criptografia (C1.12) — manter a pasta do Drive privada até lá
- Só 4 regras, sem escada de cobrança (C3.08–C3.09)

---

# Parte B — Evolução do MVP (dez/2026 a fev/2027)

As tarefas abaixo continuam valendo. O que a Parte A já entregou em versão simples conta como ponto de partida: a tarefa correspondente vira "endurecer e completar", não "começar do zero".

**Critério de passagem da fase** (todos obrigatórios):

- [ ] 14 dias seguidos de uso, com pelo menos 1 refeição e 1 treino **ou** 1 revisão registrados por dia
- [ ] Fotos de comida e de progresso funcionando de ponta a ponta
- [ ] Alertas disparando certo (nenhum alerta com número errado nos 14 dias)
- [ ] Nenhuma perda de dado, inclusive após desligar o PC no meio do uso
- [ ] Backup restaurado com sucesso pelo menos uma vez
- [ ] Primeiro relatório mensal gerado com dados reais (1º de março)

**Ordem:** Etapa 1 → Etapa 2 → Etapa 3. Dentro da etapa, siga a numeração (as dependências estão nela).

---

## Etapa 1 — Fundação (dezembro/2026)

Meta da etapa: esqueleto robusto. Mensagem entra, é gravada, passa pela IA e a resposta sai, mesmo com quedas no caminho.

### C1.01 — Repositório e solução
- [ ] Repositório `PulsarHabits` no GitHub (privado), com a estrutura de pastas do README
- [ ] Projeto .NET 8 único (Worker Service + Minimal API) e projeto `PulsarHabits.Tests` (xUnit)
- [ ] Serilog com arquivo rotativo e id de correlação
- [ ] CI no GitHub Actions: restore, build e testes a cada PR

**Entregável:** solução compilando, um teste de exemplo, pipeline verde.
**Aceite:** PR aberto dispara o CI e ele passa; `dotnet run` sobe o worker e escreve log.

### C1.02 — Banco PostgreSQL e esquema `core` ✔ (02/12, ADR 0001)
- [x] PostgreSQL instalado como serviço do Windows, usuário próprio da aplicação (não o `postgres`). Versão 18.7, serviço `postgresql-18` automático, só `localhost`, banco `pulsar_habits` do usuário `pulsar_app`.
- [x] `DbContext` com EF Core + Npgsql, migrations (`Dados/Migrations`, aplicadas pelo worker ao iniciar), colunas em snake_case, `DateTime` sempre UTC.
- [x] Tabelas do esquema `core` (abaixo), mais `nutricao`, `corpo` e `treino`. Saíram da `configuracao`: `treino.exercicio` (exercícios incluídos) e `treino.registro_treinei` (um por `/treinei`; o `/desfazer` agora desfaz em sequência).
- [x] Dados do MVP importados com os mesmos ids (`PulsarHabits.exe --importar-sqlite`). Contagens conferidas tabela a tabela: 51 entradas, 75 saídas, 5 refeições, 3 medidas, 4 fotos, 4 séries, 1 exercício incluído. Cópia do SQLite em `%LOCALAPPDATA%\PulsarHabits\sqlite-ate-20261202`.
- [x] Backup com `pg_dump -Fc` (testado: 16 tabelas no arquivo). O teste de restauração completo fica na C1.12.
- [ ] Aceite: recriar um banco vazio só com `dotnet ef database update` (fazer junto do teste de restauração da C1.12).

| Tabela | Para quê |
|---|---|
| `configuracao` | Limites e metas ajustáveis (chave, valor, descrição) |
| `perfil` | Dados do usuário, fase atual (déficit, manutenção, ganho), tom por agente |
| `mensagem_entrada` | Cada `update` do Telegram: `update_id` único, tipo, texto, caminho da mídia, status (pendente, processada, erro), tentativas |
| `mensagem_saida` | Outbox: texto, botões, status (pendente, enviada, erro), tentativas, origem (resposta, alerta, rotina, relatório) |
| `rotina` | Nome, horário, dias, política de recuperação, ativa, última execução |
| `chamada_ia` | Agente, duração, sucesso, tipo de erro, id da sessão, id de correlação |
| `alerta` | Regra, prioridade, dados que dispararam (JSON), texto final, status, resposta do usuário |

**Aceite:** banco recriado do zero só com `dotnet ef database update`.

### C1.03 — Bridge v2: contrato ✔ (03/12)
Contrato congelado em `bridge/README.md`, exemplos em `bridge/exemplos/`. Diferenças do rascunho abaixo: `arquivos` (imagens) continua no contrato; tipos de erro a mais: `rede` (sem conexão), `auth` (token) e `invalido` (pedido mal formado); a resposta traz `turnos` e, quando houve nova tentativa pelo esquema, `corrigido`.

Definir e documentar (em `bridge/README.md`) o contrato, mantendo o `POST /chat` antigo para o PsyCortex.

```
POST /v2/executar        Header: X-Bridge-Token
{
  "agente": "nutricao",              // nome do arquivo em agentes/.claude/agents
  "prompt": "texto da tarefa",
  "contexto": { ... },               // dados montados pelo .NET
  "sessao_id": "opcional",           // retoma conversa
  "ferramentas": ["Read"],           // vazio = só texto
  "max_turnos": 4,
  "esquema_json": { ... },           // JSON Schema da resposta
  "timeout_s": 180
}

200 {
  "ok": true,
  "json": { ... },                   // validado contra o esquema
  "texto": "...",
  "sessao_id": "...",
  "duracao_ms": 12345
}

200 { "ok": false, "erro": { "tipo": "limite|timeout|login|esquema_invalido|interno", "mensagem": "..." } }

GET /health              rápido: processo vivo
GET /health/profundo     faz uma chamada mínima ao Claude (no máximo 1x por hora)
```

**Aceite:** contrato revisado e congelado; exemplos de requisição salvos em `bridge/exemplos/`.

### C1.04 — Bridge v2: implementação ✔ (03/12)
A partir de `Documents\Projetos\claude_sdk`:
- [x] `cwd` apontando para a pasta `agentes`, para os agentes e o `CLAUDE.md` serem carregados
- [x] Sessão: devolver `sessao_id` e aceitar retomada
- [x] Ferramentas e `max_turnos` por chamada; `Read` restrito à pasta de mídia temporária
- [x] Validação da resposta com JSON Schema; se inválida, uma nova tentativa pedindo correção; depois `esquema_invalido`
- [x] Semáforo: uma chamada por vez; fila com timeout
- [x] Classificação de erro (limite da assinatura, timeout, login expirado, interno)
- [x] Token no cabeçalho; escuta só em `127.0.0.1`
- [x] Log em arquivo; versões fixadas no `requirements.txt`
- [x] Testes (pytest) do roteamento de erros e da validação de esquema

**Aceite:** com o Claude Code logado, uma chamada com esquema devolve JSON válido; derrubando a rede, devolve `ok:false` com tipo correto em vez de travar.
- [x] Testado de verdade em 03/12: correção de inglês com esquema → JSON válido em 18 s; foto lida pelo `Read`; `Read` de `CLAUDE.md` negado pelo hook; sem token → 401. 40 testes pytest.
- [ ] Derrubar a rede de verdade e conferir `rede`/`timeout` (coberto por teste com erro simulado; falta o teste real).

### C1.05 — Bridge como serviço do Windows ✔ (03/12, ADR 0003)
Tarefa agendada na inicialização (sem login) + supervisor próprio no `claude_bridge.py`. Servidor morto volta em 13 s. O aceite com reinício do PC fica para o fim do projeto.
- [x] Serviço (NSSM ou equivalente) com reinício automático e execução com o seu usuário (onde o Claude Code está logado)

**Aceite:** reiniciar o PC sobe o bridge sozinho; `GET /health` responde sem login manual.

### C1.06 — Motor de IA no .NET ✔ (04/12)
Cada tarefa que devolve JSON manda o seu JSON Schema (`IA/Esquemas.cs`) e lê o campo `json` já conferido pelo bridge. Testes em `MotorIaTests` (bridge falso) e `EsquemasTests` (esquema e classe não divergem; achou `esforco_1a10`, que nunca era lido).
- [x] Interface `IAiEngine` (`ExecutarAsync(agente, prompt, contexto, opções) → ResultadoIa`)
- [x] `ClaudeBridgeEngine` (HTTP para o bridge) com timeout e retentativa só para `timeout`/`interno`
- [x] `limite` e `login` não retentam: a mensagem fica pendente e o usuário é avisado uma vez (uma vez por queda, `AvisoIa`)
- [x] Toda chamada registrada em `core.chamada_ia` (cada tentativa é uma linha; cancelada não conta como sucesso)

**Aceite:** teste de integração com bridge falso cobrindo os 5 tipos de erro.

### C1.07 — Bot Telegram com entrada durável ✔ (desde o MVP; conferido em 06/12)
- [ ] Biblioteca Telegram.Bot, *long polling*: o *long polling* existe, mas com cliente HTTP próprio (`TelegramApi`), sem a biblioteca. **Decisão pendente:** registrar em ADR ou trocar.
- [x] Só responde ao seu `chat_id` (configurado); outros são ignorados e logados (status `Ignorada`)
- [x] Para cada `update`: grava em `mensagem_entrada` (índice único em `update_id`) e **só depois** avança o `offset`
- [x] Fotos e arquivos baixados para a pasta de mídia, com hash SHA-256 e caminho no banco

**Aceite:** matar o processo entre o recebimento e a gravação não perde a mensagem; a mesma mensagem nunca é gravada duas vezes.

### C1.08 — Processador de entrada ✔ (06/12; falta o aceite real)
Esperas em `Telegram/Tentativas.cs`. Quem espera a IA volta junto, na ordem de chegada (`AlinharEsperaIa`). Mensagem que não precisa de IA (ex.: `/peso`) não fica presa atrás de quem espera a IA. Testes em `EntradaSaidaTests`.
- [x] Lê `mensagem_entrada` pendente em ordem, roteia para o handler e marca processada
- [x] Idempotente: reprocessar a mesma mensagem não duplica registros (tudo numa `SaveChanges`; falha descarta o contexto)
- [x] Erro → tentativas com espera crescente (15 s, 30 s, 60 s, 120 s); após 5, status `erro` e aviso ao usuário dizendo qual mensagem
- [ ] Aceite real: bridge parado, 2 ou 3 mensagens, bridge religado → respondidas na ordem

**Aceite:** com o bridge parado, mensagens ficam pendentes; ao subir o bridge, todas são processadas na ordem.

### C1.09 — Outbox de saída ✔ (06/12; falta o aceite real)
Rede fora, timeout ou 5xx pausam o envio inteiro (5 s, 10 s… até 5 min, sem desistir), para a ordem não se perder. 429 respeita o `retry_after`. 400/403/404 vão para erro na hora, sem 20 tentativas. Limite conhecido: se o Telegram recebeu a mensagem e a resposta se perdeu, ela é reenviada (duplicata rara).
- [x] Toda resposta, alerta ou rotina vira linha em `mensagem_saida` antes do envio
- [x] Enviador lê pendentes, envia, marca enviada; respeita o limite de envio do Telegram (~1 por segundo no mesmo chat, `retry_after` no 429)
- [x] Suporte a botões (inline keyboard) e imagem (`imagem_caminho`, `sendPhoto` com legenda; migration `SaidaImagem`)
- [ ] Aceite real: internet desligada, 3 mensagens, internet religada → as 3 chegam, na ordem, sem duplicar

**Aceite:** desligar a internet, gerar 3 mensagens, religar: as 3 chegam, nenhuma duplicada.

### C1.10 — Agendador próprio ✔ (06/12)
`core.rotina` (migration `RotinasNoBanco`) com as 5 rotinas; o agendador relê a cada minuto, então mudar horário ou desativar no banco vale sem reiniciar. O horário do inglês continua vindo do `/ingles horario`. Retomada em `Rotinas/Rotina.cs`; testes dos 4 casos em `RotinasTests`. O caso "semanal/mensal" entra com o relatório (C3.12), pela mesma regra do backup.
- [x] `BackgroundService` que acorda a cada minuto e executa rotinas vencidas de `core.rotina`
- [x] Política de recuperação por rotina, avaliada ao iniciar e a cada ciclo:

| Situação | Ação |
|---|---|
| Ainda faz sentido (ex.: revisão das 21h, PC ligou às 22h) | Executa agora |
| Passou da hora (ex.: lembrete das 5h40, PC ligou às 10h) | Converte em pergunta ("treinou hoje?") |
| Várias perdidas | Uma mensagem de retomada com o resumo |
| Resumo semanal / relatório mensal | Sempre executa, mesmo atrasado |

**Aceite:** testes puros da política para os 4 casos; simulação de PC desligado por 2 dias gera uma única mensagem de retomada.

### C1.11 — Worker como serviço do Windows ✔ (instalado em 06/12)
`scripts\instalar-servico.ps1` (como administrador): serviço "PulsarHabits" com o seu usuário, início automático atrasado depois do PostgreSQL, religa em 10 s / 30 s / 60 s, seu usuário pode parar e iniciar sem ser administrador (o `publicar.ps1` usa isso). A tarefa agendada do worker fica desativada; `-Remover` volta para ela. O bridge continua na tarefa (ADR 0003).
- [x] `UseWindowsService`, reinício automático em falha (10 s / 30 s / 60 s), sem depender de login. Falta ver o processo morto voltar (precisa de administrador para encerrar).
- [x] Ao iniciar: mensagem "voltei; fiquei fora das X às Y" + pendências. X = último sinal de vida (gravado a cada minuto). Queda de menos de 5 min sem pendência não avisa.

**Aceite:** reiniciar o PC → o bot avisa que voltou sem você logar no Windows.

### C1.12 — Backup e restauração ✔ (06/12; falta instalar o 7-Zip e cadastrar a senha)
Passo a passo e histórico em `docs/restauracao.md`. Preparo: `scripts\preparar-backup.ps1`. Sem 7-Zip ou sem senha, o backup sai como antes (sem criptografia) e o aviso da noite diz o que falta.
- [x] Tarefa noturna: `pg_dump` + pasta de mídia → 7-Zip AES-256 com senha do Credential Manager → pasta sincronizada (Google Drive ou OneDrive). Mídia num `.7z` por mês, atualizado com o que é novo.
- [x] Retenção: 7 diários e 4 semanais
- [x] Teste mensal automático: restaura num banco temporário, confere contagem de tabelas e avisa se falhar (todos os esquemas; `pulsar_app` ganhou CREATEDB)
- [x] Aceite: restauração manual de 05/12 feita e registrada em `docs/restauracao.md`; banco do zero só pelas migrations também conferido

**Aceite:** restauração manual completa feita uma vez e documentada em `docs/restauracao.md`.

### C1.13 — Monitoramento e preparo do PC ✔ (06/12; falta criar a conta no Healthchecks.io e conferir a BIOS)
Passo a passo em `docs/checklist-pc.md`.
- [x] Ping para Healthchecks.io a cada 5 min (worker e bridge); `/fail` quando o banco (worker) ou o `/health` (bridge) não responde; sem URL no `config.json`, fica desligado
- [x] Checklist: sem suspensão/hibernação na tomada e horário ativo 18h–11h conferidos; BIOS "Restore on AC power loss" fica com você

**Aceite:** desligar o worker gera e-mail de alerta em até 15 min.

### C1.14 — Comandos base ✔ (06/12; falta o aceite no Telegram)
- [x] `/start`, `/ajuda`, `/pausa 3d` (já existiam)
- [x] `/status`: worker, bridge (`/health`), última resposta e último erro da IA, filas, último backup e teste de restauração, proativas do dia, pausa e silêncio
- [x] `/silencio [3h | off]`: nada proativo, nem o resumo das 21h, até as 5h (ou pelo tempo dado). A `/pausa` é para dias e deixa o resumo
- [x] `/tom <geral|nutricao|treino|ingles|todos> leve|duro|padrao`: instrução de tom no fim do prompt da IA; lembretes fixos não mudam

**Aceite:** `/pausa 3d` suspende mensagens proativas por 3 dias e o sistema retoma sozinho.

### C1.15 — Agentes: base comum e roteador ✔ (06/12, ADR 0004)
- [x] Pasta `agentes/` com `CLAUDE.md` comum: português, nunca inventar número, limites de saúde, resposta no esquema JSON pedido; o tom vem do `/tom` (C1.14)
- [x] Agente `roteador` no Haiku (`model:` no cabeçalho do agente, lido pelo bridge): texto livre → `{dominio, intencao, confianca}` conferido pelo esquema `Roteamento`
- [x] Comandos, botões, registros sem barra, conversas em andamento e textos de até 3 palavras não passam pelo roteador
- [x] Refeição descrita vira rascunho do `/comi`; treino, peso ou cintura descritos recebem o comando pronto; o resto vai ao `geral` com o assunto e o tom do domínio
- [x] Aceite: 30/30 (100%) em `tests/roteador.json` pelo `scripts/testar-roteador.ps1` (06/12), cerca de 6 s por classificação

**Aceite:** 30 frases de teste roteadas com pelo menos 90% de acerto (conjunto salvo em `tests/roteador.json`).

### Checagem da Etapa 1
- [ ] Desligar o PC no meio de uma conversa → nada perdido, retomada correta
- [ ] Derrubar o bridge → mensagens pendentes, reprocessadas ao voltar
- [ ] Restore de backup feito
- [ ] CI verde, nenhum segredo no repositório

---

## Etapa 2 — Corpo, treino e comida (janeiro/2027)

Meta da etapa: tudo que é corpo vira dado. Foto de comida estima energia e macros, foto do corpo mostra evolução, treino e medidas registrados.

### C2.01 — Esquemas `nutricao`, `corpo`, `treino`

| Esquema | Tabelas |
|---|---|
| `nutricao` | `refeicao` (data, tipo, foto, confirmada), `item_refeicao` (alimento, gramas, kcal, proteína, carbo, gordura, mínimo e máximo, origem: foto/texto/corrigido), `porcao_habitual` (alimento, gramas típicas), `meta_diaria` (fase, kcal, proteína, vigência) |
| `corpo` | `medida` (data, peso, cintura, outras), `foto_progresso` (data, pose, arquivo, análise JSON, medida ligada) |
| `treino` | `exercicio` (nome, grupo muscular), `plano` (semana, dias, sessões), `sessao` (tipo, duração, esforço 1–10, planejada/extra), `serie` (exercício, carga, repetições), `boxe_sessao` (rounds, tempo, foco), `recorde` (exercício, carga, repetições, 1RM estimado, data) |
| `core` | `checkin` (sono, energia 1–5, dor ou lesão) |

**Aceite:** migrations aplicadas; seed com exercícios base e grupos musculares.

### C2.02 — Perfil inicial e metas ✔ (06/12; falta você refazer o perfil pela conversa)
- [x] `/perfil` conversacional (`/perfil novo`): altura, peso, cintura (pode pular), idade, dias livres para musculação, onde treina (botões). "cancelar" para no meio sem mudar nada. A forma de uma linha (`/perfil 178 95 33 4`) continua
- [x] Classe pura `CalculadoraMetas`: Mifflin-St Jeor × fator de atividade, déficit de 20%, proteína 1,8 g/kg (meio da faixa 1,6–2,2), **piso de calorias** = taxa basal ou o valor de `/perfil piso 1900` (1200 a 4000)
- [x] Fase inicial = déficit (recomposição)
- [x] Cada meta nova vai para `nutricao.meta_diaria` (vigente desde, kcal, proteína, gasto, TMB, piso), migration `MetaDiaria`. A meta que já existia é anterior à tabela: o histórico começa no próximo `/perfil`

**Aceite:** testes da calculadora com casos conhecidos; metas gravadas em `meta_diaria`.

### C2.03 — Agente Nutrição
- [ ] `agentes/.claude/agents/nutricao.md`: identifica alimentos, estima gramas com faixa, calcula macros, usa porções habituais recebidas no contexto
- [ ] Esquema de resposta: `{itens:[{alimento, gramas_min, gramas_max, kcal_min, kcal_max, proteina_g, carbo_g, gordura_g}], observacoes, confianca}`

**Aceite:** responde no esquema para 10 fotos de teste.

### C2.04 — Fluxo de foto de comida
- [ ] Foto recebida → pergunta com botões se não houver legenda: "Refeição" ou "Progresso"
- [ ] Refeição → agente Nutrição → mensagem com itens, faixa de kcal e proteína, botões **Confirmar** e **Corrigir**
- [x] Corrigir → texto livre ("arroz era 150 g") → recálculo → item que mudou 10% ou mais vira `corrigido`; ao Confirmar, atualiza `nutricao.porcao_habitual` (média com o histórico), que entra no contexto das próximas estimativas. `/porcoes` lista e remove (06/12, migration `PorcaoHabitual`)
- [ ] Mídia temporária descriptografada só durante a chamada e apagada depois

**Aceite:** do envio da foto à refeição gravada em menos de 2 min; correção reflete nas próximas estimativas do mesmo alimento.

### C2.05 — Refeição por texto
- [ ] "almoço: arroz, feijão, 150 g de frango" → mesmo fluxo, sem foto

### C2.06 — `/hoje`
- [ ] Totais do dia contra a meta: kcal, proteína, refeições registradas

### C2.07 — Conjunto de validação de fotos
- [ ] 20 refeições suas, pesadas na balança, com foto, em `tests/fotos_validacao/` (fora do git se preferir, com manifesto)
- [ ] Script `avaliar-fotos` que roda o agente nas 20 e calcula erro médio de kcal e de proteína
- [ ] Resultado anotado em `docs/precisao-fotos.md` a cada mudança de prompt

**Aceite:** baseline medido e registrado. Nenhuma mudança de prompt entra se piorar o erro.

### C2.08 — Registro de treino por texto
- [x] "supino 3x8 60kg, remada 4x10 50" → agente Treino → séries gravadas (nome fora do padrão volta corrigido para confirmar)
- [x] Classe pura `RecordePessoal` (1RM estimado pela fórmula de Epley) marca recorde automaticamente (`treino.recorde`, `/recordes`)
- [x] Aceite: `scripts	estar-treinei.ps1` (20 frases de `tests	reinei.json`) → 20/20 em 06/12

**Aceite:** 20 frases de teste interpretadas corretamente; recorde detectado em teste.

### C2.09 — Boxe
- [x] Registro de sessão de boxe: rounds, tempo de round, foco (técnica, saco, sparring), esforço (`treino.boxe_sessao`, botões para o que faltar, `/boxe`)

### C2.10 — Plano de treino
- [x] Agente Treino gera plano semanal a partir do perfil: boxe + musculação 3–4x, cada grupo 2x por semana, pelo menos 10 séries semanais por grupo, progressão de carga
- [x] `/treino` mostra o treino do dia; o plano fica gravado e versionado (`treino.plano`, `/plano`, `/plano novo`)

**Aceite:** plano gerado respeita as regras (validadas por teste puro sobre o JSON do plano).

### C2.11 — Medidas
- [ ] `/peso 92,4`, `/cintura 101`
- [ ] Classe pura `MediaMovel` (7 dias) e ritmo semanal em % do peso

### C2.12 — Fotos de progresso
- [ ] Fluxo guiado a cada 14 dias: frente, lado, costas, com o protocolo (sábado, ao acordar, mesma luz, mesma roupa, câmera na altura do umbigo)
- [ ] Peso e cintura pedidos no mesmo fluxo
- [ ] Agente Treino compara com as fotos anteriores e as medidas → `{mudancas_visiveis[], o_que_os_numeros_mostram, confianca}`; nunca estima % de gordura

**Aceite:** duas séries de fotos comparadas, análise gravada em `foto_progresso`.

### C2.13 — Proteção da mídia
- [ ] Arquivos da pasta de mídia criptografados (AES) com chave no Credential Manager
- [ ] Bridge recebe cópia temporária descriptografada, apagada após a chamada

**Aceite:** abrir a pasta de mídia sem o sistema não mostra nenhuma foto legível.

### C2.14 — Rotinas da etapa
- [ ] 5h40 (seg–sáb): lembrete do treino do dia
- [ ] 12h (seg–sáb): pedido de foto do almoço
- [ ] Sábado ao acordar: pesagem; a cada 14 dias: fotos de progresso

### Checagem da Etapa 2
- [ ] 7 dias seguidos registrando comida, treino e peso
- [ ] Erro da estimativa de fotos medido e anotado
- [ ] Nenhuma foto legível fora do sistema

---

## Etapa 3 — Estudo, alertas e relatórios (fevereiro/2027)

Meta da etapa: estudo migrado da planilha com o método simplificado; mensagens geradas a partir dos dados; primeiro relatório mensal.

### C3.01 — Esquema `estudo`

| Tabela | Conteúdo |
|---|---|
| `tema` | ID (`ENG-01`), frente, nome, conceito, fase, prioridade, estado, evidência, erros recorrentes |
| `tema_prerequisito` | Relação tema → pré-requisito |
| `cartao` | ID (`C-01`), tema, pergunta, resposta, idioma, intervalo, próxima revisão |
| `revisao_cartao` | Histórico: cartão, data, Lembrei/Esqueci |
| `sessao_estudo` | Data, minutos, tema, estado antes/depois, evidência, erros, ação, log |
| `acao_trabalho` | ID (`AT-01`), tema, ação, onde, prazo, status, resultado |
| `fase` | Cronograma: fase, início, fim, entregas, pronto quando, status |
| `historico_estado` | Toda mudança de estado de um tema, com evidência |

### C3.02 — Importador da planilha
- [ ] Lê `Plano de Evolucao\estudo\Controle de Evolucao.xlsx` (ClosedXML) e grava numa transação única
- [ ] Conversão de nível: 0 → Não comecei; 1–2 → Entendo; 3–4 → Aplico; 5 → Domino
- [ ] Pré-requisitos do texto viram relação; logs `sessoes\*.md` importados em `sessao_estudo.log`
- [ ] Conferência: contagem por aba e lista de cartões vencidos iguais nos dois lados; divergência = nada gravado
- [ ] Planilha original copiada para `bkp\` como somente leitura

**Aceite:** importação roda duas vezes sem duplicar (idempotente) e o relatório de conferência bate.

### C3.03 — Regras de estudo em C#
Classes puras com os casos de `scripts/tests` do Núcleo portados para xUnit:
- [ ] Repetição espaçada: intervalos 1, 3, 7, 16, 35; **Lembrei** avança um passo; **Esqueci** volta para 1 dia
- [ ] Próximo conceito: fase atual; pré-requisitos em Aplico ou mais; menor estado; Essencial > Importante > Complementar
- [ ] 3 sessões sem mudar de estado → sinal de "mudar abordagem"
- [ ] Domino que erra cartão → volta para Aplico
- [ ] Estado só sobe com evidência (validação obrigatória)

### C3.04 — Agentes Professor e Revisor
- [ ] `professor.md`: os 3 passos (Aprender, Praticar, Provar), uma pergunta por mensagem, exemplos do trabalho; ao final devolve `{tema, estado_proposto, evidencia, erros, acao_trabalho, cartoes[]}`
- [ ] `revisor.md`: avalia a resposta de um cartão contra a resposta esperada e explica a diferença; também redige o relatório de estudo
- [ ] `CLAUDE.md` do estudo com o método simplificado (a partir do Núcleo, sem scripts e sem Excel)

### C3.05 — `/estudar`
- [ ] Sessão multi-mensagem usando `sessao_id` do bridge; encerra com gravação da sessão, estado, evidência, ação e cartões
- [ ] Interrompida no meio → retomável na próxima mensagem

### C3.06 — `/revisar`
- [ ] Um cartão por vez; você responde; o Revisor compara; botões **Lembrei** e **Esqueci**; próximo cartão
- [ ] Quarta e quinta: no máximo 5 cartões

### C3.07 — Exportação semanal
- [ ] `.xlsx` com abas Temas, Cartões, Sessões, Ações, Cronograma, gerado no domingo na pasta de exportação

### C3.08 — Motor de regras
- [ ] Interface `IRegra { Avaliar(DadosAvaliacao) → IEnumerable<Evento> }`
- [ ] Avaliação a cada registro novo e nos horários das rotinas
- [ ] Prioridade, tempo de espera por regra (padrão 48 h), deduplicação, **limite de 4 proativas por dia**, domingo sem cobrança; alerta de segurança fura o limite
- [ ] Rastro em `core.alerta`: regra, dados (JSON), texto, resposta

**Aceite:** testes do motor (limite, espera, prioridade, domingo).

### C3.09 — As 12 regras do MVP
Limites em `core.configuracao`. Cada regra com testes com dados fictícios.

| Regra | Dispara quando | Tipo |
|---|---|---|
| Treino perdido | Treino planejado sem registro até as 8h | Cobrança (escada) |
| Proteína baixa | Abaixo de 80% da meta por 3 dias seguidos | Alerta |
| Calorias fora da fase | Média de 3 dias acima de 15% da meta no déficit | Alerta |
| Peso parado | Média de 7 dias sem queda por 2 semanas no déficit | Ajuste de calorias |
| Perda rápida demais | Mais de 1% do peso por semana, 2 semanas seguidas | Segurança |
| Carga caindo | Carga menor no mesmo exercício em 2 sessões seguidas | Alerta |
| Foto de progresso | 14 dias desde a última | Lembrete |
| Refeição sem registro | Almoço sem registro até as 14h | Lembrete |
| Cartões acumulados | Mais de 15 vencidos | Cobrança |
| Estudo parado | 3 dias úteis sem revisão | Cobrança (escada) |
| Recorde e metas batidas | Recorde de carga, semana de proteína na meta, estado subiu | Parabéns |
| Dor ou lesão relatada | Dor citada no check-in ou no treino | Segurança |

Escada de cobrança: 1ª falha = lembrete neutro; 2ª na semana = cobrança direta com o número; 3ª = o Orquestrador aponta o padrão e propõe reduzir a meta.

### C3.10 — Redação das mensagens
- [ ] Evento + dados → agente do domínio → texto no tom configurado; o texto não pode conter número que não esteja nos dados (validação simples por regex dos números)

### C3.11 — Rotinas da etapa
- [ ] 21h (seg–sáb): revisão + check-in de 3 perguntas (treinou, comeu no plano, estudou)
- [ ] Domingo 19h: resumo semanal com gráfico (ScottPlot → PNG): peso (média de 7 dias), proteína, treinos, estudo

### C3.12 — Relatório mensal v1
- [ ] Snapshot mensal: `relatorio.relatorio_mes`, `relatorio.nivel_habilidade_mes`
- [ ] Classe pura `CalculadoraNivel` (0–10) por área:
  - **Estudo:** estado do tema (Não comecei 0–2, Entendo 3–4, Aplico 5–7, Domino 8–10), ajustado por acerto dos cartões e recência da evidência; autoavaliação inicial marcada como "estimativa"
  - **Treino:** carga relativa ao peso corporal (padrões de força), progressão no mês, volume semanal por grupo, aderência ao plano, boxe
  - **Físico:** média de peso, cintura, relação cintura-altura, ritmo de mudança na fase, proteína média, análise das fotos
- [ ] Padrões por consultas SQL (dia da semana, antes/depois, média do mês)
- [ ] Gatilhos de bronca mensal: aderência < 70%; nível geral caiu; > 7 dias sem revisão; meta do mês anterior não cumprida; peso e cintura parados o mês todo no déficit; < 50% dos dias com registro
- [ ] Agente `analista`: recebe números, padrões e gatilhos e devolve JSON com: o que mudou, padrões, comparação com referência, até 3 pontos a melhorar, até 3 dicas, bronca (se houver), até 3 metas
- [ ] Ficha por área em HTML → PNG (Playwright) no estilo da autoavaliação: barras 0–10, verde 7+, amarelo 4–6, vermelho 0–3, ▲▼ contra o mês anterior, marcas "estimativa" e "em treino"
- [ ] Metas aceitas com um botão viram regras de alerta do mês
- [ ] Execução no dia 1 às 20h (domingo → segunda)

**Aceite:** relatório de fevereiro gerado em 1º de março com dados reais das três áreas.

### C3.13 — Referências científicas
- [ ] Tabela `relatorio.referencia` (área, métrica, faixa, fonte, link)
- [ ] Faixas de partida a confirmar em fonte primária antes de usar: retenção de cartões 85–90%; ≥ 10 séries semanais por grupo; cada grupo 2x/semana; relação cintura-altura < 0,5; perda de 0,5–1% do peso por semana no déficit; proteína 1,6–2,2 g/kg/dia; padrões de força por peso corporal
- [ ] Relatório cita a fonte de cada comparação

### Checagem da Etapa 3
- [ ] Planilha importada e conferida; Núcleo antigo arquivado
- [ ] 12 regras com testes verdes
- [ ] Uma semana com alertas reais revisados um a um (nenhum número errado)

---

## Checagem de passagem da Fase 1

- [ ] Todos os itens do critério de passagem (topo deste arquivo)
- [ ] ADRs escritos para: bridge v2, outbox, agendador próprio, método de estudo simplificado, cálculo de nível
- [ ] README do repositório em inglês descrevendo arquitetura e decisões
- [ ] Lista de ajustes para a Fase 2 a partir do uso real (regras ignoradas, regras úteis, atrito no registro)

---

## Registro da noite de 29→30/11/2026 (Parte A)

### Validado
- Testes: 42 .NET + 4 bridge verdes (`scripts\publicar.ps1`). Worker publicado em `C:\PulsarHabits\app`.
- Bridge com o login real do Claude Code: `POST /v2/executar` (`geral`) ok em ~7 s; foto de comida (`nutricao`) e de corpo (`treino`) ok com `Read`.
- Telegram (bot privado): `/perfil` com altura, peso, idade e dias de treino (gasto, meta de kcal e proteína conferidos à mão), foto do prato → Confirmar → `/hoje`, `/peso`, `/cintura`, foto do corpo (base + comparação), resumo das 21h no horário.
- Entrada durável: mensagem enviada antes do worker existir e durante as reinicializações foi processada ao voltar.
- Agente de nutrição recusou uma foto que não era comida sem gravar refeição.
- Regras: teste de integração em SQLite em memória — as 4 disparam; limite de 4/dia; excedente pendente para o resumo; segurança fura limite, pausa e domingo; espera de 48 h.
- Backup: `G:\Meu Drive\PulsarHabits-backup\banco\sistema-20261129-2037.db`.

### Corrigido nesta noite
- Foto do corpo no mesmo dia não comparava com a anterior (filtro `DiaLocal < hoje`) → compara com a mais recente.
- Legenda `/corpo` (com barra) ia para nutrição → aceita `/corpo`, `Corpo`, `progresso`.
- `/cintura 108cm` era recusado → números aceitam `cm`/`kg` junto.

### Pendente (fazer em momento oportuno)
Lista viva das validações e pendências: `docs/validacao-e-pendencias.md`.
- [ ] Validar no Telegram: `/treino` (o `/treinei` foi validado em 30/11), botão **Corrigir** de uma refeição, `/comi`, `/pausa`.
- [ ] Reiniciar o PC → "Voltei"; mandar mensagem com o PC desligado e conferir o processamento. **Adiado pelo usuário (02/12) para o fim do projeto**; tarefas instaladas em 30/11 e "Voltei" já visto a cada reinício do worker.
- [ ] Windows sem suspensão (`powercfg /change standby-timeout-ac 0`); BIOS "Restore on AC power loss".
- [x] Backup das 2h30 de 30/11 rodou sozinho com 7 arquivos de mídia novos.
- [x] Média de 7 dias conta cada pesagem → resolvido em 02/12: vale a última pesagem do dia (ver "Mensagens que ajudam").
- [x] Resumo das 21h diz "sábado é obrigatório" todo dia → resolvido em 02/12: só na sexta.
- [x] Recusar foto do corpo duplicada → resolvido em 02/12 (Onda 3).
- [ ] `MotorRegras` mistura o relógio injetado com `DateTime.UtcNow` (espera de 48 h e outbox): passar um relógio único para facilitar testes.
- [ ] `scripts\publicar.ps1` usa `python -m venv`; nesta máquina `python` é o atalho da Microsoft Store → usar `py -3`.
- [ ] Ideia (não planejada): `/sugerir` refeição com base no que falta de kcal e proteína no dia — avaliar para a Parte B.
- [ ] Proteína calculada sobre o peso total (decisão atual); avaliar peso-alvo quando revisar metas.

### Corrigido em 30/11 (manhã)
- "Treinei rosca martelo…" sem barra ia para o agente `geral`, que respondia "Treino registrado" sem gravar nada → frases que começam com "treinei"/"comi" viram o comando (exceto durante um "Corrigir"); `agentes/CLAUDE.md` proíbe a IA de dizer que registrou algo.
- Agendador de Tarefas instalado: backup das 2h30 e lembrete das 5h40 rodaram sozinhos em 30/11.
- Treino por **dia**, não por exercício (pedido do usuário): vários `/treinei` no mesmo dia somam numa sessão só. A resposta do `/treinei` e o `/treino` mostram o total do dia (exercícios, séries, volume = séries × reps × carga, por grupo) e comparam com o treino anterior mais recente que tenha grupos em comum, só nesses grupos. Regra pura em `Treino/ResumoTreino.cs`, testes em `ResumoTreinoTests` (55 testes verdes).
- Carga é sempre o **total** levantado (decisão do usuário em 30/11): ele soma os dois lados antes de informar (rosca martelo 2×12 kg → `24kg`). O agente `treino` usa o número como foi escrito e, se vier "por lado", registra como total e avisa para reenviar com a soma. Volume compara bem o mesmo exercício ao longo do tempo; não compare volume entre exercícios diferentes.
- Resumo de treino mostra a **carga informada** de cada exercício (`• rosca scott: 4x10 · 30 kg`), agrupado por grupo muscular, e não o volume (pedido do usuário em 30/11). A comparação com o treino anterior fica em séries por grupo; o volume continua calculado internamente para uso futuro (relatório mensal).
- **Exercícios padronizados** (pedido do usuário em 30/11): catálogo de 84 exercícios em 9 grupos em `Treino/CatalogoExercicios.cs` (exercício novo = uma linha). O `/treinei` só grava se o nome escrito for exatamente o padrão (ignorando maiúsculas, acentos e espaços); senão não grava nada e devolve o comando completo corrigido para colar e enviar, com alternativas quando há dúvida e as opções do grupo quando o exercício não está no catálogo. A IA só aponta o código provável; a conferência é regra pura (`Treino/ValidacaoTreino.cs`, testes em `ValidacaoTreinoTests`, 67 testes verdes). Grupo gravado vem do catálogo. Novo comando `/exercicios [grupo]`.
  - Dados de 30/11 padronizados no banco: "rosca scott na máquina" → Rosca Scott máquina; "rosca alternada" → Rosca alternada halteres. "tríceps polia" → Tríceps barra polia.
- **Incluir exercício** (pedido do usuário em 30/11): `/exercicios incluir <nome>[, grupo]`. O grupo é deduzido pelo nome ("tríceps…" → triceps, "rosca…" → biceps, "elevação pélvica…" → gluteos); se não der, o bot pede o grupo. Recusa nome repetido (ignorando acento e caixa). O exercício incluído vale na hora para o `/treinei`, o `/exercicios` e o agente. Quando um exercício não está no catálogo, o `/treinei` já mostra o comando pronto para incluir. Regra pura em `Treino/InclusaoExercicio.cs` (82 testes verdes). Comandos aceitam acento (`/exercícios`).
  - Dívida: os incluídos ficam na tabela `configuracao` (chave `exercicio:<codigo>`) porque o `EnsureCreated` não cria tabela nova em banco existente. Mover para `treino.exercicio` na migração para PostgreSQL (C1.02/C2.01). Ainda não há `/exercicios remover`.

### Melhorias de uso (02/12, Onda 1)
Diagnóstico pelo banco: depois do primeiro dia o uso caiu (2 refeições, 1 treino, peso só em 29/11). O sistema funcionava; registrar dava trabalho demais.
- **Teclado fixo** no Telegram: 📷 Refeição · ⚖️ Peso · 🏋️ Treino · 📊 Hoje. Vai junto de toda mensagem sem botões inline; tocar abandona um "Corrigir" pendente.
- **Peso em um toque:** `/peso` (ou o botão) mostra 9 valores em volta do último peso, de 0,2 em 0,2 kg. Clique repetido no mesmo valor em 10 min não duplica. "peso 94,3" e "cintura 107" sem barra também registram; "peso está subindo?" continua indo para a conversa.
- **Bom-dia** (5h40, ou atrasado até 12h): junta o treino (se for dia de treino e ainda não treinou) e o peso com botões (se ainda não pesou). Aos sábados destaca a pesagem. Não manda nada se não houver o que pedir; conta no limite de 4 mensagens por dia.
- **Repetir refeição:** o botão Refeição lista as 5 refeições confirmadas mais recentes dos últimos 30 dias, sem repetir a mesma combinação. O toque cria um rascunho com Confirmar/Corrigir/Descartar, sem chamar a IA.
- **Repetir treino:** o `/treino` traz o último dia em formato `treinei ...`, pronto para copiar, ajustar as cargas e enviar.
- **Foto sem comida** (ex.: foto do corpo sem legenda que caiu em Refeição): a resposta traz o botão "É foto do corpo".
- **"digitando…"** no Telegram enquanto a mensagem é processada (a IA leva de 5 a 20 s).
- **Texto limpo:** o outbox remove markdown (`**`, crases, `#`, `-` de lista vira `•`) e o `\r` do Windows. O agente foi instruído a responder em texto puro e curto. O resumo das 21h só lembra a pesagem de sábado na sexta.
- Testes em `UsabilidadeTests` (112 testes verdes).
- [ ] Validar no Telegram: teclado, peso por botão, repetir refeição e bom-dia de amanhã.

### Mensagens que ajudam (02/12, Onda 2)
- **Progressão de força por exercício:** a melhor série do dia é comparada com a melhor da última vez que o mesmo exercício foi feito, mesmo que tenha sido há semanas. A força é estimada pela fórmula de Epley (carga × (1 + reps/30)), então mais carga ou mais repetições contam como subida. Variação abaixo de 1% conta como "manteve". O texto mostra a carga informada (`↑ Rosca Scott máquina: 30 kg x10 → 32,5 kg x10 (30/11)`) e um placar `Placar: 2 ↑ · 1 = · 0 ↓`. Exercício sem carga fica de fora. Aparece no `/treinei` e no dia mais recente do `/treino`. Regra pura em `Treino/Progressao.cs`.
- **Resumo das 21h reescrito** (`Rotinas/ResumoNoite.cs`, regra pura):
  - comida contra a meta e o que comer para fechar a proteína (frango, whey ou ovos);
  - abaixo de 20 g de falta não sugere nada, porque está dentro do erro da foto; acima de 90 g orienta para o dia seguinte;
  - aviso quando passa mais de 10% da meta de calorias;
  - treino do dia com os grupos, ou "descanso"/"era dia de treino";
  - média de peso de 7 dias e a variação na semana;
  - sequência de dias seguidos com algum registro;
  - pontos de atenção e o lembrete de sábado só na sexta.
- **Bom-dia contextual:** em dia de treino cita o último treino ("Último treino: 30/11 (biceps, triceps, boxe). Meta: bater a carga ou as repetições da última vez.").
- Testes em `MensagensUteisTests` (128 testes verdes).
- [x] Média de 7 dias com uma pesagem por dia, a última do dia (decisão do usuário em 02/12). Vale para /peso, resumo das 21h e alerta de perda rápida. 129 testes verdes.

### Confiança nos dados (02/12, Onda 3)
- **Foto do corpo repetida:** a mesma imagem (mesmo SHA-256 do arquivo) mandada de novo é recusada antes de chamar a IA, com o aviso "já foi registrada em dd/MM". Só pega arquivo idêntico, como reenvio ou encaminhamento. Uma foto nova da mesma pose tem outro hash e passa normalmente.
- **`/desfazer`:** mostra o registro mais recente dos últimos 3 dias e só apaga depois do botão "Sim, apagar". Funciona para refeição confirmada, peso, cintura, foto do corpo e treino.
  - Refeição vira "descartada": fica no histórico e sai das contas. Foto do corpo sai da comparação, mas o arquivo continua guardado.
  - Treino: desfaz só o **último** `/treinei`. Se ele criou a sessão do dia, a sessão é removida; se somou a uma sessão existente, as séries, os rounds de boxe e o texto voltam ao que eram antes.
  - Como as séries não têm horário próprio, o último `/treinei` fica na tabela `configuracao` (chave `ultimo_treinei`). Dívida: virar coluna ou tabela na migração para PostgreSQL.
  - Um botão antigo não desfaz um `/treinei` mais novo, e um clique repetido não apaga duas vezes.
- Testes de integração em `DesfazerTests` (SQLite em memória), 136 testes verdes.
- [ ] Validar no Telegram: `/desfazer` depois de um peso e depois de um `/treinei`.

### Trilha de inglês (02/12, ADR 0002)
Antecipada da Fase 2 por decisão do usuário: o inglês é a prioridade, 30 min por dia.
- [x] Esquema `ingles` (`licao`, `cartao`, `revisao_cartao`) e perfil com horário e nível. Migration `Ingles`.
- [x] Agente `agentes/agents/ingles.md` com duas tarefas:
  - `gerar_licao`: tema de trabalho em tecnologia que não repete os anteriores, 5 termos novos, leitura do tamanho do nível, 3 perguntas, escrita e dica;
  - `corrigir`: nota de 0 a 10, ajustes com explicação, texto corrigido e até 3 cartões tirados dos erros.
  - Testado de verdade em 02/12: "Code review etiquette", 22 s.
- [x] `/ingles` (ou o botão 🇬🇧 Inglês) envia a lição do dia; a IA a gera uma vez por dia. A resposta em texto livre é corrigida. "treinei/comi ..." continuam sendo registro.
- [x] Regras puras (`Ingles/RegrasIngles.cs`):
  - Leitner com caixas de 1, 2, 4, 8 e 16 dias, no máximo 20 revisões por dia;
  - nível pela média das 5 últimas notas no nível atual (≥ 8,5 sobe, ≤ 5 desce);
  - sequência que não zera antes do dia acabar, lições na semana (meta 6/7) e minutos medidos de 1 a 90.
- [x] Revisão por botões: Mostrar → Lembrei / Não lembrei, um cartão por vez.
- [x] Lembrete às 20h, todos os dias, só se a lição não foi feita, atrasado até 23h. Muda com `/ingles horario HH:MM`; o nível muda com `/ingles nivel B2`.
- [x] Linha do inglês no resumo das 21h.
- [x] `/ingles status`: nível, sequência, semana, últimas notas e cartões.
- Testes em `InglesTests` (168 testes verdes).
- [ ] Primeira lição completa no Telegram (lição → resposta → correção → revisão no dia seguinte).
