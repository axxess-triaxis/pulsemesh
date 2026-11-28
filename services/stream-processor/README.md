# Stream processor

The Rust consumer validates incident-submitted v1 envelopes, sends malformed
or unsupported records to both `pulsemesh.incidents.invalid.v1` and
`pulsemesh.incidents.invalid.v2`, and publishes accepted events to
`pulsemesh.incidents.validated.v1`. The v1 rejection event preserves the
original contract; v2 adds raw payload byte count and truncation metadata.
Consumers can migrate to v2 while v1 remains available. The v2 topic can be
overridden with `DEAD_LETTER_TOPIC_V2`. The processor commits the input after
downstream publish acknowledgements; broker redelivery can still occur and
consumers must be idempotent.

The initial validator checks envelope version, required fields, lengths, and
enum values in code. The JSON Schema contracts in `contracts/events` remain the
canonical definition; schema registry integration is a later milestone.

V2 rejection records include at most 64 KiB of `rawPayload`, plus the original
byte count and a truncation flag. V1 retains its original full `rawPayload` and
error text. The v2 `error` text is capped at 16 KiB to keep rejection envelopes
within the local broker's 1 MiB message limit. When v2 truncates the raw
payload, the complete record is also sent to
`<DEAD_LETTER_TOPIC>.quarantine`. If the v1 rejection record cannot be
published, the original bytes are sent to the quarantine topic before v2 is
published. The input is committed only after the required publish
acknowledgements, including v2. The processor's producer limit is 2 MiB so it
can republish records accepted by the local broker's 1 MiB message limit,
including Kafka record overhead.
