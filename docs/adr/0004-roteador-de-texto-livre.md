# ADR 0004 — Roteador de texto livre com modelo pequeno

**Data:** 06/12/2026 · **Status:** aceito (usuário, 06/12)

## Contexto

Até a C1.14, todo texto livre que não era comando nem registro sem barra ("comi …", "treinei …", "peso 94,3") ia direto para o agente `geral`. A C1.15 pede um roteador que devolva `{dominio, intencao, confianca}`.

Um roteador por IA acrescenta uma chamada a cada mensagem livre: mais alguns segundos e mais uso do limite da assinatura.

## Decisão

1. **O roteador é um agente (`agentes/agents/roteador.md`) que roda no Haiku.**
   - O bridge passou a ler `model:` do cabeçalho do arquivo do agente. Sem `model:`, vale o modelo padrão do Claude Code.
   - A resposta é conferida contra o esquema `Roteamento`.
2. **O roteador só entra no texto livre que sobra.** Não passam por ele:
   - comandos;
   - botões;
   - registros sem barra;
   - conversa em andamento (correção de refeição, resposta da lição);
   - mensagens curtas (até 3 palavras, como "ok" ou "valeu"), que vão direto para o `geral`.
3. **Uso do resultado (confiança mínima 0,6):**
   - Refeição descrita em texto livre ("almocei arroz, feijão e frango") vira o fluxo do `/comi`. Ele só cria um rascunho, que você confirma.
   - Registro de outro domínio (treino, peso, cintura) não é gravado. A resposta mostra o comando pronto, porque a IA nunca grava nada.
   - Pergunta ou conversa vai para o `geral`, com o domínio no pedido, e usa o tom do agente daquele domínio (`/tom`).
   - Confiança baixa ou falha do roteador cai no `geral`, como antes.
   - IA indisponível segue a regra de sempre: a mensagem fica pendente.
4. **Aceite:** 30 frases em `tests/roteador.json`, com pelo menos 90% de acerto, medido pelo `scripts/testar-roteador.ps1` contra o bridge real.

## Alternativa descartada

**Palavras-chave sem IA:** de graça e instantâneo, mas erra frases como "acho que exagerei no rodízio ontem". Continua valendo para os registros sem barra, que já não passam pelo roteador.

## Consequências

- Texto livre longo passa a fazer duas chamadas de IA: uma ao Haiku (rápida) e uma ao agente que responde. O `core.chamada_ia` registra as duas (agente `roteador`).
- Se o Haiku não estiver disponível na assinatura, basta tirar `model:` do arquivo do agente.
