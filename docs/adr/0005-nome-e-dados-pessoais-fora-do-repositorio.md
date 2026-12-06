# ADR 0005 — Nome PulsarHabits e dados pessoais fora do repositório

**Data:** 06/12/2026 · **Status:** aceito (usuário, 06/12)

## Contexto
O projeto vai para um repositório público no GitHub, como portfólio. O nome provisório "Sistema Pessoal" não identifica o produto. O prompt comum dos agentes (`agentes/CLAUDE.md`) e os docs traziam dados pessoais do usuário: nome, idade, cidade, profissão, metas físicas, medidas e o nome do bot.

## Decisão
1. **Nome:** PulsarHabits em tudo: solução, projetos, namespaces, serviço do Windows, tarefas agendadas, pastas (`C:\PulsarHabits`, `%LOCALAPPDATA%\PulsarHabits`), banco `pulsar_habits` e usuário `pulsar_app`. Prefixo das variáveis de ambiente: `PH_`. A instalação existente é migrada uma vez por `scripts/migrar-para-pulsarhabits.ps1`.
2. **Perfil pessoal fora do git:** o bridge lê `%LOCALAPPDATA%\PulsarHabits\perfil.md` (ou `PH_PERFIL`) a cada chamada e junta ao prompt comum, na seção "Perfil do usuário". Sem o arquivo, os agentes não presumem nada. O repositório traz só o modelo `agentes/perfil.exemplo.md`.
3. **Docs sem dados pessoais:** decisões atribuídas ao "usuário"; medidas e metas reais substituídas por descrições.

## Consequências
- O repositório pode ser público sem expor dados de saúde. Quem clonar escreve o próprio perfil.
- Mudar o perfil não exige commit nem publicação: vale na próxima chamada.
- Configuração, banco e mídia continuam só na máquina (já era assim).
- A pasta local do projeto pode continuar com o nome antigo; nada depende dela além da venv do bridge.
