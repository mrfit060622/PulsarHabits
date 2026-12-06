# Validações e ações pendentes

Lista única do que falta **conferir em uso real** e das **ações pequenas** que ficaram para trás. O plano completo continua em `docs/fase/`. Quando um item for feito, marque com `[x]`, anote a data e, se houver, o que foi corrigido.

Última atualização: 06/12/2026.

---

## 1. Validações no Telegram

### Já conferidas
- [x] Botão de peso (`peso:95.0`), em 02/12 às 22h55.
- [x] `/desfazer` depois de um peso: o registro foi apagado pelo botão "Sim, apagar" (02/12).
- [x] Botão **🇬🇧 Inglês** do teclado: a lição "Debugging a tricky bug in code review" foi gerada e enviada (03/12, 7h03).
- [x] Bom-dia das 5h40 rodou sozinho (03/12).

### A conferir
- [ ] **Teclado fixo:** os 5 botões aparecem e cada um abre o comando certo (Refeição, Peso, Treino, Hoje, Inglês).
- [ ] **Repetir refeição:** botão Refeição → escolher uma recente → rascunho → Confirmar → aparece no `/hoje`.
- [ ] **Foto sem comida:** a resposta traz o botão "É foto do corpo", e o botão grava como foto de progresso.
- [ ] **Foto do corpo repetida:** reenviar a mesma imagem é recusado com "já foi registrada em dd/MM".
- [ ] **3 fotos do corpo (03/12):** mandar frente, lado e costas juntas (álbum, legenda "corpo" ou botão Corpo uma vez só). Cada pose é comparada com a mesma pose do último dia anterior com fotos. A resposta diz "Foto X de 3" e, no fim, "Conjunto de hoje completo".
- [ ] **Bom-dia em dia de treino:** cita o último treino e traz os botões de peso; não aparece nada do que já foi feito.
- [ ] **Resumo das 21h novo:** comida contra a meta, sugestão de proteína, treino, média de peso, sequência e a linha do inglês. Lembrete de sábado só na sexta.
- [ ] **`/treinei`:** mostra a progressão (`↑ / = / ↓`) e o placar; o `/treino` traz o comando "treinei ..." pronto para copiar.
- [ ] **`/desfazer` depois de um `/treinei`:** desfaz só o último; com dois `/treinei` no mesmo dia, o primeiro volta ao texto anterior.
- [ ] **"digitando…"** aparece enquanto a IA responde.
- [ ] **Inglês, lição completa:** responder a lição de 03/12 numa mensagem → correção com nota, ajustes e cartões.
- [ ] **Inglês, revisão:** em 04/12 os cartões aparecem com Mostrar → Lembrei / Não lembrei.
- [ ] **Inglês, lembrete das 20h:** chega só se a lição do dia não foi feita.
- [ ] **`/ingles status`**, **`/ingles horario HH:MM`** e **`/ingles nivel X`.**
- [ ] Itens antigos da Parte A: `/treino` com mais de uma sessão, botão **Corrigir** de uma refeição, `/comi` por texto, `/pausa`.

## 2. Validações de infraestrutura

