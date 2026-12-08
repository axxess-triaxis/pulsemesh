# AGENTS.md

Guidance for AI coding agents (Claude Code, Codex, Copilot, Cursor and others) working in this repository.

## Purpose

PulseMesh is a polyglot incident-operations platform: an Angular control room, a .NET API with a PostgreSQL outbox, Redpanda/Kafka events, a Go WebSocket gateway, a Rust stream processor and an advisory-only Python triage service.

## Repository map

- `apps/web/`: Angular control room
- `services/api/`, `services/api.tests/`: .NET 10 API and its tests
- `services/live-gateway/`: Go WebSocket gateway
- `services/stream-processor/`: Rust stream processor
- `services/ai/`: Python FastAPI triage service
- `contracts/`: JSON Schema event and model contracts
- `infra/`: Compose, Helm, Kubernetes, Terraform, observability
- `tests/`: contracts, docs, e2e, integration, load, unit

## Commands

```bash
# Run only the part you change; CONTRIBUTING.md lists the exact CI commands and directories
python -m unittest discover -s tests/contracts
python -m pytest services/ai/tests
dotnet test services/api.tests/PulseMesh.Api.Tests.csproj
```

## CI

`ci.yml` runs every suite on pull requests. `tests/docs/test_contributing.py` fails if CI and `CONTRIBUTING.md` disagree.

## Rules

- Use only synthetic incident data in code, fixtures, tests and screenshots.
- Never commit secrets; Compose defaults are development-only.
- The Python triage service is advisory only and sits behind an approval guard.
- If you change a CI command, update `CONTRIBUTING.md` in the same change.
- Update `docs/ROADMAP_STATUS.md` when a change moves a roadmap item.
- Never commit secrets, tokens or `.env` files; document new variables by name only.
- Keep changes small and focused; match the style of the surrounding code.

## Further reading

- `CONTRIBUTING.md`: setup and every CI command
- `docs/architecture.md`
- `docs/THREAT_MODEL.md`
- `docs/SLOS.md`
