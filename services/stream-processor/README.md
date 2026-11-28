# Stream processor

The Rust consumer validates incident-submitted v1 envelopes, sends malformed
or unsupported records to `pulsemesh.incidents.invalid.v1` using the
`incident-rejected.v1` contract, and publishes accepted events to
`pulsemesh.incidents.validated.v1`. It commits the input after a downstream
publish acknowledgement; broker redelivery can still occur and consumers must
be idempotent.

The initial validator checks envelope version, required fields, lengths, and
enum values in code. The JSON Schema contracts in `contracts/events` remain the
canonical definition; schema registry integration is a later milestone.