- [x] **Primeiro backup com `pg_dump`** às 2h30 de 03/12: `G:\Meu Drive\PulsarHabits-backup\banco\sistema-20261203-0230.dump` (57 KB).
- [x] **Restauração do backup:** `sistema-20261205-0230.dump` restaurado num banco temporário, contagens conferidas (06/12, `docs/restauracao.md`).
- [x] **Banco do zero:** script de todas as migrations num banco vazio → 20 tabelas, iguais às atuais (06/12).
- [ ] **Retenção do backup:** depois de 14 dias, conferir que os mais antigos são apagados e os `.db` do SQLite podem sair.
- [ ] **Reiniciar o PC** → PostgreSQL, bridge e worker voltam sozinhos, "Voltei" chega, e uma mensagem mandada com o PC desligado é processada. **Adiado para o fim do projeto (decisão do usuário, 02/12).**
- [ ] **Bridge derrubado** → mensagens ficam pendentes e são processadas quando ele volta.
- [x] **Bridge cai e volta sozinho** em 13 s pelo supervisor; tarefa parada libera a porta (03/12, ADR 0003).
- [ ] **Worker com o token do bridge:** a primeira mensagem que chama a IA depois de 03/12 21h58 responde normalmente (sem erro `auth` em `core.chamada_ia`).
- [ ] **Aviso único (C1.06):** com o bridge parado, mandar duas mensagens → chega um só "Recebi. A IA está indisponível…"; religado, as duas são respondidas.
- [ ] **Ordem com o bridge parado (C1.08):** parar a tarefa do bridge, mandar 3 textos livres, religar → um aviso só e as 3 respostas na ordem.
- [ ] **Internet fora (C1.09):** desligar a internet com 3 mensagens a enviar (ex.: `/hoje` três vezes antes, ou esperar uma rotina), religar → chegam as 3, na ordem, sem duplicar.
- [ ] **Backup com o Drive fora:** se o `G:` não estiver montado às 2h30, o banco vai para `%LOCALAPPDATA%\PulsarHabits\backup-reserva\banco` e chega um aviso.
- [ ] **Primeiro backup criptografado (C1.12):** depois do preparo, o arquivo da noite é `banco\sistema-…7z` e `midia\midia-yyyyMM.7z`; abrir um deles no 7-Zip com a senha.
- [ ] **Primeiro teste mensal de restauração:** roda depois do backup desta noite (nunca rodou); chega "Teste mensal de restauração do backup: ok…".
- [ ] **Retomada (C1.10):** na próxima vez que o PC ficar desligado de um dia para o outro, chega uma mensagem só ("Voltei. Fiquei fora em dd/MM… Não enviei: …") em vez do "Voltei" simples.
- [x] **Serviço instalado (C1.11):** `PulsarHabits` rodando, início automático, tarefa do worker desativada, reinício sem administrador funcionando (06/12).
- [ ] **Serviço religa sozinho:** encerrar o processo `PulsarHabits` no Gerenciador de Tarefas e conferir que volta em até 10 s.
- [ ] **Comandos da C1.14:** `/status` mostra bridge ok e o backup; `/silencio 1h` e depois `/status` mostra o silêncio; `/silencio off`; `/tom nutricao duro` e uma pergunta livre de comida sai mais dura; `/tom nutricao padrao`. Aceite da etapa: `/pausa 3d` e conferir que volta sozinho (o `/status` mostra até quando).
- [ ] **Roteador (C1.15):** no Telegram, "almocei arroz, feijão e frango" → rascunho de refeição com Confirmar; "me pesei e deu 93,8" → sugestão `/peso 93,8` sem gravar; "posso treinar com dor no ombro?" → resposta do geral. Observar se os ~6 s a mais do roteador incomodam.
- [ ] **Perfil (C2.02):** `/perfil novo` no Telegram com os seus números de hoje (inclui cintura e onde treina); conferir a meta e que `nutricao.meta_diaria` ganhou a linha. Opcional: `/perfil piso 1900` se quiser um piso acima da taxa basal.
- [ ] **Porção habitual (C2.04):** numa refeição, Corrigir com "o arroz era 150 g" e Confirmar → a resposta diz "Porção guardada…"; na próxima foto com arroz, a estimativa parte de 150 g. `/porcoes` mostra a lista.
- [ ] **Plano de treino (C2.10):** `/plano novo` (pode pedir algo, ex.: `/plano novo boxe no sábado`) → plano dos 7 dias gravado como v1; conferir se os exercícios e os dias fazem sentido para você. Depois `/treino` mostra o treino de hoje com a carga sugerida e o `/treinei` pronto; o bom-dia passa a dizer o treino do dia. A geração leva de 1 a 3 min.
- [ ] **Boxe (C2.09):** `/treinei boxe 3 rounds de técnica e 4 no saco, 3 min` → duas linhas de boxe; sem foco ou esforço no texto, aparecem botões para tocar. `/boxe` mostra as 4 semanas.
- [ ] **Recorde (C2.08):** quando bater a melhor marca de um exercício (mais carga ou mais repetições), a resposta do `/treinei` traz "🏆 Recorde pessoal"; `/recordes` lista a melhor marca de cada exercício. Se mudar o prompt do agente Treino, rode `scripts	estar-treinei.ps1` (meta 20/20).
- [ ] **Rede fora de verdade:** desligar o Wi-Fi/cabo, mandar uma foto, conferir erro `rede` ou `timeout` e a mensagem processada quando a rede voltar.

