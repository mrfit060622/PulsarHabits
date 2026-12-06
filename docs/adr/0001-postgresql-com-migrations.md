# ADR 0001: PostgreSQL com migrations no lugar do SQLite

- **Data:** 02/12/2026
- **Status:** aceito (aprovado pelo usuário em 02/12)
- **Tarefa:** C1.02

## Contexto
O MVP da Parte A usou SQLite com `EnsureCreated` para entregar em uma noite, sem instalação. Isso tem um limite: o `EnsureCreated` não altera um banco que já existe. Por causa disso, duas coisas foram parar em chave-valor na tabela `configuracao`:
- os exercícios incluídos pelo usuário (`exercicio:<codigo>`);
- o último `/treinei`, guardado para o `/desfazer` (`ultimo_treinei`).

As Etapas 2 e 3 (estudo, relatórios, novas regras) precisam de tabelas novas sem perder dados.

## Decisão
- **PostgreSQL 18** como serviço do Windows (`postgresql-18`, automático), ouvindo só em `localhost`. O banco é `pulsar_habits`, com dono `pulsar_app` (usuário próprio, não o `postgres`). As senhas ficam só em `%LOCALAPPDATA%\PulsarHabits\config.json` (`POSTGRES_APP_PASSWORD`, `POSTGRES_ADMIN_PASSWORD`).
- **Migrations do EF Core** (Npgsql), aplicadas pelo próprio worker ao iniciar (`Database.Migrate()`). Também é possível recriar o banco do zero com `dotnet ef database update`.
- **Esquemas por área:**
  - `core`: entrada, saída, perfil, configuração, chamada à IA, alerta e rotina;
  - `nutricao`: refeição e item;
  - `corpo`: medida e foto;
  - `treino`: sessão, série, exercício incluído e registro de `/treinei`.
- **Nomes em snake_case** nas colunas (EFCore.NamingConventions), para facilitar SQL manual e relatórios.
- **Datas:** `DateTime` sempre em UTC (`timestamptz`), com um conversor global. Datas de calendário continuam `DateOnly` (`date`).
- **Dívidas pagas:** `treino.exercicio` substitui as chaves `exercicio:*`. `treino.registro_treinei` (um por `/treinei`, com as séries ligadas a ele) substitui `ultimo_treinei` e permite desfazer mais de um `/treinei` em sequência.
- **Dados do MVP** importados do `sistema.db` com os mesmos ids, por `PulsarHabits.exe --importar-sqlite <arquivo>`. O `.db` fica guardado como cópia.
- **Backup:** `pg_dump` em formato custom, no lugar do `VACUUM INTO`.
- **Testes** continuam em SQLite em memória, porque o modelo é o mesmo e são rápidos. O caminho real (migrations e importação) é conferido contra o PostgreSQL local.

## Consequências
- O PC precisa do serviço `postgresql-18` rodando. Ele sobe com o Windows, antes do worker.
- Mudar o modelo passa a exigir `dotnet ef migrations add <Nome>` no mesmo commit.
- A restauração passa a usar `pg_restore`. O teste de restauração fica na C1.12.
