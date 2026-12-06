# Security and privacy

PulsarHabits is a single-user app that runs on the owner's own PC. Its security model is based on that.

## Secrets
- All secrets (Telegram bot token, allowed `chat_id`, PostgreSQL passwords, bridge token, Healthchecks URLs) live in `%LOCALAPPDATA%\PulsarHabits\config.json`. `scripts/configurar.ps1` creates it.
- Secrets are never committed and never written to logs. HTTP client logging is kept at Warning, so URLs that carry a token are not logged.
- The backup encryption password lives in Windows Credential Manager (`cmdkey`), not in a file.

## Attack surface
- **Telegram:** long polling only, no public webhook. Updates from any chat other than the configured `chat_id` are ignored.
- **Bridge:** listens on `127.0.0.1` only. `/v2` rejects every call without the `X-Bridge-Token` header, and every call when no token is configured. Agents run with an allow-list of tools (`Read` only) and file access limited to the agents folder.
- **AI output** is untrusted. It is validated against a JSON Schema in the bridge and checked again by pure rules in the worker before anything is saved.

## Personal data
- Health data (meals, weight, measurements, body photos) stays in the local PostgreSQL database and the local media folder.
- The personal profile the agents read is kept outside the repository (`%LOCALAPPDATA%\PulsarHabits\perfil.md`, ADR 0005).

## Reporting
This is a personal portfolio project. If you find a problem, please open an issue without sensitive details. For anything sensitive, use GitHub's private vulnerability reporting on this repository.
