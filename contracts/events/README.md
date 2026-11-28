# Event contracts

Events are JSON messages with a stable envelope and immutable schema version.
The submission topic is `pulsemesh.incidents.v1`; its key is the incident UUID
and its value follows `incident-submitted.v1.schema.json`. The Rust processor
publishes accepted messages to `pulsemesh.incidents.validated.v1` using
`incident-validated.v1.schema.json`; invalid messages are routed to
`pulsemesh.incidents.invalid.v1` with the unchanged `incident-rejected.v1`
contract and to `pulsemesh.incidents.invalid.v2` with
`incident-rejected.v2.schema.json`. Consumers can migrate to v2 while v1
remains available.
Consumers must validate the envelope and payload, be idempotent by `eventId`,
and preserve unknown versions for quarantine rather than silently coercing them.

Compatibility policy: adding optional fields is allowed only in a new reviewed
schema change; removing/renaming fields or changing meaning requires a new
version/topic. Keep fixtures synthetic and safe to publish.