## 3. Ações pendentes (pequenas)

### Dependem de você (decisão ou administrador)
- [ ] **Migrar a instalação para PulsarHabits (ADR 0005):** no PowerShell como administrador, na pasta do repositório: `powershell -ExecutionPolicy Bypass -File scripts\migrar-para-pulsarhabits.ps1` (pede a senha do Windows duas vezes). Depois `/status` no Telegram. Até rodar, o bot segue no nome antigo, mas os agentes já não leem o perfil pessoal.
- [x] **Repositório (C1.01), 06/12:** `git init`, varredura de segredos (padrões e valores reais do `config.json`), primeiro commit. CI em `.github/workflows/ci.yml`.
- [ ] **Serviço religa sozinho (C1.11):** no PowerShell de administrador, `Stop-Process -Name PulsarHabits -Force`; depois me avise para eu conferir se voltou em ~10 s.
- [ ] **Biblioteca do Telegram (C1.07):** registrar em ADR o cliente HTTP próprio (recomendado) ou trocar pela Telegram.Bot.
- [ ] **Melhorias do inglês (ADR 0002):** recordar antes de mostrar o cartão, revisão misturada uma vez por semana, erro repetido vira foco, metas por mês. Aprovar ou não.
- [ ] **Healthchecks.io (C1.13):** criar a conta e 2 checks (período 5 min, tolerância 10 min), gravar `HEALTHCHECK_WORKER_URL` e `HEALTHCHECK_BRIDGE_URL` no `config.json` e reiniciar os dois. Aceite: `Stop-Service PulsarHabits` gera e-mail em até 15 min. Passo a passo em `docs/checklist-pc.md`.
- [ ] **BIOS:** "Restore on AC power loss" = Power On (só dá para ver entrando na BIOS).
- [ ] **Backup criptografado (C1.12):** `winget install --id 7zip.7zip -e` e depois `scripts\preparar-backup.ps1` (cadastra a senha, testa a criptografia). Guarde a senha também fora do PC. Passo a passo em `docs/restauracao.md`. Sem isso, o backup continua sem criptografia e o aviso da noite diz o que falta.

### Do sistema
- [ ] `MotorRegras`: usar um relógio único em vez de misturar o relógio injetado com `DateTime.UtcNow`.
- [ ] `/exercicios remover <nome>` para tirar um exercício incluído por engano.
- [ ] Depois do primeiro backup criptografado conferido: apagar do Drive a pasta `midia6` (cópia antiga das fotos sem criptografia) e os `banco\*.dump` antigos que a retenção não apagar.
- [ ] Apagar a cópia do SQLite (`%LOCALAPPDATA%\PulsarHabits\sqlite-ate-20261202`) depois que a restauração do PostgreSQL for validada.
- [ ] Decidir: proteína pelo peso atual (hoje) ou pelo peso-alvo. Rever junto das metas.
- [ ] Decidir: registrar em ADR o cliente HTTP próprio do Telegram (usado desde o MVP) no lugar da biblioteca Telegram.Bot que a C1.07 previa.
- [ ] Avaliar `/sugerir` refeição pelo que falta de kcal e proteína no dia.

### Resolvidas em 06/12
- [x] Windows sem suspensão e sem hibernação na tomada (já estava); reinício de atualização só entre 11h e 18h.
- [x] `publicar.ps1` acusava falha nos testes do bridge com os 40 passando: o pytest não conseguia limpar o `pytest-current` em `%TEMP%`. Agora usa `bridge\.pytest-tmp`.
- [x] "Voltei" a cada publicação: agora só avisa se ficou fora 5 min ou mais (ou se há mensagem sua pendente) e diz de quando a quando.
- [x] Backup de 06/12 às 2h30 falhou: o `G:` (Google Drive) não estava montado. O aviso chegou, mas a noite ficou sem backup. Agora o banco vai para uma pasta de reserva local e o aviso diz onde está.
- [x] Envio: erro de rede contava como tentativa e, depois de 20, a mensagem era descartada. Agora rede fora nunca descarta; só recusa do Telegram (400/403/404) descarta, na hora.
- [x] Envio: quando a rede voltava, uma mensagem nova podia sair antes de uma antiga. Agora a pausa vale para o envio inteiro.

