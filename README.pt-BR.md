# PulsarHabits

> 🇺🇸 [Read in English](README.md)

Um coach pessoal de hábitos no Telegram. Foto do prato → calorias e proteína com faixa honesta. Treino em texto livre → progressão de carga e recordes. Peso, cintura e fotos do corpo. Cobrança só quando os dados mostram que você está saindo do trilho.

Roda num PC com Windows: worker .NET 8 como serviço, PostgreSQL 18 e um bridge Python local que conversa com o Claude pelo Claude Agent SDK.

**Regra de ouro: regra decide, IA só estima e redige.** O modelo lê fotos, interpreta texto e escreve mensagens. Todo número que importa (metas, recordes, sequências, alertas, o que é gravado) sai de regras puras em C#, com teste.

## Comandos no Telegram

| Comando | O que faz |
|---|---|
| `/perfil` | conversa de perfil → metas de kcal e proteína (piso configurável: `/perfil piso 1900`) |
| foto | Refeição (estimativa + Confirmar/Corrigir) ou Corpo (comparação com a anterior da mesma pose) |
| `/comi arroz, feijão, 150 g de frango` | refeição por texto |
| `/hoje` | calorias e proteína do dia contra a meta |
| `/porcoes` | porções que o sistema aprendeu com as suas correções |
| `/peso 92,4` · `/cintura 101` | medidas (média de 7 dias e ritmo semanal) |
| `/treinei Supino reto barra 3x8 60kg, boxe 6 rounds de 3 min` | registra treino (nome fora do padrão volta corrigido para confirmar) |
| `/treino` | treino de hoje do plano com carga sugerida, últimos treinos, séries da semana |
| `/plano` · `/plano novo [pedido]` | plano semanal de boxe + musculação, versionado |
| `/recordes` · `/boxe` | melhores marcas (1RM estimado) · resumo do boxe em 4 semanas |
| `/exercicios` | nomes padrão dos exercícios |
| `/ingles` | lição do dia, correção de escrita e revisão de cartões |
| `/desfazer` | apaga o último registro, com confirmação |
| `/pausa 3d` · `/silencio 3h` · `/tom` · `/status` | pausa cobranças · silêncio total · tom dos agentes · saúde do sistema |

Texto livre sem comando passa por um roteador (modelo pequeno): refeição vira rascunho, "me pesei e deu 93,8" vira sugestão de `/peso`, o resto vira conversa.

## Como funciona

- **Entrada durável:** cada update do Telegram é gravado antes de confirmar o offset.
- **Outbox:** toda resposta é gravada antes do envio; rede fora só pausa, sem perder a ordem.
- **IA fora do ar:** a mensagem fica pendente e é reprocessada; um aviso só, com o motivo.
- **Limite:** no máximo 4 mensagens proativas por dia; domingo sem cobrança; o excedente vai para o resumo das 21h.
- **Backup:** `pg_dump -Fc` e mídia nova para a pasta da nuvem, com teste de restauração mensal automático.

## Onde ficam as coisas

| O quê | Onde |
|---|---|
| Configuração (tokens, senhas) | `%LOCALAPPDATA%\PulsarHabits\config.json` (fora do repositório) |
| Perfil pessoal para os agentes | `%LOCALAPPDATA%\PulsarHabits\perfil.md` (modelo: `agentes/perfil.exemplo.md`) |
| Banco | PostgreSQL local `pulsar_habits` (usuário `pulsar_app`) |
| Fotos e logs do worker | `%LOCALAPPDATA%\PulsarHabits\midia\` e `\logs\` |
| Agentes | `agentes/CLAUDE.md` e `agentes/agents/*.md` |
| Decisões | `docs/adr/` |
| Plano por fase e pendências | `docs/fase/` e `docs/validacao-e-pendencias.md` |

## Rodar

Pré-requisitos: Windows, .NET 8 SDK, PostgreSQL 18, Python 3.11+, Claude Code instalado e logado no seu usuário, e um bot do Telegram (@BotFather).

```powershell
powershell -ExecutionPolicy Bypass -File scripts\configurar.ps1        # token, chat_id, pasta de backup
powershell -ExecutionPolicy Bypass -File scripts\publicar.ps1          # testes + publish + venv do bridge
powershell -ExecutionPolicy Bypass -File scripts\instalar-tarefas.ps1  # bridge sobe com o Windows
powershell -ExecutionPolicy Bypass -File scripts\instalar-servico.ps1  # worker como serviço (administrador)
```

Testes: `dotnet test PulsarHabits.sln` e `bridge\.venv\Scripts\python.exe -m pytest -q bridge\tests`.
Aceite com o modelo real: `scripts\testar-roteador.ps1` e `scripts\testar-treinei.ps1`.

## Aviso

Projeto pessoal; não substitui nutricionista, médico ou educador físico. Estimativas por foto são faixas, não medidas.

## Licença

[MIT](LICENSE)
