# Roadmap status

Status of each bullet in `ROADMAP.md`, first checked against `main` at `cecfe9b`
and updated by each pull request that changes an item (last: outbox
publishing from several API replicas). Each entry cites
the files and tests that back the claim. Update this file in the same pull
request that changes an item's status.

| Label | Meaning |
|---|---|
| **Built + tested** | Code exists and automated tests in CI exercise it |
| **Built without tests** | Code exists but no automated test exercises it |
| **Stub** | A placeholder, README, or partial skeleton only |
| **Missing** | Nothing in the repository yet |

Where a bullet covers several things with different statuses, it is split.

## Summary

| Phase | Built + tested | Built without tests | Stub | Missing |
|---|---|---|---|---|
| 1. Contracts and local foundation | 6 | 1 | 0 | 0 |
| 2. Domain API | 4 | 2 | 0 | 2 |
| 3. Control room | 2 | 0 | 0 | 4 |
| 4. Live delivery | 1 | 2 | 0 | 2 |
| 5. Stream processing | 2 | 0 | 0 | 4 |
| 6. Production practices | 2 | 6 | 0 | 5 |

Counts are per split item, so they add up to more than the number of bullets.

Phase 1 has no Missing items; its one gap is that `README.md` has no test.
Earliest Missing items: Phase 2 update and close operations, and EF Core
migrations with integration tests.

## Phase 1: Contracts and local foundation

**Define the incident, assignment, and field-report domain models**

- Incident: **Built + tested.** `services/api/IncidentDbContext.cs` (`Incident`),
  `services/api/Models.cs` (`CreateIncidentRequest`, `IncidentSubmittedEvent`),
  `contracts/events/incident-submitted.v1.schema.json`. Tests:
  `IncidentContractTests.RequestValidationRejectsInvalidSeverityAndMissingDescription`,
  `test_incident_event.test_schema_rejects_unknown_severity`, Rust
  `tests::accepts_a_valid_submitted_event` and `tests::rejects_unknown_severity`.
- Assignment: **Built + tested** as a contract.
  `contracts/models/assignment.v1.schema.json` and its example. The API
  stores and serves assignments in this shape (see Phase 2, Assign). Tests in
  `tests/contracts/test_domain_models.py`: `AssignmentModelTests` (7 tests,
  covering role, assignee type, released/active timing, tenant length, and
  UUID ids) and the shared `DomainModelSchemaTests`.
- Field report: **Built + tested** as a contract.
  `contracts/models/field-report.v1.schema.json` and its example. The control
  room form still submits an incident, and no service stores field reports
  yet. Tests: `FieldReportModelTests` (7 tests, covering an optional
  `incidentId`, severity, length limits, coordinate ranges and pairing,
  description-only location, and unknown fields) and `DomainModelSchemaTests`.

**Create versioned JSON event examples:** **Built + tested.** There are four
schema/example pairs in `contracts/events/`: `incident-submitted.v1`,
`incident-validated.v1`, `incident-rejected.v1`, and `incident-rejected.v2`.
Tests in `tests/contracts/test_incident_event.py`:
`test_all_event_schemas_are_valid_json_schema`,
`test_published_fixture_matches_versioned_schema`,
`test_processed_event_contract_uses_distinct_versioned_type`.

**Add PostgreSQL, Redis, and Redpanda to Docker Compose:** **Built + tested
(configuration only).** `docker-compose.yml` defines `postgres`, `redis`, and
`redpanda` with health checks. CI job `compose` runs `docker compose config
--quiet`, which checks the configuration but never starts the stack. The
full-stack acceptance run is still open in `docs/IMPLEMENTATION_PLAN.md`
(Milestone 1, last item).

**Add repository-level contributor and development documentation**

- Development documentation: **Built without tests.** `README.md` (run locally,
  checks, layout). No test checks its content.
