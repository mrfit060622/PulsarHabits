# PulsarHabits

> 🇺🇸 [Read in English](README.md)

**Um sistema operacional pessoal de evolução, construído em cima de como a gente aprende de verdade.** O PulsarHabits roda no Telegram. Ele acompanha corpo, treino, alimentação, estudo, inglês, carreira, sono e finanças, e cobra a partir dos seus próprios dados. Cada parte usa uma técnica de aprendizado comprovada: repetição espaçada, recuperação ativa, prática deliberada, sobrecarga progressiva, domínio por evidência e reflexão periódica.

Foto do prato → calorias e proteína com faixa honesta. Treino em texto → carga de hoje. Estudo em três passos → o nível só sobe quando você prova. No dia 1 de cada mês chega uma ficha por área, nota 0–10, com referências científicas.

**Regra de ouro: regra decide, IA só estima e redige.** Os modelos leem fotos, interpretam texto e voz, conduzem lições e redigem mensagens. Todo número que importa (metas, níveis, recordes, intervalos, alertas, o que é gravado) sai de regras puras em C#, com teste.

---

## Aprendizado por design

| Técnica | Onde está no sistema |
|---|---|
| **Repetição espaçada** | Cartões de estudo e de inglês com intervalos de 1 → 3 → 7 → 16 → 35 dias. "Lembrei" avança um passo; "Esqueci" volta para 1 dia. |
| **Recuperação ativa** | O `/revisar` mostra só a pergunta. Você responde com as suas palavras antes de ver a resposta esperada, e o agente Revisor explica a diferença. |
| **Aprender → Praticar → Provar** | O `/estudar` conduz a sessão em três passos, uma pergunta por mensagem, com exemplos do trabalho. Termina com evidência, erros recorrentes e uma ação para fazer no trabalho. |
| **Domínio só com evidência** | O tema sobe de nível (Não comecei → Entendo → Aplico → Domino) só com evidência registrada. Quem está em Domino e erra um cartão volta para Aplico. |
| **Grafo de pré-requisitos** | O próximo conceito é o da fase atual cujos pré-requisitos você já aplica, por ordem de prioridade. |
| **Detecção de platô** | Três sessões sem progresso no mesmo tema disparam o aviso "mude a abordagem". |
| **Transferência para o trabalho** | Cada sessão gera uma ação de trabalho (onde, prazo, resultado): o aprendizado conta quando aparece no trabalho. |
| **Prática deliberada e sobrecarga progressiva** | Progressão dupla: mesma carga até o topo da faixa de repetições, depois sobe. Recordes pelo 1RM estimado de Epley. O mesmo princípio de incrementos pequenos e medidos vale para o estudo e o inglês. |
| **Ciclos curtos de feedback** | Todo registro tem resposta imediata com números: total do dia, comparação com a última sessão, tendência da média de 7 dias. |
| **Dose mínima eficaz** | 30 min de inglês por dia, lições curtas em áudio no trajeto, no máximo 5 cartões nos dias leves. |
| **Intenções de implementação** | Gatilhos fixos: 5h40 treino, 12h foto do almoço, 20h inglês, 21h check-in, domingo revisão da semana. |
| **Baixo atrito** | Foto primeiro, botões de um toque, registro por voz e texto livre entendido por um roteador: registrar leva segundos. |
| **Escada de cobrança** | Na 1ª falha, um lembrete neutro. Na 2ª na semana, uma cobrança direta com o número. Na 3ª, o coach aponta o padrão e propõe reduzir a meta. |
| **Reflexão e metacognição** | Revisão semanal com gráficos. Ficha mensal por área com tendência, padrões cruzados, até 3 melhorias, até 3 dicas e metas que viram regras do mês seguinte. |
| **Medida honesta** | Estimativa sempre em faixa, sem percentual de gordura por foto, e toda comparação cita a fonte. |

## Áreas da tecnologia que se cruzam

- **Backend (.NET):** entrada durável, outbox, processamento idempotente, agendador que recupera o que o PC desligado perdeu.
- **Engenharia de dados:** PostgreSQL com um esquema por domínio, migrations, snapshots mensais, padrões entre áreas por SQL (sono × carga, dias de estudo × treinos perdidos, proteína × cintura), importação e exportação de planilhas.
- **Engenharia de IA:** agentes especialistas em Markdown, contratos com JSON Schema, modelo pequeno como roteador, modelo por agente, suítes de aceite contra o modelo real, e uma trava que recusa texto da IA com número que não está nos dados.
- **SRE e DevOps:** serviço do Windows que se religa sozinho, bridge supervisionado, Healthchecks.io, backup noturno com teste de restauração mensal automático, CI.
- **Produto e UX:** conversa com botões, limite de mensagens proativas, dias sem cobrança, tom configurável, desfazer.
- **Ciência do domínio:** treino (volume por grupo, progressão, padrões de força), nutrição (Mifflin-St Jeor, proteína, piso de calorias) e ciência do aprendizado (todas as técnicas acima).

