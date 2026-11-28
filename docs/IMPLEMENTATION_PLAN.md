# PulseMesh implementation backlog

This is the working backlog for an incident-operations platform, organized around
observable vertical slices. The first milestone is intentionally small: submit
an incident in the control room, persist it through the API, and publish its
versioned event through a durable outbox to a Kafka-compatible broker.

## Milestone 1 — local incident submission

- [x] Define versioned JSON event schemas and representative fixtures.
- [x] Scaffold the Angular control room and incident submission/list flow.
- [x] Scaffold the .NET REST API, PostgreSQL persistence, and transactional outbox.
- [x] Publish outbox events to Redpanda and expose an OpenAPI document.
- [x] Add local PostgreSQL, Redis, and Redpanda infrastructure.
- [ ] Run the complete stack and cross-service acceptance test in Docker.

## Milestone 2 — live operations

- [ ] Add the Go WebSocket gateway, Kafka consumer, bounded client queues,
  reconnect behavior, tenant-scoped subscriptions, and Redis fan-out.
- [ ] Connect the Angular incident list to live updates with polling fallback.
- [ ] Add assignment, status transitions, incident timeline, and audit history.
- [ ] Define idempotency, replay, retention, dead-letter, and schema-compatibility
  policies for every event topic.

## Milestone 3 — stream processing and Apache data stack

- [ ] Add the Rust consumer/validator with schema validation, deduplication,
  deterministic severity scoring, retry policy, and dead-letter routing.
- [x] Add an optional local Apache profile with Kafka (KRaft), Flink, Spark, and
  Airflow while keeping Redpanda as the lightweight default broker.
- [ ] Add an Iceberg-compatible lakehouse/catalog path for immutable event
  history and replayable analytical datasets.
- [ ] Add tenant-safe aggregate dashboards (for example, Superset) only after
  data access rules and non-sensitive demo fixtures are established.
- [ ] Add data-quality checks, retention controls, and a documented topic and
  dataset ownership map.

## Milestone 4 — AI-assisted triage

- [ ] Scaffold the Python FastAPI service behind a provider-neutral model
  adapter; never make autonomous incident actions.
- [ ] Ground recommendations in tenant-filtered incident/runbook retrieval and
  return evidence references with every recommendation.
- [ ] Require an authenticated human approval for any suggested action; record
  approver, decision, evidence, and model/version in the audit trail.
- [ ] Add synthetic evaluation fixtures for relevance, groundedness, unsafe
  recommendations, latency, and token/cost accounting.
- [ ] Add explicit timeout, rate limit, budget cap, and model-unavailable
  behavior; do not silently substitute model output.

## Milestone 5 — identity, security, and reliability

- [x] Require JWT validation and a configured tenant claim in non-development
  API deployments; keep the tenant header development-only.
- [ ] Select an OIDC provider and implement frontend authorization-code/PKCE
  login, token lifecycle, and subject-aware RBAC.
- [ ] Enforce RBAC on incident reads, writes, assignments, approvals, and exports.
- [ ] Add tenant isolation tests across API, SQL, cache, event topics, and search.
- [ ] Write and maintain the threat model in `docs/THREAT_MODEL.md`.
- [ ] Add append-only audit events, privacy/retention rules, secret management,
  dependency scanning, and security headers.
- [ ] Define SLOs and error budgets for API availability/latency, event delivery,
  and live-update delay; add dashboards and actionable alerts.

## Milestone 6 — observability and test confidence

- [ ] Propagate trace/correlation identifiers across REST, database, broker,
  gateway, processor, and AI boundaries.
- [ ] Export OpenTelemetry traces, metrics, and structured logs using OTLP.
- [ ] Add unit tests for domain rules and event serialization.
- [ ] Add integration tests for PostgreSQL, Redis, and Kafka-compatible brokers.
- [ ] Add contract tests for OpenAPI and JSON Schema compatibility.
- [ ] Add browser end-to-end tests for submission, operator review, and approval.
- [ ] Add repeatable load tests with stated data shape, concurrency, and
  pass/fail thresholds; publish baseline benchmarks and resource assumptions.

## Milestone 7 — delivery foundations

- [x] Build a production Angular image that serves static assets as non-root
  and uses same-origin API/WebSocket paths.
- [ ] Add production-grade multi-stage images and non-root runtime users for all
  services.
- [ ] Add Kubernetes manifests and Helm values with probes, resource requests,
  network boundaries, secret references, and rollout strategy.
- [ ] Add Terraform modules for environment foundations without embedding
  credentials or automatically provisioning paid resources.
- [ ] Add CI for formatting, lint, unit, contract, integration, image, and
  infrastructure validation; keep heavyweight suites separately selectable.
- [ ] Document local setup, architecture, operational playbooks, SLOs, and
  benchmark methodology in the engineering README.

## Test and release gates

Each milestone must include focused tests for its changed boundary. Do not
declare production readiness from a scaffold: identity, tenant isolation,
threat-model review, dependency pinning, load evidence, and deployment
configuration remain explicit release gates.
