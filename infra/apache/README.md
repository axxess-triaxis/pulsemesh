# Optional Apache analytics profile

The default Compose stack uses Redpanda as its lightweight Kafka-compatible
broker. The optional profile adds Apache Kafka (KRaft), Flink, Spark, and
Airflow for stream processing and scheduled analytics experiments:

```sh
docker compose -f docker-compose.yml -f docker-compose.apache.yml --profile apache up --build
```

Services are local-development foundations, not a production cluster. Kafka
uses the local listener at `localhost:29092` and the Compose listener at
`kafka:29092`; the other UIs are Flink `localhost:8083`, Spark `localhost:8084`,
and Airflow `localhost:8085`. The base API defaults to Redpanda; set
`PULSEMESH_KAFKA_BOOTSTRAP_SERVERS=kafka:29092` in the shell before starting
the profile to direct the application services to Apache Kafka. Published ports
are bound to `127.0.0.1`; container-to-container networking remains unchanged.

Airflow creates its local database schema and an idempotent UI admin account
during initialization. The default local credentials are `admin` / `admin`;
override them with `PULSEMESH_LOCAL_AIRFLOW_USERNAME`,
`PULSEMESH_LOCAL_AIRFLOW_PASSWORD`, and `PULSEMESH_LOCAL_AIRFLOW_EMAIL`.

Iceberg catalog integration and sample Flink/Spark jobs are tracked in
`docs/IMPLEMENTATION_PLAN.md`; no analytics job is enabled until its schema,
retention, and tenant boundaries are specified.
