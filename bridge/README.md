# Bridge v2 (Claude Agent SDK)

Local server on `127.0.0.1:8765` that runs Claude through the Claude Code login of this Windows user (the subscription, not the API).
Contract frozen on 03/12/2026 (C1.03). Request examples live in `exemplos/`.

## Endpoints

| Method | Path | Auth | What it does |
|---|---|---|---|
| GET | `/health` | none | Process alive. Returns `{"status":"ok","token":true}` (`token` = a token is configured). |
| GET | `/health/profundo` | none | Minimal call to Claude. The result is cached for 1 hour so it does not spend the subscription. |
| POST | `/chat` | none | Legacy v1 contract (PsyCortex): `{"prompt"}` → `{"response"}`. |
| POST | `/v2/executar` | `X-Bridge-Token` | PulsarHabits contract, below. |

## `POST /v2/executar`

```jsonc
// Header: X-Bridge-Token: <BRIDGE_TOKEN from %LOCALAPPDATA%\PulsarHabits\config.json>
{
  "agente": "nutricao",          // file agentes/agents/<agente>.md; [a-z0-9_-]{1,40}
  "prompt": "task text",
  "contexto": { },               // data assembled by .NET; appended as "CONTEXTO"
  "arquivos": ["C:/.../foto.jpg"],  // images; copied to agentes/_tmp and deleted after the call
  "ferramentas": ["Read"],       // optional; only "Read" is allowed. Default: ["Read"] if there are files, else []
  "max_turnos": 4,               // default: 4 with tools, 1 without
  "sessao_id": "…",              // optional; resumes a previous session
  "esquema_json": { },           // optional JSON Schema (draft 2020-12) for the answer
  "timeout_s": 180               // default 180, max 600
}
```

Success:
```jsonc
{ "ok": true, "texto": "raw answer", "json": { } /* parsed object or null */, "sessao_id": "…",
  "turnos": 1, "duracao_ms": 12345, "corrigido": true /* only when the schema retry was needed */ }
```

Failure (HTTP 200 unless noted):
```jsonc
{ "ok": false, "erro": { "tipo": "…", "mensagem": "…" }, "duracao_ms": 123 }
```

| `tipo` | Meaning | Worker behaviour |
|---|---|---|
| `limite` | Subscription usage limit / overloaded (429, 529) | message stays pending, retried later |
| `login` | Claude Code login expired or invalid | pending |
| `timeout` | Call exceeded `timeout_s`, or waited more than 300 s in the queue | retried once at once, then pending |
| `rede` | No connection to Anthropic (DNS, refused, reset) | pending |
| `auth` | Missing or wrong `X-Bridge-Token` (HTTP 401) | pending |
| `esquema_invalido` | Answer did not match `esquema_json` even after one correction request; `texto` carries the last answer | call fails |
| `invalido` | Bad request: agent name, missing file, tool not allowed, malformed schema (HTTP 400 for validation errors) | call fails |
| `interno` | Anything else (includes `error_max_turns`) | retried once at once, then call fails |

Worker side (`ClaudeBridgeEngine`): every attempt is a row in `core.chamada_ia`. For pending errors the user gets one notice per outage (`AvisoIa`), not one per message.

## Rules

- **System prompt:** `agentes/CLAUDE.md` + body of `agentes/agents/<agente>.md`, read on every call, so editing an agent needs no restart. User and project settings are not loaded (`setting_sources=[]`).
- **Schema:** when `esquema_json` is sent, the schema is appended to the prompt. The answer is parsed (plain JSON, a ```` ```json ```` block, or JSON surrounded by text) and validated. If it is invalid, the bridge asks once, in the same session, for a corrected JSON with the validation errors. If that also fails, it returns `esquema_invalido`.
- **Read:** a `PreToolUse` hook denies any `Read` outside `agentes/_tmp`, including `..` tricks.
- **One call at a time:** a semaphore serialises calls. A call waits at most 300 s in the queue.
- **Token:** `/v2` refuses every call when no token is configured. The token comes from `PH_BRIDGE_TOKEN` or `BRIDGE_TOKEN` in the PulsarHabits `config.json` (created by `scripts\configurar.ps1`). It is never logged.
- **Logs:** `logs/bridge.log` (server) and `logs/supervisor.log`, rotating at 2 MB × 5.

## Running

- `python claude_bridge.py` starts a **supervisor** that runs the server as a child process. If the child dies, the supervisor restarts it after 5 s, doubling up to 120 s while it keeps crashing on start. If the supervisor stops (for example the scheduled task is stopped), the child exits too and frees the port.
- `python claude_bridge.py --servidor` runs the server alone.
- At boot: the Windows scheduled task "PulsarHabits - Bridge" (`scripts\instalar-tarefas.ps1`) runs it as this user, without needing a login (ADR 0003).

Tests: `.venv\Scripts\python.exe -m pytest -q tests`.
