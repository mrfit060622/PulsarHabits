# Fase 3 — Longo prazo: vida inteira no sistema (a partir de jun/2027)

**Pré-requisito:** checagem de passagem da Fase 2 concluída.

**Objetivo:** cobrir as áreas restantes e deixar o motor independente da assinatura, se for preciso.

Diferente das fases anteriores, aqui cada etapa é **independente** e tem seu próprio gatilho de início e critério de pronto. A ordem sai do relatório de maio. A ordem abaixo é a sugerida.

| Etapa | Gatilho para começar |
|---|---|
| L1 Financeiro | Decisão sua após a revisão de maio |
| L2 Hábitos e Coach | Check-in diário com mais de 80% de adesão na Fase 2 |
| L3 Painel web | Quando o Telegram ficar pequeno para consultar histórico |
| L4 Motor alternativo (API) | Limite da assinatura atingido com frequência ou mudança de regra de uso |
| L5 Adaptador de WhatsApp | Necessidade real (ex.: outra pessoa da casa usar) |
| L6 Fitness Avatar App | Fase 1 e 2 estáveis por 3 meses |
| L7 Mudança de hospedagem | Quedas do PC atrapalhando mais de 1 vez por semana |
| L8 Conteúdo e portfólio | Pode começar a qualquer momento, em paralelo |

---

## L1 — Financeiro
- [ ] L1.01 Esquema `financas`: `conta` (só apelido, nunca número), `lancamento` (data, valor, categoria, descrição, origem), `orcamento` (categoria, mês, valor), `meta_reserva`
- [ ] L1.02 Registro por texto/voz ("gastei 45 no mercado") e importação de extrato CSV, com categorização sugerida pelo agente e confirmada por você
- [ ] L1.03 Orçamento por categoria e metas de reserva
- [ ] L1.04 Regras no motor: categoria passou de 80% do orçamento; gasto fora do padrão; meta de reserva atrasada
- [ ] L1.05 Ficha mensal de Finanças no relatório (só se quiser tratá-la como área "evoluível": reserva, aderência ao orçamento)
- [ ] L1.06 Agente explica opções e trade-offs; não recomenda ativo específico

**Pronto quando:** 2 meses de gastos registrados e orçamento acompanhado.

## L2 — Hábitos e Coach
- [ ] L2.01 Sono (horário de dormir e acordar), energia, rotina da manhã
- [ ] L2.02 Regras: sono < 6 h por 3 noites; rotina quebrada; sinais cruzados com treino e estudo
- [ ] L2.03 Coach usa os padrões do relatório para propor um hábito por vez

**Pronto quando:** um hábito novo mantido por 4 semanas com acompanhamento do sistema.

## L3 — Painel web só de leitura
- [ ] L3.01 Página simples (Blazor ou Razor Pages) servida pelo próprio worker em `127.0.0.1`
- [ ] L3.02 Histórico de peso, cintura, cargas, refeições, fotos (com autenticação local), estudo e relatórios antigos
- [ ] L3.03 Acesso remoto só via túnel autenticado, se precisar (ADR)

**Pronto quando:** consultar qualquer mês passado em menos de 3 cliques.

## L4 — Motor alternativo pela API
- [ ] L4.01 `ApiEngine` implementando `IAiEngine` com a API da Anthropic (chave no Credential Manager)
- [ ] L4.02 Mesmos arquivos de agente e esquemas JSON
- [ ] L4.03 Troca por configuração, e modo misto: API só quando a assinatura atingir o limite
- [ ] L4.04 Teto mensal de gasto com alerta; custo por chamada gravado em `chamada_ia`

**Pronto quando:** sistema roda um dia inteiro só na API com o mesmo resultado nos testes.

## L5 — Adaptador de WhatsApp
- [ ] L5.01 `ICanalMensagens` com implementação WhatsApp Cloud API (oficial; nunca bibliotecas não oficiais)
- [ ] L5.02 Templates aprovados para mensagens proativas fora da janela de 24 h; custo por mensagem considerado
- [ ] L5.03 Telegram continua como canal principal

**Pronto quando:** mesmo fluxo de registro e alerta funcionando pelo WhatsApp.

## L6 — Integração com o Fitness Avatar App
- [ ] L6.01 Extrair as regras puras (metas, níveis, recordes) para uma biblioteca compartilhada (agora com dois consumidores, a separação compensa)
- [ ] L6.02 API local de leitura para o app
- [ ] L6.03 Avatar evolui a partir dos níveis do relatório mensal

**Pronto quando:** avatar refletindo os dados reais de um mês.

## L7 — Mudança de hospedagem
- [ ] L7.01 Avaliar Oracle Cloud Always Free ou similar (ADR com custo, limites e riscos)
- [ ] L7.02 Atenção: o bridge depende do Claude Code logado; na nuvem, usar o `ApiEngine` (L4) ou manter o bridge no PC
- [ ] L7.03 Migração do banco e da mídia com teste de restauração

**Pronto quando:** uma semana rodando no novo lugar sem perda de dado.

## L8 — Conteúdo e portfólio
- [ ] L8.01 README em inglês com arquitetura, decisões e lições aprendidas
- [ ] L8.02 Série de posts ou vídeos curtos: bridge com assinatura, outbox no PC pessoal, motor de regras + IA, relatório estilo RPG
- [ ] L8.03 Estudo de caso para entrevistas (história STAR técnica)

**Pronto quando:** projeto apresentado em pelo menos uma entrevista ou publicação.

---

## Revisão contínua desta fase
- A cada relatório mensal, reavaliar a ordem das etapas L1–L8
- Toda etapa nova começa com ADR curto: problema, opções, decisão
- A Definição de Pronto global (README) continua valendo