### Resolvidas em 04/12
- [x] O esforço do `/treinei` ("esforço 8") nunca era lido: a IA devolvia `esforco_1a10` e o .NET esperava `esforco1a10`. Achado pelo teste que compara esquema e classe.
- [x] Resposta do bridge sem JSON (ex.: HTTP 500) era registrada como sucesso em `core.chamada_ia`. Agora é `interno`.

### Resolvidas em 03/12
- [x] `publicar.ps1` e `bridge\iniciar.ps1` usam `py -3 -m venv`; `pytest` com versão fixa.
- [x] `configurar.ps1` não apaga mais as senhas do PostgreSQL ao rodar de novo; gera o `BRIDGE_TOKEN`.
- [x] Foto do corpo era comparada só com a última foto, de qualquer pose e até do mesmo dia. Agora são 3 poses, cada uma comparada com a mesma pose do conjunto anterior; o álbum vale com uma resposta só (migration `FotosTresPoses`, testes em `FotosCorpoTests`).
- [x] "Ok" enquanto a lição de inglês esperava resposta virou correção com nota 0. Agora mensagem com menos de 15 palavras vai para a conversa e a lição continua esperando. A lição de 03/12 foi reaberta (nota e cartões apagados).

### Resolvidas em 02/12
- [x] Média de 7 dias com uma pesagem por dia (a última).
- [x] Lembrete de sábado só na sexta.
- [x] Foto do corpo duplicada recusada pelo hash.
- [x] Exercícios incluídos e último `/treinei` saíram da `configuracao` para tabelas próprias (`treino.exercicio`, `treino.registro_treinei`).

---

## 4. Status: o que foi finalizado

