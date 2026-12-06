# Fase 2 — Médio prazo: voz, inglês e carreira (mar a mai/2027)

**Pré-requisito:** checagem de passagem da Fase 1 concluída.

**Objetivo:** o sistema passa a falar com você, treina seu inglês todos os dias e acompanha a busca pela vaga, chegando à revisão da meta de carreira (maio/2027) com dados.

**Critério de passagem da fase:**

- [ ] 4 semanas seguidas de lições diárias de inglês (pelo menos 6 por semana)
- [ ] Registro de treino e comida por áudio funcionando
- [ ] Relatório mensal v2 com padrões cruzados entre áreas
- [ ] Relatório de maio pronto e usado na revisão da meta de carreira

---

## Etapa 4 — Voz (março/2027)

Meta da etapa: falar com o bot em vez de digitar, e ouvir as respostas quando estiver dirigindo.

### M4.01 — Transcrição local
- [ ] Escolher motor de transcrição que rode no PC (ex.: Whisper local via whisper.cpp ou faster-whisper); registrar a escolha num ADR com tempo médio e qualidade medidos
- [ ] Áudio do Telegram (OGG/Opus) → texto → mesmo fluxo de uma mensagem de texto
- [ ] Texto transcrito gravado junto com o áudio em `mensagem_entrada`

**Aceite:** 20 áudios de teste (português e inglês) transcritos; taxa de erro anotada em `docs/precisao-voz.md`.

### M4.02 — Voz sintetizada
- [ ] Resposta em áudio quando o pedido veio por áudio ou na lição de inglês (motor de voz local ou do Windows; ADR com a escolha)
- [ ] Configuração `/voz ligada|desligada`

**Aceite:** resposta em áudio chega em até 1 min para textos de até 400 caracteres.

### M4.03 — Registro por voz
- [ ] "Almocei arroz, feijão e frango, uns 150 gramas" → refeição
- [ ] "Fiz supino três de oito com sessenta" → séries
- [ ] Mesma confirmação de 1 toque dos registros por texto

**Aceite:** 15 de 20 registros falados gravados corretamente sem correção.

### Checagem da Etapa 4
- [ ] Uma semana registrando por voz pelo menos uma vez ao dia
- [ ] Nenhum áudio perdido (entrada durável vale para áudio)

---

## Etapa 5 — Inglês e carreira (abril/2027)

Meta da etapa: inglês diário em áudio no trajeto e carreira acompanhada com metas semanais.

### M5.01 — Agente Inglês
> **Antecipado (ADR 0002, 02/12/2026):** a lição diária em texto (30 min: vocabulário, leitura, escrita corrigida e cartões) já roda desde dezembro, em trilha própria (`/ingles`). Aqui fica o que falta: áudio e a ligação com os temas do estudo.
- [ ] `ingles.md`: lições curtas (10 min), nível adaptado ao histórico, vocabulário técnico primeiro (deploy, rollback, bottleneck, lock), correção de pronúncia e gramática pelo texto transcrito
- [ ] Liga com os temas ING-01 a ING-05 do estudo: lição conta como evidência e alimenta cartões em inglês

### M5.02 — Lição do trajeto
- [ ] Rotina 7h (seg–sex): lição só em áudio, sem precisar olhar a tela
- [ ] Você responde por áudio; o agente corrige por áudio
- [ ] Não consome o conceito do dia (conta como revisão, como no método)

**Aceite:** 5 dias seguidos de lição completada pelo áudio.

### M5.03 — Carreira
- [ ] Esquema `carreira`: `candidatura` (empresa, vaga, link, data, status, retorno), `entrevista` (data, tipo, perguntas, avaliação), `historia_star` (situação, tarefa, ação, resultado, tema ligado)
- [ ] Agente Carreira: meta semanal de candidaturas, simulação de entrevista técnica em inglês (por áudio), revisão de currículo ligada aos temas em Aplico e Domino
- [ ] Regras novas no motor: "meta semanal de candidaturas não atingida", "entrevista marcada → preparação"

**Aceite:** uma simulação completa de entrevista registrada com avaliação.

### Checagem da Etapa 5
- [ ] 2 semanas de inglês diário
- [ ] Metas de candidatura registradas e cobradas

---

## Etapa 6 — Relatórios v2 e revisão de maio (maio/2027)

Meta da etapa: relatório mensal mais inteligente e o insumo para decidir os próximos passos de carreira.

### M6.01 — Revisão das regras com dados reais
- [ ] Relatório interno: quais alertas foram ignorados, quais geraram ação, quais foram silenciados
- [ ] Ajustar limites em `core.configuracao`, aposentar regras inúteis, criar regras novas que os dados pedirem (cada uma com teste)

### M6.02 — Relatório mensal v2
- [ ] Padrões cruzados entre áreas: sono × carga; dias presenciais × treinos perdidos; proteína × evolução de cintura; dias de estudo × energia
- [ ] Ficha de Inglês incluída na ficha de Estudo com destaque próprio
- [ ] Tendência de 3 meses por habilidade (não só o mês anterior)

### M6.03 — Relatório de maio para a revisão da meta
- [ ] Evolução desde dezembro em Estudo (com Inglês), Treino e Físico
- [ ] Carreira: candidaturas, entrevistas, retorno
- [ ] Recomendação objetiva do Analista: manter, ajustar ou adiar a meta, com os números

**Aceite:** relatório gerado e usado na revisão da meta.

### M6.04 — Bridge compartilhado com o PsyCortex
- [ ] Seguir `claude_sdk\docs\PLANO_PSYCORTEX.md` usando o contrato v2 (ou o `/chat` legado)
- [ ] Fila do bridge com prioridade: PulsarHabits antes do PsyCortex nos horários das rotinas

### M6.05 — Exportações
- [ ] Exportação mensal em `.xlsx` das três áreas, além da semanal do estudo

## Checagem de passagem da Fase 2
- [ ] Todos os itens do critério de passagem (topo deste arquivo)
- [ ] ADRs: transcrição, voz sintetizada, regras revisadas
- [ ] Lista priorizada do que entra primeiro na Fase 3, decidida a partir do relatório de maio