- Contributor documentation: **Built + tested.** `CONTRIBUTING.md` was added
  with this file. `tests/docs/test_contributing.py` fails if a CI command (or the
  directory CI runs it from), app,
  or service is missing from it (`test_guide_documents_every_ci_command`,
  `test_guide_names_every_app_and_service`, `test_ci_commands_are_parsed`,
  `test_guide_links_the_roadmap_status`), or if its "Running the checks" section
  lists a command CI no longer runs (`test_guide_lists_no_command_that_ci_does_not_run`).
  Its parser is tested by
  `test_block_scalar_run_steps_yield_each_command`,
  `test_yaml_comments_are_not_part_of_the_command`,
  `test_backslash_continuations_form_one_command`,
  `test_shell_control_flow_lines_are_not_commands`,
  `test_control_flow_keeps_real_commands_and_one_liners`,
  `test_component_inventory_is_the_where_things_live_section`,
  `test_fence_closes_only_on_a_matching_fence`,
  `test_run_steps_carry_their_working_directory`,
  `test_workflow_default_directory_applies_below_job_and_step_overrides`,
  `test_checks_section_stops_at_the_next_heading`,
  `test_checks_section_ignores_headings_inside_code_blocks`,
  `test_documented_commands_take_the_directory_named_before_their_block`, and
  `test_only_whole_fenced_lines_count_as_documented`.

## Phase 2: Domain API

**Scaffold the .NET API:** **Built + tested.** `services/api/` (`Program.cs`,
`PulseMesh.Api.csproj`, `Dockerfile`). 33 xUnit tests: 10 in
`services/api.tests/IncidentContractTests.cs` and 23 in
`services/api.tests/AssignmentTests.cs`.

**Implement create, list, get, assign, update, and close incident operations**

- Create, list, get: **Built without tests.** `POST`, `GET /api/v1/incidents`,
  and `GET /api/v1/incidents/{id}` are in `services/api/Program.cs`. Only
  request validation (`CreateIncidentRequest.Validate`) and tenant resolution
  are unit-tested. No test calls the endpoints.
- Assign: **Built + tested.** `services/api/Assignments.cs` (`Assignment`,
  `AssignmentService`, `ActorContext`), the `Assignments` table in
  `IncidentDbContext.cs`, and four endpoints under
  `/api/v1/incidents/{incidentId}/assignments` in `Program.cs` (list, get,
  assign, release). Tests in `services/api.tests/AssignmentTests.cs`:
  `AssignmentServiceTests` (14, EF Core in-memory provider: persistence,
  validation, tenant isolation, duplicate active assignee, release,
  re-release, and two concurrent releases), `AssignmentContractTests` (3, API JSON against
  `contracts/models/assignment.v1.schema.json`), `ActorContextTests` (4,
  `assignedBy` from the `sub` claim outside Development), and
  `AssignmentSchemaTests` (2, PostgreSQL DDL for the partial unique index and
  the incident foreign key). No automated test calls the HTTP endpoints; they
  were exercised by hand against PostgreSQL 17 (see the pull request).
- Update, close: **Missing.** No endpoints. Incident `Status` is always `"open"`.

**Add EF Core migrations and integration tests:** **Missing.** The schema is
created with `Database.EnsureCreatedAsync()` (`Program.cs`), which does not
add new tables to an existing database: a local database created before the
`Assignments` table needs `docker compose down -v` to pick it up. There is no
`Migrations/` folder. `tests/integration/README.md` is the only integration
test file.

**Publish domain events**

- Event envelope: **Built + tested.** `IncidentSubmittedEvent` is written to
  the outbox in the same transaction as the incident. Test:
  `IncidentContractTests.EventSerializationUsesVersionedCamelCaseEnvelope`.
- Outbox batches with several API replicas: **Built + tested.**
  `OutboxPublisher.PublishBatchAsync` claims rows with
  `FOR UPDATE SKIP LOCKED` and only the oldest unpublished event per key.
  Delivery stays at-least-once. `OutboxPublisherTests` (5) use a real
  PostgreSQL with a fake broker: two publishers at once, order within one
  incident, a killed connection, a failed send and a shutdown.
- Outbox publish loop: **Built without tests.** The loop in
  `services/api/OutboxPublisher.cs` produces to Kafka and retries on failure.
  No .NET test covers the loop or the Kafka producer.

## Phase 3: Control room