| Etapa | O que entregou | Testes |
|---|---|---|
| **MVP (Parte A), 29–30/11** | Foto de comida com estimativa e confirmação, peso, cintura, foto do corpo com comparação, treino por texto com catálogo de exercícios, 4 regras com limite diário, rotinas (5h40, 12h, 21h, 2h30), entrada durável, outbox, backup no Drive | 82 |
| **Onda 1: uso, 02/12** | Teclado fixo, peso em um toque, bom-dia que junta treino e peso, repetir refeição, repetir treino, "digitando…", texto limpo | 112 |
| **Onda 2: mensagens úteis, 02/12** | Progressão de força por exercício (Epley), resumo das 21h que diz o que comer para fechar a proteína, bom-dia que cita o último treino, média de peso pela última pesagem do dia | 129 |
| **Onda 3: confiança nos dados, 02/12** | Foto do corpo repetida recusada, `/desfazer` com confirmação para refeição, peso, cintura, foto e treino | 136 |
| **C1.02 PostgreSQL, 02/12** (ADR 0001) | PostgreSQL 18 como serviço, esquemas `core`, `nutricao`, `corpo`, `treino`, migrations aplicadas ao iniciar, dados do SQLite importados com contagens conferidas, backup com `pg_dump` | 158 |
| **3 fotos do corpo, 03/12** | Frente, lado e costas, cada pose comparada com a mesma pose do conjunto anterior; álbum com uma resposta só; "Ok" não vira mais resposta da lição de inglês | 184 |
| **C1.03–C1.05 Bridge v2, 03/12** (ADR 0003) | Contrato congelado, resposta conferida contra JSON Schema com uma nova tentativa, token obrigatório, `Read` só na pasta de imagens, erros `rede`/`auth`, fila com limite, health profundo, supervisor que religa o bridge | 192 + 40 pytest |
| **C1.06 Motor de IA, 04/12** | Esquema JSON por tarefa (refeição, fotos, treino, lição, correção), leitura do `json` conferido, nova tentativa só em `timeout`/`interno`, aviso de limite/login uma vez por queda com o que fazer | 223 + 40 pytest |
| **C1.08–C1.09 Entrada e saída, 06/12** | Esperas crescentes, desistência após 5 com aviso que diz qual mensagem, quem espera a IA volta junto e na ordem; envio que pausa sem perder a ordem, respeita o 429 e o limite por chat, descarta só o que o Telegram recusa; envio de imagem; backup com reserva local | 234 + 40 pytest |
| **C1.10 Agendador, 06/12** | Rotinas na tabela `core.rotina` (horário e janela editáveis sem recompilar), mensagem única de retomada quando o PC fica dias fora, os 4 casos da política testados | 242 + 40 pytest |
| **C1.11 Serviço do Windows (código), 06/12** | Script do serviço com reinício automático e sem login, `publicar.ps1` que para e religa o serviço, "Voltei. Fiquei fora das X às Y" com pendências e sem aviso em reinício curto | 247 + 40 pytest |
| **C1.12 Backup e restauração, 06/12** | Banco e mídia em `.7z` AES-256 com senha do Gerenciador de Credenciais, retenção 7 diários + 4 semanais, teste mensal de restauração automático, restauração manual e banco do zero conferidos, `docs/restauracao.md` | 257 + 40 pytest |
| **C1.13 Monitoramento, 06/12** | Ping do worker (se o banco responde) e do supervisor do bridge (se o `/health` responde) para o Healthchecks.io a cada 5 min, `/fail` quando algo está fora, checklist do PC em `docs/checklist-pc.md` | 260 + 42 pytest |
| **C1.14 Comandos base, 06/12** | `/status` (saúde, filas, backup, pausa), `/silencio` até as 5h ou por horas (corta até o resumo), `/tom` leve/duro por agente no prompt da IA | 291 + 42 pytest |
| **C1.15 Roteador, 06/12** (ADR 0004) | Agente `roteador` no Haiku (o bridge lê `model:` do agente), texto livre vira rascunho de refeição, comando sugerido ou conversa com assunto e tom do domínio; 30/30 no conjunto de aceite | 316 + 45 pytest |
| **C2.02 Perfil e metas, 06/12** | `/perfil novo` em 6 perguntas com botões no fim, piso de calorias configurável (`/perfil piso`), histórico de metas em `nutricao.meta_diaria`, local de treino no perfil | 337 + 45 pytest |
| **C2.04 Porção habitual, 06/12** | Item corrigido (10% ou mais) e confirmado vira porção habitual, usada pelo agente de nutrição nas próximas estimativas; origem por item (foto, texto, corrigido, repetida); `/porcoes` | 346 + 45 pytest |
| **C2.10 Plano de treino, 06/12** | `/plano novo [pedido]` gera o plano semanal pelo agente Treino; regra pura recusa fora das regras (musculação nos dias do perfil, boxe 1+, descanso 1+, cada grupo 2 dias e 10+ séries, só catálogo, faixa de repetições) e devolve os problemas ao agente uma vez; versões em `treino.plano`; `/treino` mostra o do dia com progressão dupla de carga; bom-dia, alerta de treino perdido e resumo da noite usam os dias do plano | 365 + 45 pytest |
| **C2.09 Boxe, 06/12** | Cada trecho de boxe do `/treinei` vira um bloco em `treino.boxe_sessao` (rounds, tempo de round, foco fixo: técnica, saco, manopla, sparring, sombra; esforço 1–10); o que faltar é perguntado por botões; `/desfazer` tira os blocos; `/boxe` resume 4 semanas por foco e semana | 380 + 45 pytest |
| **C2.08 Treino por texto e recorde, 06/12** | Aceite com 20 frases (`tests	reinei.json`, `scripts	estar-treinei.ps1`, modo `--aceite-treinei` do worker, mesmo caminho do `/treinei`): 20/20, ~6 s por frase; recorde pessoal pelo 1RM estimado (Epley) contra toda a história do exercício, avisado no `/treinei` e gravado em `treino.recorde` (some com o `/desfazer`); `/recordes` | 388 + 45 pytest |
| **Trilha de inglês, 02/12** (ADR 0002) | Lição diária de 30 min sobre trabalho em tecnologia, correção com nota, cartões com Leitner, nível automático, lembrete às 20h, linha no resumo, `/ingles status` | 168 |

---

## 5. O que falta para finalizar o projeto

Sem datas. A ordem segue a numeração dos documentos em `docs/fase/`. Onde o MVP já entregou uma versão simples, a tarefa é completar, não começar do zero.

### Fase 1: Parte B (fechar a fundação e os domínios)

