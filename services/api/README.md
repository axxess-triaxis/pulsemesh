# Incident API

The .NET 8 minimal API persists incident submissions and their outbox messages
in PostgreSQL, then publishes pending records to the configured Kafka-compatible
broker. The outbox publisher is at-least-once; consumers should deduplicate by
event ID.

- `POST /api/v1/incidents`: submit an incident
- `GET /api/v1/incidents`: list the most recent 100 incidents for the selected
  local development tenant
- `GET /api/v1/incidents/{id}`: retrieve an incident in that development tenant
- `/swagger`: development OpenAPI UI
- `/health`: process liveness
- `/health/ready`: PostgreSQL readiness

`X-Tenant-Id` is an untrusted local development selector, not authentication.
Do not expose the API or use real incident data until OIDC/RBAC, claim-derived
tenant context, durable migrations, and readiness checks are implemented.
