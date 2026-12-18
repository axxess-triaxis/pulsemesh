# PulseMesh

PulseMesh is a polyglot incident-operations platform for collecting field
reports, coordinating response, and delivering live operational updates.

## Current vertical slice

The local control room submits incidents to the .NET API. The API validates the
request, stores the incident and an outbox record together in PostgreSQL, then
publishes the versioned event to Redpanda. The Go gateway consumes broker
events, uses Redis Pub/Sub for cross-instance fan-out, and exposes `/ws`; the
Rust processor validates and forwards events; the Python service provides a
deliberately non-generative triage boundary until tenant-scoped retrieval and
model evaluation are implemented.

Local Compose uses `X-Tenant-Id` as a development-only tenant selector. Outside
Development, the API requires configured OIDC/JWT validation and derives tenant
identity from a verified claim. The UI login, RBAC, and full cross-service
tenant isolation are not complete, so the stack is not production-ready. Do not
enter real incident or personal data. See `docs/THREAT_MODEL.md` and the
deployment release gates.

## Technology map

| Area | Technology | Responsibility |
|---|---|---|
| Control room | Angular + TypeScript | Incident submission and operations feed |
| Domain API | .NET 10 + C# | Versioned REST API, PostgreSQL, transactional outbox |
| Live gateway | Go | Kafka consumer and bounded WebSocket fan-out |
| Stream processor | Rust | Version validation and processed event publication |
| AI boundary | Python + FastAPI | Advisory-only triage contract with approval guard |
| Event backbone | Redpanda by default | Local Kafka-compatible event transport |
| Apache profile | Kafka, Flink, Spark, Airflow | Optional streaming and analytics foundations |
| Data and telemetry | PostgreSQL, Redis, OpenTelemetry Collector | Durable state, gateway fan-out, OTLP intake |

## Run locally

Requirements: Docker Compose. From the repository root:

```sh
docker compose up --build
```

Open the Angular control room at `http://localhost:4200`. The API is at
`http://localhost:8080`; OpenAPI UI and JSON are at `/swagger` and
`/swagger/v1/swagger.json`. PostgreSQL, Redis, Redpanda, and the OTLP collector
are bound to `127.0.0.1` for local development. Use only synthetic incident details.
New PostgreSQL volumes use the Compose default password
`pulsemesh-local-only`. Existing volumes retain the password set when they were
initialized; set `PULSEMESH_LOCAL_DB_PASSWORD` to that same value. To discard
the local database and recreate it with the current default, run
`docker compose down -v` before starting the stack again (this deletes local
database data).

To start the optional Apache data profile:

```sh
docker compose -f docker-compose.yml -f docker-compose.apache.yml --profile apache up --build
```

Set `PULSEMESH_KAFKA_BOOTSTRAP_SERVERS=kafka:29092` in the shell before
starting that profile to direct the application services to Apache Kafka rather
than Redpanda. Redpanda remains the default. See `infra/apache/README.md`.

## Repository layout

```text
apps/web/                    Angular control room
services/api/                .NET REST API and outbox publisher
services/live-gateway/       Go WebSocket gateway
services/stream-processor/   Rust Kafka event processor
services/ai/                 Python FastAPI triage boundary
contracts/                   Versioned event schemas and fixtures
tests/                       Contract, unit, integration, e2e, and load structure
infra/                       Compose, OpenTelemetry, Helm, Terraform, Apache
docs/                        Architecture, SLOs, threat model, implementation plan
```

## Checks

```sh
python -m pip install -r tests/contracts/requirements.txt
python -m unittest discover -s tests/contracts
python -m pip install -r services/ai/requirements-dev.txt
python -m pytest services/ai/tests
```

Each language service has its own build/test toolchain. Integration, browser,
and load suites are separate from fast contract tests; see `tests/README.md`.

## Project status

The backlog in `docs/IMPLEMENTATION_PLAN.md` is the authoritative delivery
sequence. Authentication/OIDC, production tenant isolation, complete audit
workflows, AI retrieval, Apache Iceberg jobs, cross-service tracing, deployment
hardening, and measured production SLOs are not yet complete.
See `docs/KUBERNETES_RUNBOOK.md` for the AKS development environment and
`docs/DEPLOYMENT_PLAN.md` for the recommended AWS target architecture,
release gates, and staged path to production.

## License

MIT
