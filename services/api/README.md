# Incident API

The .NET 10 minimal API persists incident submissions and their outbox messages
in PostgreSQL, then publishes pending records to the configured Kafka-compatible
broker. The outbox publisher is at-least-once; consumers should deduplicate by
event ID. Several API replicas can publish at the same time: each claims rows
with PostgreSQL row locks, and one incident's events are sent in order.

- `POST /api/v1/incidents`: submit an incident
- `GET /api/v1/incidents`: list the most recent 100 incidents for the selected
  local development tenant
- `GET /api/v1/incidents/{id}`: retrieve an incident in that development tenant
- `GET /api/v1/incidents/{incidentId}/assignments`: list the incident's
  assignments, oldest first (404 if the incident is not in the tenant)
- `GET /api/v1/incidents/{incidentId}/assignments/{assignmentId}`: retrieve one
- `POST /api/v1/incidents/{incidentId}/assignments`: assign a user or team, for
  example `{"assignee": {"type": "user", "id": "demo-responder-01"}, "role": "responder"}`.
  Returns 201, 400 for an invalid body, 404 for an unknown incident, or 409 if
  that assignee already has an active assignment on the incident
- `POST /api/v1/incidents/{incidentId}/assignments/{assignmentId}/release`:
  release an active assignment (409 if it is already released)
- `/swagger`: development OpenAPI UI
- `/health`: process liveness
- `/health/ready`: PostgreSQL readiness

Assignments follow `contracts/models/assignment.v1.schema.json` field for field.
`assignedBy` is the caller's `sub` claim (`Authentication__SubjectClaim`
overrides the claim name); in `Development` it is the untrusted `X-User-Id`
header, or `local-dev`. A partial unique index keeps one active assignment per
assignee per incident, and `Status` is a concurrency token, so of two
concurrent releases only the first succeeds; the other gets 409. Both hold
under concurrent requests.

The schema is still created with `EnsureCreated`, which does not add tables to
an existing database. If your local database predates the `Assignments` table,
recreate it with `docker compose down -v`. EF Core migrations are a separate
roadmap item.

In `Development`, `X-Tenant-Id` is an untrusted local selector. In every other
environment, startup requires `Authentication__Authority`,
`Authentication__Audience`, and `Authentication__TokenUse`; the API validates
issuer, signature, lifetime, expected audience (`aud` or `client_id`), and the
configured `token_use` claim. For Cognito access tokens, set
`Authentication__TokenUse=access` and use the app client ID as the audience.

Health endpoints remain anonymous; all other endpoints require a valid bearer
token and a non-empty tenant claim no longer than 128 characters. The Angular
login/token flow, RBAC, durable database migrations, and cross-service tenant
isolation are still incomplete. Do not use real incident data or expose the
stack as a production service until those gates are met.
