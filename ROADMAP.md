# Roadmap

## Phase 1: Contracts and local foundation

- Define the incident, assignment, and field-report domain models
- Create versioned JSON event examples
- Add PostgreSQL, Redis, and Redpanda to Docker Compose
- Add repository-level contributor and development documentation

## Phase 2: Domain API

- Scaffold the .NET API
- Implement create, list, get, assign, update, and close incident operations
- Add EF Core migrations and integration tests
- Publish domain events

## Phase 3: Control room

- Scaffold the Angular application
- Add incident list and detail views
- Add assignment and status workflows
- Add route guards and client-side observability

## Phase 4: Live delivery

- Scaffold the Go WebSocket gateway
- Add topic subscriptions and reconnect handling
- Use Redis for fan-out coordination
- Stream incident updates to Angular

## Phase 5: Stream processing

- Scaffold the Rust processor
- Validate and deduplicate incoming events
- Enrich events with deterministic operational rules
- Score severity and publish qualifying alerts

## Phase 6: Production practices

- Add OpenID Connect and role-based authorization
- Add structured logs, metrics, distributed traces, and audit records
- Add load tests and failure injection
- Add CI, container builds, and deployment manifests
