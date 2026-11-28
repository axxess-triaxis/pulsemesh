# Incident API

The .NET 10 minimal API persists incident submissions and their outbox messages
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

In `Development`, `X-Tenant-Id` is an untrusted local selector. In every other
environment, startup requires `Authentication__Authority` and
`Authentication__Audience`; the API validates issuer, signature, lifetime, and
the expected audience (`aud` or `client_id`). Set
`Authentication__TenantClaim` to the verified tenant claim name (default
`tenant_id`). For Cognito access tokens, set `Authentication__TokenUse=access`
and use the app client ID as the audience.

Health endpoints remain anonymous; all other endpoints require a valid bearer
token and a non-empty tenant claim no longer than 128 characters. The Angular
login/token flow, RBAC, durable database migrations, and cross-service tenant
isolation are still incomplete. Do not use real incident data or expose the
stack as a production service until those gates are met.
