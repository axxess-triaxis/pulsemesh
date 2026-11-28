# Threat model (initial)

## Scope and trust boundaries

PulseMesh handles operational incident descriptions, assignments, and derived
recommendations. Trust boundaries exist between browsers, the REST API,
PostgreSQL, Redis, Kafka/Redpanda, service-to-service consumers, and any external
AI/model provider. Local Compose credentials and unauthenticated endpoints are
development-only and are not suitable for deployment.

## Assets

- Tenant-owned incidents, locations, responder identities, and audit records.
- Broker messages, replay offsets, outbox records, and AI retrieval evidence.
- OIDC signing metadata, service credentials, and model-provider credentials.

## Principal threats and required controls

| Threat | Required control |
|---|---|
| Cross-tenant reads or writes | Derive tenant from validated identity claims; enforce tenant predicates/RLS at every storage and retrieval boundary; test negative access cases. |
| Forged or replayed events | Validate schema/version, authenticate producers, use stable event IDs and idempotent consumers, constrain topic ACLs, and audit replay. |
| Unauthorized incident mutation | OIDC authentication, least-privilege RBAC, transition validation, CSRF protection where cookie auth is used, and append-only audit records. |
| Prompt injection or unsupported AI advice | Treat incident/runbook text as untrusted, retrieve only tenant-authorized evidence, cite evidence, evaluate outputs, and require human approval before action. |
| Sensitive data leakage | Minimize collection, redact logs, encrypt transport/storage, define retention, and avoid sending data to external models without explicit policy. |
| Broker/API denial of service | Request and message size limits, bounded queues, quotas, timeouts, backpressure, rate limits, and dead-letter handling. |
| Secret exposure | Inject secrets through a secret manager or orchestrator; never commit production credentials or print them in logs. |
| Supply-chain compromise | Pin dependencies/images, scan artifacts, generate an SBOM, and gate releases on vulnerability policy. |

## Current milestone limitations

Local Compose intentionally bypasses API authentication and accepts the
development tenant header; this is not an identity claim. Outside Development,
the API now fails startup without OIDC authority/audience configuration and
requires a validated bearer token with a tenant claim. This does not yet provide
frontend login, RBAC, database row-level security, cross-service tenant
isolation, or secret-management integration. Do not expose the local stack to
untrusted networks or use it for real incident/person data.
