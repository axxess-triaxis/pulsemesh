# Stream processor

The Rust consumer validates incident-submitted v1 envelopes, sends malformed
or unsupported records to both `pulsemesh.incidents.invalid.v1` and
`pulsemesh.incidents.invalid.v2`, and publishes accepted events to
`pulsemesh.incidents.validated.v1`. The v1 rejection event preserves the
original contract; v2 adds raw payload byte count and truncation metadata.
Consumers can migrate to v2 while v1 remains available. The v2 topic can be
overridden with `DEAD_LETTER_TOPIC_V2`, which must differ from the v1 topic and
its `.quarantine` topic. The processor commits the input after downstream
publish acknowledgements; broker redelivery can still occur and consumers must
be idempotent.

The initial validator checks envelope version, required fields, lengths, and
enum values in code. The JSON Schema contracts in `contracts/events` remain the
canonical definition; schema registry integration is a later milestone.

V2 rejection records include at most 64 KiB of `rawPayload`, plus the original
byte count and a truncation flag. V1 retains its original full `rawPayload` and
error text. The v2 `error` text is capped at 16 KiB to keep rejection envelopes
within the local broker's 1 MiB message limit. When v2 truncates the raw
payload, or a v1 rejection envelope is too large to publish, the complete input
is sent to `<DEAD_LETTER_TOPIC>.quarantine` when it fits the producer and broker
limits. Other v1 publish errors are returned without committing the input, so
the record can be redelivered. The producer's limit is 2 MiB; if the original
input exceeds that limit (or the broker's limit), quarantine publication fails
and the input remains uncommitted, potentially blocking its partition until
the size limit is addressed. The input is committed only after the required
publish acknowledgements, including v2.
