# Integration tests

Start PostgreSQL, Redis, and Redpanda using `docker compose up -d postgres redis
redpanda`. Use isolated test tenants and synthetic fixtures. Integration tests
must clean up their own data and must not require production credentials.

After starting the full stack, a manual submission smoke check can use the
commands below (`curl` instead of `curl.exe` on macOS/Linux):

```sh
curl.exe -i -X POST http://localhost:8080/api/v1/incidents -H "Content-Type: application/json" -H "X-Tenant-Id: smoke-test" -d '{"title":"Synthetic smoke test","description":"No real incident data.","severity":"low"}'
curl.exe http://localhost:8080/api/v1/incidents -H "X-Tenant-Id: smoke-test"
docker compose exec redpanda rpk topic describe pulsemesh.incidents.v1
```

For end-to-end verification, consume the topic with `rpk topic consume` in a
fresh local volume and confirm the event value has
`eventType=incident.submitted` and `schemaVersion=1`.
