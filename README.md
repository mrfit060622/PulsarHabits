# PulsarHabits

[![ci](https://github.com/mrfit060622/PulsarHabits/actions/workflows/ci.yml/badge.svg)](https://github.com/mrfit060622/PulsarHabits/actions/workflows/ci.yml)
![.NET 8](https://img.shields.io/badge/.NET-8-512BD4)
![PostgreSQL 18](https://img.shields.io/badge/PostgreSQL-18-336791)
![Python 3.12](https://img.shields.io/badge/Python-3.12-3776AB)
![Claude Agent SDK](https://img.shields.io/badge/Claude-Agent%20SDK-D97757)
![License: MIT](https://img.shields.io/badge/license-MIT-green)

> 🇧🇷 [Leia em português](README.pt-BR.md)

**A personal operating system for self-improvement, built around how people actually learn.** PulsarHabits runs in Telegram. It tracks body, training, nutrition, study, English, career, sleep and money, and coaches you from your own data. Every part of it uses a proven learning technique: spaced repetition, active recall, deliberate practice, progressive overload, evidence-based mastery and regular reflection.

Snap a photo of your plate and get calories and protein with an honest range. Log a workout in plain text and get today's load. Study a topic in three steps and only move up a level when you can prove it. On the 1st of each month you get a report card for each area, scored 0–10 and backed by scientific references.

**The core design rule: rules decide, AI only estimates and writes.** Language models read photos, interpret free text and voice, run lessons and draft messages. Every number that matters (goals, levels, records, intervals, alerts, what gets saved) comes from pure, unit-tested C# rules.

---

## Learning by design

PulsarHabits is a learning system before it is a tracker. Each technique below is built into the rules, not left to willpower.

| Technique | Where it lives |
|---|---|
| **Spaced repetition** | Study and English flashcards on 1 → 3 → 7 → 16 → 35 day intervals. "Remembered" moves a card forward, "Forgot" sends it back to day 1. |
| **Active recall** | `/revisar` shows only the question. You answer in your own words before seeing the expected answer, and a reviewer agent explains the gap. |
| **Learn → Practice → Prove** | `/estudar` runs a three-step session, one question per message, with examples from real work. It ends with evidence, recurring mistakes and an action to take at work. |
| **Mastery only with evidence** | A topic moves Not started → Understand → Apply → Master only with recorded evidence. A mastered topic that fails a card drops back to Apply. |
| **Prerequisite graph** | The next concept is the one whose prerequisites you already apply, in the current phase, by priority. |
| **Plateau detection** | Three sessions without progress on a topic trigger "change your approach". |
| **Transfer to real work** | Each study session produces a work action (where, deadline, result). Learning counts when it shows up on the job. |
| **Deliberate practice and progressive overload** | Double progression: same load until you reach the top of the rep range, then load goes up. Personal records are tracked with Epley 1RM. The same idea of small, measurable increments applies to study and English. |
| **Tight feedback loops** | Every log gets an immediate, number-based answer: daily totals, comparison with the last session, the trend of the 7-day average. |
| **Minimum effective dose** | 30 minutes of English a day, short audio lessons on the commute, at most 5 review cards on light days. |
| **Implementation intentions** | Fixed cues: 5:40 workout brief, 12:00 lunch photo, 20:00 English, 21:00 check-in, Sunday weekly review. |
| **Low friction** | Photo first, one-tap buttons, voice logging, free text understood by a router. Logging takes seconds. |
| **Accountability ladder** | First miss gets a neutral reminder. The second in a week gets a direct nudge with the number. The third gets a coach who points out the pattern and offers a smaller goal. |
| **Reflection and metacognition** | Weekly review with charts. A monthly report card per area with trends, patterns across areas, up to 3 improvements, up to 3 tips and goals that turn into next month's rules. |
| **Honest measurement** | Estimates always come as ranges. No body-fat guesses from photos. Comparisons cite their source. |

## Crossing disciplines

The project is deliberately cross-disciplinary. Each area of tech solves a real problem in the product:

- **Backend engineering (.NET):** a durable inbox, an outbox, idempotent processing and a scheduler that catches up after the PC was off.
- **Data engineering:** a PostgreSQL schema per domain, migrations, monthly snapshots, SQL pattern mining across areas (sleep × load, study days × missed workouts, protein × waist) and spreadsheet import and export.
- **AI engineering:** specialist agents defined in Markdown, JSON Schema contracts, a small model as a router, per-agent model choice, acceptance suites against the real model and a guard that rejects AI text containing numbers absent from the data.
- **SRE and DevOps:** a Windows service with restart-on-failure, a supervised bridge, Healthchecks.io pings, nightly backups with an automated monthly restore test, and CI.
- **Product and UX:** a chat interface with buttons, limits on proactive messages, quiet days, tone settings and an undo command.
- **Domain science:** sports science (volume per muscle group, progression, strength standards), nutrition (Mifflin-St Jeor, protein targets, calorie floor) and learning science (all of the techniques above).

## Features

| Area | What it does |
|---|---|
| **Nutrition** | Meal photo, text or voice → itemized estimate with min–max ranges → Confirm or Correct. It learns your usual portions from corrections. Daily totals against the goal, and calories checked against the current phase (cut, maintenance, bulk). |
| **Training** | Free-text and voice logging with a standardized exercise catalog. Weekly boxing and strength plan generated by an agent and validated by rules (each group trained twice a week, 10+ weekly sets per group). Today's workout with suggested loads, personal records and boxing logged by block: rounds, round time, focus, effort. |
| **Body** | Conversational profile → goals with a configurable calorie floor. Weight with a 7-day moving average and weekly rate, waist, waist-to-height ratio, and a guided progress photo every 14 days compared pose by pose. Photos are encrypted at rest. |
| **Study** | Topics with phases, priorities and prerequisites. Three-step sessions, spaced-repetition cards, evidence-based levels, work actions and a weekly `.xlsx` export. The original study spreadsheet is imported idempotently. |
| **English** | Daily 30-minute lessons on English for tech work, written answers corrected with scores, audio lessons for the commute that you answer by voice, and cards that feed the same spaced-repetition engine. |
| **Career** | Applications, interviews and a weekly application goal. Mock technical interviews in English by voice, and a résumé review linked to what the study module proves. |
| **Habits and coaching** | Sleep and energy tracking. Twelve plus rules with priorities, cooldowns and deduplication. At most 4 proactive messages a day, quiet Sundays, `/pausa`, `/silencio` and a configurable tone. One new habit at a time, proposed from your own patterns. |
| **Reports** | Weekly summary with charts. Monthly RPG-style report card per area (Study with English, Training, Body), scored 0–10 with arrows against last month, rendered as an image. Patterns across areas and comparisons with cited scientific references. |
| **Finance** | Expenses by text, voice or CSV statement, categorized by an agent with confirmation. Budgets per category, reserve goals and alerts. Explains trade-offs and never recommends specific assets. |
| **Interfaces** | Telegram first, with a WhatsApp Cloud API adapter behind `ICanalMensagens`. Read-only local web dashboard. Voice in (local Whisper) and voice out. |
| **AI engines** | The bridge uses the Claude subscription through the Claude Agent SDK. An `ApiEngine` uses the Anthropic API with a monthly spending cap and cost per call. Mixed mode falls back to the API when the subscription hits its limit. |

## Architecture

```mermaid
flowchart LR
    U((You)) -- text · photo · voice --> TG[Telegram / WhatsApp]
    TG -- long polling --> IN[(Durable inbox)]
    IN --> W[.NET 8 worker<br/>Windows service]
    W --> RULES[Pure rules<br/>goals · levels · intervals · records · alerts]
    W -- JSON contract + schema --> BR[Python bridge · 127.0.0.1]
    BR -- Claude Agent SDK --> AG[Agents<br/>nutrition · training · teacher · reviewer<br/>english · career · analyst · router]
    W -. fallback .-> API[Anthropic API engine]
    W --> STT[Local Whisper]
    W --> DB[(PostgreSQL 18<br/>schemas per domain)]
    W --> REP[Reports<br/>charts · report cards]
    W --> WEB[Read-only dashboard]
    W --> OUT[(Outbox)] -- retry · rate limit --> TG
    SCH[Scheduler] --> W
```

**Reliability**
- **Durable inbox.** Every update is stored before the Telegram offset moves forward. If the PC turns off, nothing is lost.
- **Outbox.** Every reply is stored before it is sent. Network failures pause sending without losing order, HTTP 429 is respected, and only messages Telegram rejects are dropped.
- **AI down?** The message stays pending and is reprocessed later. You are warned once, with the reason.
- **Self-healing.** The worker is a Windows service with restart-on-failure, the bridge has its own supervisor, and Healthchecks.io pings are optional.
- **Backups.** Nightly encrypted `pg_dump` plus media to a synced folder, with an automated monthly restore test.

**AI boundary**
- Each agent is a Markdown file. Answers are JSON validated against a JSON Schema. A response outside the schema gets one correction round, then fails.
- Agents never write to the database. The worker validates and saves, and anything with consequences needs a one-tap confirmation.
- Messages written by the AI may only contain numbers that exist in the data.
- Acceptance suites run against the real model: free-text routing (30 phrases), workout parsing (20 phrases) and photo estimates checked against 20 meals weighed on a kitchen scale.

## Tech stack

- **Worker:** .NET 8 hosted service, EF Core 8 + Npgsql, Serilog with correlation ids, ClosedXML, ScottPlot, Playwright for report rendering. Minimal by choice: no MediatR, no repository layer, no Docker.
- **Database:** PostgreSQL 18 with schemas per domain (`core`, `nutricao`, `corpo`, `treino`, `estudo`, `carreira`, `financas`, `relatorio`) and migrations applied at startup.
- **Bridge:** Python 3.12, Starlette, Claude Agent SDK, JSON Schema validation, per-agent model choice (a small model for routing).
- **Voice:** local Whisper transcription and local speech synthesis.
- **Tests:** hundreds of xUnit tests (rules in-process, flows on in-memory SQLite), pytest for the bridge, model acceptance suites and CI on GitHub Actions.

## Decisions

Architecture decisions are recorded as short ADRs in [`docs/adr/`](docs/adr). The plan by phase, with acceptance criteria and a delivery log, is in [`docs/fase/`](docs/fase) (in Portuguese).

## Running it

Requirements: Windows, .NET 8 SDK, PostgreSQL 18, Python 3.11+, [Claude Code](https://claude.com/claude-code) installed and logged in for your user, and a Telegram bot token from @BotFather.

```powershell
powershell -ExecutionPolicy Bypass -File scripts\configurar.ps1        # token, chat_id, backup folder → %LOCALAPPDATA%\PulsarHabits\config.json
powershell -ExecutionPolicy Bypass -File scripts\publicar.ps1          # tests + publish + bridge venv
powershell -ExecutionPolicy Bypass -File scripts\instalar-tarefas.ps1  # bridge on Windows startup
powershell -ExecutionPolicy Bypass -File scripts\instalar-servico.ps1  # worker as a Windows service (admin)
```

Optional: copy `agentes/perfil.exemplo.md` to `%LOCALAPPDATA%\PulsarHabits\perfil.md` and describe yourself. All agents read it.

```powershell
dotnet test PulsarHabits.sln
bridge\.venv\Scripts\python.exe -m pytest -q bridge\tests
```

## Security and privacy

- Secrets live only in `%LOCALAPPDATA%\PulsarHabits\config.json` and Windows Credential Manager. They are never committed and never logged.
- The bot answers only to the configured chat. The bridge listens on `127.0.0.1` and requires a token.
- Health, study and finance data stay on the machine. Media is encrypted at rest. See [SECURITY.md](SECURITY.md).

## Disclaimer

PulsarHabits is a personal project, not medical, nutritional or financial advice. Photo estimates are ranges, not measurements. The agents follow hard limits: never below the calorie floor, never more than 1% of body weight lost per week, and pain or injury means stop and see a professional.

## License

[MIT](LICENSE)
