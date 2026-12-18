# PulseMesh architecture

## Service boundaries

- **Angular control room** submits incidents and reads the tenant-scoped feed.
- **.NET API** validates requests, writes domain state and an outbox row in one
  PostgreSQL transaction, exposes REST/OpenAPI, and publishes pending messages.
- **Redpanda** is the default local Kafka-compatible broker. The optional
  Apache profile adds Kafka, Flink, Spark, and Airflow for analytics work.
- **Go gateway** consumes incident events, uses Redis Pub/Sub to fan them out
  across gateway instances, and writes to bounded WebSocket send queues.
- **Rust processor** validates incident event versions and republishes accepted
  events to a processed topic. Dead-letter and replay policies remain follow-on
  work.
- **Python AI service** fails closed when tenant-scoped retrieval evidence is
  not available; it does not generate unsupported recommendations or perform
  actions.
- **Web delivery** serves the Angular production build from an unprivileged
  Nginx container. Local Compose routes `/api` to the API and `/ws` to the
  gateway on the same origin; the production load balancer will route those
  paths directly to their services.

## Incident submission flow

```text
Angular
  | POST /api/v1/incidents
  v
.NET API ---- PostgreSQL transaction: incident + outbox
                                |
                                v
                         Redpanda/Kafka
                     /          \
                    v            v
               Go gateway   Rust validation
                    |             |
                    v             v
               Redis Pub/Sub  validated topic
                    |
                    v
             Angular WebSocket clients
```

The outbox makes incident persistence and event intent atomic. Delivery is
at-least-once: a process crash after broker acknowledgement but before the
published marker is stored can result in a duplicate. Consumers must deduplicate
by `eventId`. No cross-database/broker transaction is claimed.

Every API replica runs the publisher. Each one claims a batch with
`FOR UPDATE SKIP LOCKED` and holds the row locks until the batch is saved, so
replicas share the backlog. Only the oldest unpublished event of an incident can
be claimed, so a replica cannot overtake an earlier event that another one is
still sending. The order is that of `OccurredAt` among the committed rows.

## Event and REST contracts

The first Kafka value is a JSON envelope following
`contracts/events/incident-submitted.v1.schema.json`. Required envelope fields
are `eventId`, `eventType`, `schemaVersion`, `occurredAt`, `correlationId`,
`tenantId`, and `payload`. The topic is `pulsemesh.incidents.v1`, keyed by
incident UUID. API paths are versioned at `/api/v1`; the generated OpenAPI
document is served by the API in development.

## Security and operational boundaries

The `X-Tenant-Id` header is accepted only in Development. Outside Development,
the API requires configured JWT issuer/audience validation and a tenant claim.
Frontend login, full RBAC, database row-level security, broker ACLs, and
cross-service isolation are still required before production. Consult
`docs/THREAT_MODEL.md`. OTLP traces, metrics, and logs enter the local
OpenTelemetry Collector; production exporters and retention remain environment
decisions.

The proposed reliability targets and load thresholds are in `docs/SLOS.md`.
They are not measured guarantees until benchmarks are run and baselines
approved.