**Etapa 1: Fundação**
- ~~C1.01 Repositório e CI~~ ✔ 06/12 (github.com/mrfit060622/PulsarHabits, público, CI verde; falta o Serilog com id de correlação).
- ~~C1.03 a C1.05 Bridge v2~~ ✔ 03/12 (falta só o teste com a rede fora de verdade).
- ~~C1.06 Motor de IA~~ ✔ 04/12.
- ~~C1.08 e C1.09~~ ✔ 06/12 (falta o aceite real: bridge parado e internet desligada).
- ~~C1.07~~ conferida (falta decidir a biblioteca do Telegram) e ~~C1.10 Agendador~~ ✔ 06/12.
- ~~C1.11 Serviço do Windows~~ ✔ 06/12 (falta ver o processo morto voltar sozinho).
- ~~C1.12 Backup e restauração~~ ✔ 06/12 (falta instalar o 7-Zip e cadastrar a senha).
- ~~C1.13 Monitoramento~~ ✔ 06/12 (falta criar a conta no Healthchecks.io e conferir a BIOS).
- ~~C1.14 Comandos base~~ ✔ 06/12 (falta testar no Telegram).
- ~~C1.15 Roteador~~ ✔ 06/12 (30/30 no aceite; falta usar no Telegram).
- **Checagem:**
  - desligar o PC no meio de uma conversa;
  - derrubar o bridge;
  - restaurar um backup;
  - CI verde.

**Etapa 2: Corpo, treino e comida**
- ~~C2.02 `/perfil` conversacional~~ ✔ 06/12 (falta refazer o perfil pela conversa).
- ~~C2.04 Porção habitual~~ ✔ 06/12 (falta usar no Telegram).
- **C2.07** 20 refeições pesadas na balança para medir o erro das fotos.
- ~~C2.08 Registro de treino e recorde~~ ✔ 06/12 (aceite 20/20; falta ver um recorde de verdade).
- ~~C2.09 Boxe~~ ✔ 06/12 (falta registrar um boxe de verdade).
- ~~C2.10 Plano de treino~~ ✔ 06/12 (falta gerar o seu com `/plano novo`).
- **C2.13** Mídia criptografada.
- **C2.14** Rotinas da etapa.
- Revisão de C2.01 a C2.12 contra o plano (06/12). Já atendem: C2.03, C2.05, C2.06, C2.11 e o essencial de C2.04, C2.08 e C2.12. Faltam:
  - **C2.01:** tabela `core.checkin` (vem com o check-in das 21h, Etapa 3).
  - **C2.07:** depende de você pesar 20 refeições.
  - **C2.12:** fluxo guiado a cada 14 dias.
  - **C2.13** e **C2.14**.

**Etapa 3: Estudo, regras e relatório**
- **C3.01 a C3.07 Estudo:**
  - esquema `estudo` e importador da planilha;
  - regras de estudo;
  - agentes Professor e Revisor;
  - `/estudar`, `/revisar` e exportação semanal.
- **C3.08 a C3.11 Regras:** motor completo com escada de cobrança, as 12 regras do MVP, redação das mensagens e rotinas da etapa.
- **C3.12** Relatório mensal v1.
- **C3.13** Referências científicas.

**Critério de passagem da Fase 1:**
- 14 dias seguidos de uso;
- fotos de ponta a ponta;
- nenhum alerta com número errado;
- nenhuma perda de dado;
- um backup restaurado;
- primeiro relatório mensal com dados reais.

### Fase 2: médio prazo
- **Etapa 4, Voz:** transcrição local, voz sintetizada, registro por voz.
- **Etapa 5, Inglês e carreira:**
  - o inglês em texto já foi antecipado;
  - falta a lição do trajeto em áudio (M5.02) e a parte de carreira (M5.03).
- **Etapa 6, Relatórios v2:**
  - revisão das regras com dados reais;
  - relatório mensal v2 e relatório de maio para rever a meta;
  - bridge compartilhado com o PsyCortex;
  - exportações.

### Fase 3: longo prazo (opcional, a decidir)
- **L1** Financeiro.
- **L2** Hábitos e coach.
- **L3** Painel web só de leitura.
- **L4** Motor alternativo pela API.
- **L5** WhatsApp.
- **L6** Integração com o Fitness Avatar App.
- **L7** Mudança de hospedagem.
- **L8** Conteúdo e portfólio.

### Fim do projeto
- Teste de reinício do PC (adiado para cá).