## Funcionalidades

| Área | O que faz |
|---|---|
| **Nutrição** | Foto, texto ou voz → estimativa por item com faixa → Confirmar/Corrigir. Aprende as suas porções habituais com as correções. Total do dia contra a meta e calorias conferidas contra a fase (déficit, manutenção, ganho). |
| **Treino** | Registro por texto ou voz com catálogo padronizado de exercícios. Plano semanal de boxe e musculação gerado pelo agente e validado por regras (cada grupo 2x por semana, 10+ séries semanais por grupo). Treino do dia com carga sugerida, recordes, e boxe registrado por bloco: rounds, tempo, foco e esforço. |
| **Corpo** | Perfil conversacional → metas com piso de calorias configurável. Peso com média de 7 dias e ritmo semanal, cintura, relação cintura-altura e foto de progresso guiada a cada 14 dias, comparada pose a pose. Fotos criptografadas no disco. |
| **Estudo** | Temas com fase, prioridade e pré-requisitos. Sessões em três passos, cartões com repetição espaçada, níveis por evidência, ações de trabalho e exportação semanal em `.xlsx`. A planilha original é importada sem duplicar. |
| **Inglês** | Lições diárias de 30 min de inglês para tecnologia, escrita corrigida com nota, lição em áudio no trajeto respondida por voz, e cartões no mesmo motor de repetição espaçada. |
| **Carreira** | Candidaturas, entrevistas e meta semanal de candidaturas. Simulação de entrevista técnica em inglês por voz e revisão de currículo ligada ao que o módulo de estudo comprova. |
| **Hábitos e coach** | Sono e energia. Doze ou mais regras com prioridade, tempo de espera e deduplicação. No máximo 4 mensagens proativas por dia, domingo sem cobrança, `/pausa`, `/silencio` e tom configurável. Um hábito novo por vez, proposto a partir dos seus padrões. |
| **Relatórios** | Resumo semanal com gráficos. Ficha mensal estilo RPG por área (Estudo com Inglês, Treino, Físico), nota 0–10 com ▲▼ contra o mês anterior, gerada como imagem. Padrões cruzados entre áreas e comparação com referências científicas citadas. |
| **Finanças** | Gastos por texto, voz ou extrato CSV, categorizados pelo agente com confirmação. Orçamento por categoria, metas de reserva e alertas. Explica trade-offs e nunca recomenda ativo específico. |
| **Interfaces** | Telegram como canal principal, com adaptador para a WhatsApp Cloud API. Painel web local só de leitura. Voz de entrada (Whisper local) e de saída. |
| **Motores de IA** | O bridge usa a assinatura do Claude pelo Claude Agent SDK. O `ApiEngine` usa a API da Anthropic com teto mensal de gasto e custo por chamada. No modo misto, a API só entra quando a assinatura atinge o limite. |

## Rodar

Pré-requisitos: Windows, .NET 8 SDK, PostgreSQL 18, Python 3.11+, Claude Code instalado e logado no seu usuário, e um bot do Telegram (@BotFather).

```powershell
powershell -ExecutionPolicy Bypass -File scripts\configurar.ps1        # token, chat_id, pasta de backup
powershell -ExecutionPolicy Bypass -File scripts\publicar.ps1          # testes + publish + venv do bridge
powershell -ExecutionPolicy Bypass -File scripts\instalar-tarefas.ps1  # bridge sobe com o Windows
powershell -ExecutionPolicy Bypass -File scripts\instalar-servico.ps1  # worker como serviço (administrador)
```

Opcional: copie `agentes/perfil.exemplo.md` para `%LOCALAPPDATA%\PulsarHabits\perfil.md` e escreva o seu perfil; todos os agentes leem.

Decisões de arquitetura: `docs/adr/`. Plano por fase, critérios de aceite e registro de entregas: `docs/fase/`.

## Aviso

Projeto pessoal; não substitui médico, nutricionista, educador físico nem consultor financeiro. Estimativa por foto é faixa, não medida.

## Licença

[MIT](LICENSE)
