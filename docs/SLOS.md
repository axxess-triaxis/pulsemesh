# Initial SLO proposal

These are targets for the first production-readiness discussion, not measured
claims. Establish baselines under a documented workload before treating them as
enforced SLOs.

| Service objective | Initial target | Measurement window |
|---|---:|---|
| Incident API availability | 99.9% successful non-4xx requests | Rolling 30 days |
| Incident API latency | p95 below 500 ms for submit/list | Rolling 7 days |
| Outbox-to-broker delivery | 99% within 5 seconds | Rolling 7 days |
| Live update delay | p95 below 2 seconds after broker publish | Rolling 7 days |
| AI triage response | p95 below 5 seconds when retrieval/model is enabled | Rolling 7 days |

In a Kubernetes cluster with monitoring enabled, Prometheus measures the first
two with the rules in `infra/helm/pulsemesh/files/slo-rules.yaml`. Latency covers
every successful `/api/v1` request, not only submit and list. A third rule
measures the stream processor: fewer than 100 events waiting, 99% of the time.
The last three objectives in the table have no metrics yet.

Exclude planned maintenance only through a published policy. Track error-budget
consumption, queue age, retry volume, dropped WebSocket clients, and AI cost
alongside availability and latency. Synthetic load-test thresholds are not
production measurements.
