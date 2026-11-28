# Live gateway

The Go service consumes `pulsemesh.incidents.v1`, publishes each message to a
Redis Pub/Sub channel for cross-instance fan-out, and broadcasts payloads to
connected clients at `GET /ws`. It commits Kafka offsets only after Redis
accepts the publish, bounds each client queue, and disconnects slow consumers
rather than allowing unbounded memory growth.

The `/health` endpoint is process liveness, not broker readiness. WebSocket
authentication, tenant-scoped subscriptions, multi-replica Redis fan-out, and
browser reconnect handling remain follow-on work. The configured origin allow
list is local-development only.
