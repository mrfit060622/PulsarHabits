# ADR 0002: Inglês antecipado para dezembro, em trilha própria

- **Data:** 02/12/2026
- **Status:** aceito (usuário: inglês é a prioridade dos estudos; 30 min por dia)
- **Muda:** `docs/fase/02-medio-prazo.md` previa o inglês só na Etapa 5 (abril/2027), em áudio no trajeto e dentro do módulo de estudo.

## Contexto
O inglês é a prioridade dos estudos e o pré-requisito da meta de carreira (vaga com entrevista em inglês, revisão em maio/2027). Se ficasse para abril, sobrariam cerca de 8 semanas de prática até a revisão. O módulo de estudo (planilha, `/estudar`, `/revisar`) só chega em fevereiro.

## Decisão
- **Trilha própria, começando em dezembro**, separada do módulo de estudo, com esquema `ingles` no PostgreSQL.
- **30 minutos por dia, em texto no Telegram** (o áudio continua na Fase 2, M5.02):
  1. vocabulário técnico (5 termos com exemplo), cerca de 5 min;
  2. leitura curta de contexto de trabalho (deploy, incidente, code review, reunião) com 3 perguntas, cerca de 10 min;
  3. escrita de 5 a 8 frases sobre o tema, corrigida pela IA com explicação em português, cerca de 10 min;
  4. revisão dos cartões vencidos (repetição espaçada), cerca de 5 min.
- **Regras decidem, a IA só redige** (como no resto do sistema):
  - A IA gera a lição e corrige o texto, com uma nota de 0 a 10.
  - O .NET decide o nível (A2, B1, B2, C1) pela média das últimas notas.
  - O .NET decide quando cada cartão volta, pelo sistema Leitner com caixas de 1, 2, 4, 8 e 16 dias.
  - O .NET registra sequência, minutos e lições por semana, e manda o lembrete diário.
- **Horário:** lembrete às 20h por padrão (antes do resumo das 21h), ajustável com `/ingles horario HH:MM`. Todos os dias, domingo incluído, porque a meta é diária. Conta no limite de 4 mensagens proativas por dia e não é enviado se a lição do dia já foi feita.
- **Nível inicial:** B1, ajustável com `/ingles nivel B2`.
- **Integração futura:** no módulo de estudo (fevereiro), a lição diária conta como evidência dos temas ING-01 a ING-05. Na Fase 2, a mesma lição ganha versão em áudio.

## Consequências
- O critério da Fase 2 ("4 semanas seguidas de lições diárias") pode começar a ser cumprido já em dezembro.
- A Etapa 5 (M5.01) passa a ser "adicionar áudio e carreira" sobre uma trilha que já existe.
- A Fundação (bridge v2, serviços, backup criptografado) continua logo depois, sem mudança de ordem.
