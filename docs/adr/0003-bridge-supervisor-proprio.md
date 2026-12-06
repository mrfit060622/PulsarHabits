# ADR 0003: Bridge com supervisor próprio no lugar do NSSM

- **Data:** 03/12/2026
- **Status:** aceito. A C1.05 pedia "NSSM ou equivalente"; esta é a alternativa equivalente.
- **Muda:** nada do que já foi decidido. Registra como a C1.05 foi atendida.

## Contexto
- O bridge precisa rodar com o usuário do Windows em que o Claude Code está logado, subir sem login e voltar sozinho se cair.
- A tarefa agendada "PulsarHabits - Bridge" já sobe na inicialização com esse usuário, sem login (senha gravada pelo `instalar-tarefas.ps1` em 30/11).
- Teste em 03/12: com o processo do bridge encerrado à força, o Agendador **não** religou em 150 s. O "reiniciar em caso de falha" do Agendador só vale quando a tarefa falha ao iniciar, não quando o processo morre depois.
- NSSM resolveria, mas é mais um executável baixado de fora para instalar e manter. Trocar a ação da tarefa exigiria digitar a senha do Windows de novo.

## Decisão
- `python claude_bridge.py` passa a ser um **supervisor**. Ele roda o servidor como processo filho (`--servidor`) e o reinicia se cair.
  - Espera 5 s antes de religar e dobra a espera, até 120 s, enquanto o servidor cai logo ao subir.
  - Depois de 5 min estável, a espera volta para 5 s.
- O filho vigia o supervisor. Se o supervisor terminar (ex.: tarefa parada), o filho sai junto e libera a porta.
- A tarefa agendada continua a mesma: mesma ação, mesmo usuário, mesmo gatilho na inicialização.

## Consequências
- Testado em 03/12: o servidor morto voltou em 13 s; com a tarefa parada, a porta ficou livre; religada, `/health` respondeu.
- Se o próprio supervisor morrer, nada o religa. Ele é um laço de poucas linhas, então o risco é baixo. O monitoramento da C1.13 (Healthchecks) cobre esse caso.
- O worker tem o mesmo problema com o Agendador. A C1.11 resolve com `UseWindowsService`; até lá, o worker morto só volta no próximo boot ou com `Start-ScheduledTask`.
- Aceite final da C1.05 (reiniciar o PC e o bridge subir sozinho) fica junto do teste de reinício adiado para o fim do projeto.