**Scaffold the Angular application:** **Built + tested.** `apps/web/`. Spec
file `apps/web/src/app/app.component.spec.ts` has 4 Karma specs.

**Add incident list and detail views**

- List: **Built + tested.** `app.component.html` "Recent incidents". Specs:
  `loads the incident feed and renders an empty state`,
  `ignores an older feed response after a newer refresh`,
  `keeps a submitted incident when a pending feed load completes afterward`.
- Detail view: **Missing.** No router and no detail component.

**Add assignment and status workflows:** **Missing.** The control room has no
assignment or status UI, and status cannot be changed. The API has assign and
release endpoints (Phase 2) but no update or close operations.

**Add route guards and client-side observability**

- Route guards: **Missing.** The app has no router.
- Client-side observability: **Missing.** No telemetry; errors go to
  `console.error` in `main.ts`.

## Phase 4: Live delivery

**Scaffold the Go WebSocket gateway:** **Built + tested.**
`services/live-gateway/main.go` (`/ws`, `/health`, bounded per-client queues).
Tests in `main_test.go`: `TestBroadcastDeliversMessageToConnectedClient`,
`TestBroadcastDropsClientWithFullQueue`.

**Add topic subscriptions and reconnect handling**

- Topic subscriptions: **Missing.** Every client receives every message on the
  single Redis channel `pulsemesh:incidents`. There is no per-topic or
  per-tenant filter.
- Reconnect handling: **Built without tests** on the server side only.
  `consume` and `subscribeRedis` retry Kafka and Redis failures. There is no
  client that reconnects.

**Use Redis for fan-out coordination:** **Built without tests.** `consume`
publishes Kafka messages to Redis, and `runRedisSubscription` broadcasts them
to clients. No test uses Redis.

**Stream incident updates to Angular:** **Missing.** `apps/web/src` never
opens a WebSocket.

## Phase 5: Stream processing

**Scaffold the Rust processor:** **Built + tested.**
`services/stream-processor/src/main.rs`. 8 unit tests in `mod tests`.

**Validate and deduplicate incoming events**

- Validate: **Built + tested.** `validate()` plus rejection routing to the
  `incident-rejected` v1 and v2 topics. Tests: `accepts_a_valid_submitted_event`,
  `rejects_unknown_severity`, `dead_letter_payload_is_bounded_for_large_input`,
  `legacy_rejection_preserves_full_payload`,
  `v2_rejection_bounds_error_and_envelope_size`,
  `v2_topic_cannot_collide_with_reserved_topics`,
  `only_oversized_legacy_rejections_fall_back_to_quarantine`,
  `generated_rejection_contains_all_contract_fields`.
- Deduplicate: **Missing.** No `eventId` tracking.

**Enrich events with deterministic operational rules:** **Missing.**

**Score severity and publish qualifying alerts**

- Severity scoring: **Missing.** The submitted severity is checked against the
  allowed values but never scored.
- Alert publishing: **Missing.** Valid events are forwarded to
  `pulsemesh.incidents.validated.v1`, and there is no alert topic.

## Phase 6: Production practices

**Add OpenID Connect and role-based authorization**

- API token claim checks: **Built + tested.** `OidcTokenClaims` (audience and
  token use) and `TenantContext` (tenant claim) in `Models.cs`. Tests: the five
  `Oidc*` tests and the three `*TenantContext*` tests in `IncidentContractTests`.
  They call these helpers directly.
- API JWT handler wiring: **Built without tests.** The `AddJwtBearer` setup in
  `Program.cs` covers issuer, signing key, lifetime, and the `OnTokenValidated`
  rejection. No test sends a token through it.
- Frontend login (authorization code + PKCE): **Missing.**
- Role-based authorization: **Missing.** The only policy is "authenticated with
  a tenant claim".

**Add structured logs, metrics, distributed traces, and audit records**

- API telemetry: **Built without tests.** `Program.cs` exports traces, metrics,
  and logs over OTLP to `infra/observability/otel-collector.yaml`.
- Gateway, processor, and AI service telemetry: **Missing.** They log plain
  text with `log.Printf` and `eprintln!` and export nothing over OTLP.
- Audit records: **Missing.**

