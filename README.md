# PulseMesh

PulseMesh is a polyglot real-time incident operations platform. It gives teams a control room for field reports, live alerts, assignments, and incident status.

## Technology map

| Area | Technology | Responsibility |
|---|---|---|
| Control room | Angular + TypeScript | Dashboards, maps, incident triage, and field-team workflows |
| Domain API | .NET + C# | REST API, persistence, authorization, and incident rules |
| Live gateway | Go | WebSocket connections, subscriptions, fan-out, and low-latency delivery |
| Stream processor | Rust | Ingestion, deduplication, scoring, and alert evaluation |
| Event backbone | Kafka or Redpanda | Decoupled event transport between services |
| Data | PostgreSQL + Redis | Durable records and fast operational state |

## Core user flow

1. A field report or sensor event is submitted to the system.
2. The Rust processor validates, enriches, deduplicates, and scores the event.
3. The .NET API persists incidents and applies domain workflows.
4. The Go gateway pushes live updates to subscribed Angular clients.
5. Operators update status, assign responders, and close the incident.

## Repository layout

```text
apps/web/                 Angular control room
services/api/             .NET incident domain and REST API
services/live-gateway/    Go WebSocket gateway
services/stream-processor/Rust event processor
docs/                     Architecture and learning notes
infra/                    Local infrastructure and deployment assets
```

## Learning goals

- Angular standalone components, signals, and real-time state
- .NET minimal APIs, clean architecture, EF Core, and OpenTelemetry
- Go concurrency, WebSockets, and backpressure
- Rust ownership, async processing, and type-safe event modeling
- Cross-language contracts, event-driven integration, and containerized local development

## Local development

The implementation is under active development. Initial infrastructure will be started with:

```bash
docker compose up
```

Service-specific instructions will live under each service directory.

## Roadmap

- [ ] Define versioned event contracts
- [ ] Scaffold the Angular control room
- [ ] Scaffold the .NET incident API
- [ ] Implement the Go live gateway
- [ ] Implement the Rust stream processor
- [ ] Add end-to-end incident submission and live updates
- [ ] Add authentication, authorization, and audit logs
- [ ] Add observability, load tests, and deployment manifests

## Contributing

This repository is designed as a collaborative learning project. Keep changes small, document cross-language integration decisions, and add tests for the service boundary affected by a change.

## License

MIT
