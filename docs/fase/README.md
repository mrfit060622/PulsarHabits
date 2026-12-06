# PulsarHabits de Agentes — Guia de Desenvolvimento

Base oficial para construir o sistema. Cada fase tem um arquivo com etapas, tarefas, entregáveis e critérios de aceite.
Uma tarefa só está concluída quando cumpre o critério de aceite dela **e** a Definição de Pronto global (abaixo).

| Arquivo | Fase | Período alvo | Critério de passagem |
|---|---|---|---|
| `01-curto-prazo-mvp.md` — Parte A | MVP de hoje: fatia de ponta a ponta | 29 → 30/nov/2026, até 3h | Critério de entrega A.2 |
| `01-curto-prazo-mvp.md` — Parte B | Evolução do MVP | dez/2026 a fev/2027 | 14 dias seguidos de uso, fotos e alertas funcionando, nenhuma perda de dado |
| `02-medio-prazo.md` | Médio prazo: voz, inglês e carreira | mar a mai/2027 | 4 semanas de inglês diário e relatório de maio pronto para a revisão da meta |
| `03-longo-prazo.md` | Longo prazo: vida inteira no sistema | a partir de jun/2027 | Por item (cada um tem o seu) |

As datas são alvo; o critério de passagem é o que manda. Nada de uma fase começa antes da anterior passar.

Documentos de origem (claude.ai): *Escopo — PulsarHabits de Agentes* e *Proposta final — PulsarHabits de Agentes*. Se este guia e a proposta divergirem, atualize os dois na mesma hora.

---

## 1. O que estamos construindo

Um bot de Telegram rodando no PC pessoal (Windows) que:

- recebe texto, foto e (depois) áudio;
- grava tudo num PostgreSQL: comida (com estimativa por foto), corpo (medidas e fotos), treino, estudo, mensagens;
- usa especialistas (agentes do Claude Code) servidos por um **bridge** local, na assinatura do Claude;
- manda cobranças, alertas e parabéns **gerados a partir dos dados** por um motor de regras;
- gera **relatório mensal** por área (Estudo, Treino, Físico) no formato de ficha com nível 0–10.

## 2. Decisões fixas

| Tema | Decisão |
|---|---|
| Canal | Telegram, *long polling* (sem domínio, sem porta aberta) |
| Hospedagem | PC pessoal com Windows; pode desligar, o sistema retoma sem perder dados |
| IA | Claude na assinatura, via bridge `claude_sdk` evoluído (Claude Agent SDK, Python) |
| Especialistas | Agentes do Claude Code em arquivos Markdown; especialista novo = arquivo novo |
| Dados | PostgreSQL como fonte única, inclusive o estudo (a planilha vira exportação semanal) |
| Quem grava | Só o .NET grava no banco. O Claude devolve JSON validado por esquema |
| Mensagens | Regra decide quando e por quê; a IA só redige. Máximo 4 proativas por dia; domingo sem cobrança |
| Código | Um projeto .NET 8 (Worker + Minimal API) com pastas por área; um projeto de testes |
| Sem | Clean Architecture em camadas, Hangfire, MediatR, Repository pattern, RabbitMQ, Docker |

Mudou uma decisão? Registre um ADR em `docs/adr/` antes de mudar o código.

## 3. Estrutura do repositório

```
PulsarHabits\
  src\PulsarHabits\          um projeto: Worker + Minimal API
    Telegram\                  polling, entrada durável, outbox, comandos
    Nutricao\                  refeições, fotos de comida, metas
    Corpo\                     medidas, fotos de progresso
    Treino\                    sessões, séries, boxe, plano
    Estudo\                    temas, cartões, revisões, sessões
    Alertas\                   motor de regras e regras
    Relatorios\                resumo semanal e relatório mensal
    Rotinas\                   agendador próprio
    IA\                        IAiEngine, cliente do bridge, esquemas JSON
    Dados\                     DbContext, migrations, importador da planilha
    Configuracao\              limites e metas configuráveis
  tests\PulsarHabits.Tests\
  bridge\                      claude_sdk evoluído (Python)
  agentes\                     CLAUDE.md e .claude\agents\
  docs\adr\                    decisões registradas
  docs\fase\                   estes guias
```

Regras de organização:

- Regras de negócio (repetição espaçada, regras de alerta, cálculo de metas, níveis 0–10) em **classes puras**, sem banco e sem IA, com teste.
- Interface só onde há troca real: `IAiEngine` e `ICanalMensagens`.
- Cada pasta conhece só o que precisa. Área nova = pasta nova.

## 4. Convenções

- **Banco:** esquemas `core`, `nutricao`, `corpo`, `treino`, `estudo`, `relatorio`. Nomes em português, `snake_case`. Nada se apaga: registros são desativados (`ativo = false`). Datas em UTC no banco, exibidas em `America/Sao_Paulo`.
- **Migrations:** uma por tarefa que muda o banco, com nome descritivo.
- **Configuração:** limites (80% de proteína, 15% de calorias, 1% de perda etc.) na tabela `core.configuracao`, nunca fixos no código.
- **Segredos:** token do Telegram, token do bridge e senha do backup em variáveis de ambiente ou no Windows Credential Manager. Nunca no git.
- **Logs:** estruturados (Serilog), em arquivo com rotação; cada mensagem recebida ganha um id de correlação que acompanha até a resposta.
- **Git:** `main` sempre funcionando; uma branch por tarefa (`c1-03-bridge-sessao`); PR mesmo trabalhando sozinho, para o CI rodar.
- **Commits e README em inglês** (treino de inglês e portfólio). Documentos de fase em português.

## 5. Definição de Pronto (vale para toda tarefa)

- [ ] Critério de aceite da tarefa cumprido e demonstrado
- [ ] Testes automatizados para toda regra de negócio nova; CI verde
- [ ] Nenhum segredo no repositório
- [ ] Falha tratada: o que acontece se o bridge, o banco ou o Telegram estiverem fora?
- [ ] Nada se perde se o PC desligar no meio (entrada durável / outbox respeitados)
- [ ] Log útil para diagnosticar o caso de erro
- [ ] Documentação atualizada (este guia, ADR se houve decisão, README)

## 6. Como usar este guia no dia a dia

1. Abra o arquivo da fase atual e pegue a próxima tarefa não marcada, na ordem.
2. Crie a branch com o ID da tarefa.
3. Ao terminar, marque `[x]` na tarefa e anote a data e o PR.
4. Ao fim de cada etapa, rode a **checagem da etapa** (lista no fim de cada etapa) antes de seguir.
5. Ao fim da fase, rode a **checagem de passagem** do arquivo da fase.

Com o Claude Code: abra a pasta do repositório e peça "implemente a tarefa C1.03 conforme docs/fase/01-curto-prazo-mvp.md". O critério de aceite é o contrato.
