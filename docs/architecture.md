# PulseMesh Architecture

## System boundary

PulseMesh is split into four application services:

- **Angular control room**: operator-facing UI and WebSocket client
- **.NET incident API**: source of truth for incidents and assignments
- **Go live gateway**: maintains live connections and fans out incident updates
- **Rust stream processor**: transforms high-volume incoming events

## Event flow

```text
Sensor or field client
        |
        v
Rust stream processor
        |
        +--> Redpanda/Kafka: validated event
        |
        v
.NET incident API
        |
        +--> PostgreSQL: incident state
        +--> Redis: read-through operational state
        +--> Redpanda/Kafka: incident update
        |
        v
Go live gateway
        |
        v
Angular control room
```

## Service contracts

Every cross-service message should use a versioned schema with:

- `eventId`
- `eventType`
- `schemaVersion`
- `occurredAt`
- `correlationId`
- `payload`

JSON is the initial transport format for approachability. Protobuf or Avro may be introduced once the event schema stabilizes.

## Development phases

1. **Monolith-in-a-repo**: run all services through a local container stack.
2. **REST integration**: the Angular app uses the .NET API.
3. **Real-time integration**: Go receives incident updates and streams them over WebSocket.
4. **Streaming integration**: Rust publishes validated events to Redpanda.
5. **Production hardening**: authentication, tracing, metrics, replay, and deployment manifests.