**Add load tests and failure injection**

- Load tests: **Built without tests.** `tests/load/incident-submission.js` is
  a k6 script with thresholds. The `kind` job in
  `.github/workflows/kubernetes.yml` ran it in a cluster on 2026-12-18:
  19,826 requests in 30 seconds, 0 failed, p95 16.79 ms. That is a shared CI
  runner, not a production baseline. See the Run log in
  `docs/KUBERNETES_RUNBOOK.md`.
- Failure injection: **Missing.**

**Add CI, container builds, and deployment manifests**

- CI: **Built + tested.** `.github/workflows/ci.yml` has six jobs: contracts,
  api, gateway, stream-processor, web, and compose. CodeQL is in
  `.github/workflows/codeql.yml` from PR #3, if merged.
- Container builds: **Built without tests.** Each app and service has a
  `Dockerfile`. The `kind` job built all five images and ran them on
  2026-12-18.
- Deployment manifests: **Built + tested.** The Helm chart covers the API,
  control room, gateway, processor, AI service and telemetry collector, with
  autoscaling, disruption budgets, network policies, service accounts, SLO
  rules and a dashboard. `.github/workflows/kubernetes.yml` lints it, installs
  it on kind, tests an upgrade and rolls back a broken one. It first passed on
  2026-12-18.
- Managed cluster: **Built without tests.**
  `infra/terraform/environments/aks-dev` defines an AKS cluster, a registry and
  a budget alert. It has never been applied. See `docs/KUBERNETES_RUNBOOK.md`.

## Outside the roadmap

`services/ai/` (FastAPI) returns `insufficient_evidence` and never makes a
recommendation. Test: `services/ai/tests/test_triage.py::test_triage_does_not_invent_recommendations_without_evidence`.
`docs/IMPLEMENTATION_PLAN.md` tracks it under Milestone 4.

## Local test run (2026-12-01, Windows 11; .NET 2026-12-02)

| Suite | Command | Local result |
|---|---|---|
| Contracts | `python -m unittest discover -s tests/contracts` | 23 tests, OK (4 event, 19 domain model) |
| Contributor guide | `python -m unittest discover -s tests/docs` | 18 tests, OK |
| AI service | `python -m pytest services/ai/tests` | 1 passed |
| Angular | `npm ci && npm run build && npm test` (in `apps/web/`) | build OK, 4 of 4 specs passed (ChromeHeadless) |
| Rust | `cargo test` (in `services/stream-processor/`) | **Not run.** Native build failed at link: no MSVC build tools, so `link.exe` resolved to Git Bash's `link`. A `rust:1` container run was still compiling dependencies when it was stopped |
| Go | `go test -v ./...` (in `services/live-gateway/`) | **Not run.** No Go toolchain installed. A `golang:1.23` container run was still compiling `go-redis` when it was stopped |
| .NET | `dotnet test services/api.tests/PulseMesh.Api.Tests.csproj` | 32 passed, 0 failed at `b6b74d1`, in the `mcr.microsoft.com/dotnet/sdk:10.0` container (no local .NET SDK). The 33rd test, for concurrent releases, was checked in CI only: it failed before the fix (run 47072973619) |
| .NET, outbox change (2026-12-17) | `dotnet test services/api.tests/PulseMesh.Api.Tests.csproj` with `PULSEMESH_TEST_POSTGRES` set | 38 passed, 0 failed, 0 skipped, in WSL Ubuntu 26.04 with .NET SDK 10.0.115 and PostgreSQL 18.7. Before the fix, the 5 outbox tests failed and the other 33 passed. Not yet run in CI, which uses PostgreSQL 17 |

For Rust and Go, the only evidence is CI: the `stream-processor`, `gateway`, and `api` jobs passed on `main` (run 46141512506) and on PR #3. The .NET restore warns that `OpenTelemetry.Api` and `OpenTelemetry.Exporter.OpenTelemetryProtocol` 1.10.0 have known moderate advisories (NU1902: GHSA-8785-wc3w-h8q6, GHSA-g94r-2vxg-569j, GHSA-4625-4j76-fww9). That is left for a follow-up.
