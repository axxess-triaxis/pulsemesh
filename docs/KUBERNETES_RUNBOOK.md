# Kubernetes runbook

How to deploy, check, scale, roll back and destroy the PulseMesh development
environment on Azure Kubernetes Service (AKS).

**This is a development environment for synthetic data.** The control room has
no login yet, so the chart runs the API with sign-in off (`values-dev.yaml`).
Nothing is exposed to the internet, and you reach it with `kubectl
port-forward`. The production plan is still `docs/DEPLOYMENT_PLAN.md`.

## What has been tested

| What | How | Result |
|---|---|---|
| Chart lint and rendering, SLO rule tests, Terraform `fmt` and `validate` | On a laptop, 2026-12-17 | Passed |
| The same checks in CI | `static` job in `.github/workflows/kubernetes.yml` | Passed, 2026-12-18, [run 50200738119](https://github.com/axxess-triaxis/pulsemesh/actions/runs/50200738119) |
| Install, smoke test, network policy, operator access, load test, autoscaler and SLO metrics, upgrade, failed upgrade, rollback, sign-in in Production mode | `kind` job in the same workflow, on a throwaway cluster | Passed, 2026-12-18, same run. See the [Run log](#run-log) |
| Anything on AKS, including `terraform plan` | The steps below | **Not run yet** |

Update this table, and add real runs to the [Run log](#run-log), when that
changes.

## Cost

Estimate for Central India at pay-as-you-go prices in US dollars, without tax,
from the public [Azure Retail Prices API](https://prices.azure.com/api/retail/prices)
on 2026-12-17. One node.

| Item | Per hour | Per month (730 h) |
|---|---:|---:|
| One `Standard_D4as_v5` node | 0.111 | 81 |
| AKS Free tier infrastructure (see below) | 0.050 | 37 |
| Standard load balancer, needed for outbound traffic | 0.025 | 18 |
| Node disk, 64 GiB Premium SSD (P6) | 0.014 | 10 |
| Container registry, Basic | 0.007 | 5 |
| Public IP address | 0.005 | 4 |
| Two 4 GiB data disks (P1) | 0.002 | 2 |
| **Total** | **0.21** | **about 156** |

- **A four-hour session costs about $1. Leaving it running costs about $156 a
  month.** Destroy it when you finish.
- A second node, if the autoscaler adds one, costs about $0.13 an hour more.
- Microsoft's documentation calls Free tier cluster management free. Its price
  list also has a `FreeTierInfrastructureCost` meter at $0.05 an hour, dated
  2026-10-01. The table includes it to be safe. Check the first bill.
- Data transfer and the small state storage account are not included.
- The budget alert emails at 50%, 80% and 100% of the amount you set, and when
  the forecast passes 100%. **It does not stop anything**, and cost data can be
  many hours late.

### Registry access

The registry is Basic and reachable from the internet, although every pull and
push needs Entra ID sign-in, and the admin account is off. The owner chose this
on 2026-12-18 because the cluster is short-lived and for development. Making it
private needs the Premium tier and a private endpoint: about $58 a month at the
prices above, against $5. Pushes from a laptop and `az acr build` would then
need extra networking, such as a VPN or a dedicated build agent pool. Static
analysis flags the public endpoint; that finding is known and accepted for this
environment, not for production.

## Before you start

- An Azure subscription, with the Owner role or equivalent. Terraform creates
  role assignments and a subscription budget.
- A quota of 8 vCPUs for the `Dasv5` family in your region: 4 for the first
  node, and 4 for the second or for the spare node used in upgrades. New
  subscriptions are often limited to fewer. Check with
  `az vm list-usage --location centralindia --output table`.
- Azure CLI with `kubelogin` (`az aks install-cli`), Terraform 1.6 or newer,
  Helm 4, `kubectl`, `jq` and Bash. On Windows, run these commands in Git Bash.
- The remote state storage account from `infra/terraform/README.md`.

Run everything from the repository root.

## Deploy

### 1. Create the cluster

```sh
az login
cd infra/terraform/environments/aks-dev
cp backend.hcl.example backend.hcl
cp terraform.tfvars.example terraform.tfvars
# Edit both files. Git ignores them.
terraform init -backend-config=backend.hcl
terraform plan -out=aks-dev.tfplan
terraform apply aks-dev.tfplan
cd -
```

Read the plan before you apply it. Creating the cluster starts the cost.

```sh
tf() { terraform -chdir=infra/terraform/environments/aks-dev "$@"; }
az aks get-credentials --resource-group "$(tf output -raw resource_group_name)" --name "$(tf output -raw cluster_name)"
kubelogin convert-kubeconfig -l azurecli
kubectl get nodes
```

If `kubectl` is refused with `Forbidden`, wait a few minutes: a new role
assignment takes time to apply. If it times out, your public IP address has
changed; update `api_server_authorized_ip_ranges` and apply again.

### 2. Build the images

The registry builds them, so you don't need Docker:

```sh
registry="$(tf output -raw registry_name)"
tag="$(git rev-parse --short=12 HEAD)"
az acr build --registry "$registry" --image "pulsemesh/api:$tag" services/api
az acr build --registry "$registry" --image "pulsemesh/live-gateway:$tag" services/live-gateway
az acr build --registry "$registry" --image "pulsemesh/stream-processor:$tag" services/stream-processor
az acr build --registry "$registry" --image "pulsemesh/ai:$tag" services/ai
az acr build --registry "$registry" --image "pulsemesh/web:$tag" apps/web
```

Some free and trial subscriptions do not allow registry builds. In that case
build with Docker and push after `az acr login --name "$registry"`.

### 3. Install monitoring and the data services

```sh
bash infra/kubernetes/create-dev-secrets.sh pulsemesh monitoring
helm install monitoring oci://ghcr.io/prometheus-community/charts/kube-prometheus-stack \
  --version 96.5.0 --namespace monitoring \
  --values infra/observability/kube-prometheus-stack.yaml --wait --timeout 10m
kubectl --namespace pulsemesh apply -f infra/kubernetes/dev-dependencies.yaml \
  -f infra/observability/redpanda-servicemonitor.yaml
kubectl --namespace pulsemesh wait --for=condition=Complete job/create-topics --timeout 5m
```

The script creates random passwords in the cluster and prints nothing.

PostgreSQL, Redis and Redpanda run in the cluster because the live gateway and
the stream processor have no settings for broker sign-in or TLS yet, which the
managed services need.

### 4. Install PulseMesh

```sh
helm install pulsemesh infra/helm/pulsemesh --namespace pulsemesh \
  --values infra/helm/pulsemesh/values-dev.yaml \
  --set image.registry="$(tf output -raw registry_login_server)" \
  --set image.tag="$tag" --wait --timeout 10m
bash tests/kubernetes/smoke.sh pulsemesh
```

The first start of two API pods on an empty database can restart one of them
once, because both try to create the tables.

### 5. Open it

```sh
kubectl --namespace pulsemesh port-forward svc/pulsemesh-web 4200:8080
```

The control room is at `http://localhost:4200`. Use port 4200: the live gateway
accepts WebSockets only from that origin. For Grafana, use a second terminal:

```sh
kubectl --namespace monitoring port-forward svc/monitoring-grafana 3000:80
kubectl --namespace monitoring get secret grafana-admin --output jsonpath='{.data.admin-password}' | base64 --decode
```

Sign in at `http://localhost:3000` as `admin` and open **PulseMesh SLOs**.

## Load test

```sh
bash tests/kubernetes/check-slo-metrics.sh monitoring --wait-for-api
bash tests/kubernetes/load-test.sh pulsemesh
kubectl --namespace pulsemesh get hpa
bash tests/kubernetes/check-slo-metrics.sh monitoring
bash tests/kubernetes/wait-for-pipeline.sh pulsemesh
```

Run it only against this environment. The first command waits until Prometheus
has API request metrics: `rate()` cannot see traffic that is already in a
counter's first sample. The last one waits until the outbox and the stream
processor have caught up, and prints how long that took. Record the k6 summary,
the number of API pods, the drain time and the node size in the
[Run log](#run-log).

## Scale

The API and the live gateway scale by themselves on CPU, between 2 and 4 pods
and 2 and 3 pods. To change the limits, change the values and upgrade; a manual
`kubectl scale` is undone by the autoscaler.

```sh
helm upgrade pulsemesh infra/helm/pulsemesh --namespace pulsemesh --reset-then-reuse-values \
  --set api.autoscaling.maxReplicas=6 --wait --timeout 5m
```

| Component | How it scales | Limit to know |
|---|---|---|
| API | CPU, 70% of the request | Safe to add replicas: each one also publishes the outbox, and row locks keep two from taking the same event. A pod that dies between publish and save still causes a repeat, with the same `eventId` |
| Live gateway | CPU, 70% of the request | Safe to add replicas: Redis passes each event to all of them |
| Stream processor | By hand, `streamProcessor.replicaCount` | At most 3, the number of topic partitions |
| Web, AI | Autoscaler available, off | None |
| Nodes | Automatic, 1 to `node_count_max` | Each node adds about $0.13 an hour |

## Upgrade

Build new images with a new tag, then:

```sh
helm upgrade pulsemesh infra/helm/pulsemesh --namespace pulsemesh --reset-then-reuse-values \
  --set image.tag="$tag" --wait --timeout 5m
bash tests/kubernetes/smoke.sh pulsemesh
```

`--reset-then-reuse-values` keeps your earlier settings and takes new defaults
from the chart.

## Roll back

A failed upgrade does not stop the service: the old pods keep running until new
ones are ready.

```sh
helm history pulsemesh --namespace pulsemesh
helm rollback pulsemesh <revision> --namespace pulsemesh --wait --timeout 5m
bash tests/kubernetes/smoke.sh pulsemesh
```

Choose the last revision that was `deployed` or `superseded` after a successful
upgrade, not the `failed` one.

**A rollback does not change the database.** The API creates its tables once and
has no migrations, so a release that changes the schema needs its own plan.

## Alerts

Alerts show in Prometheus, Alertmanager and Grafana. Nobody is notified until
you add an Alertmanager receiver.

| Alert | Meaning | First steps |
|---|---|---|
| `PulseMeshApiDown` | No API pod is ready | `kubectl --namespace pulsemesh describe pods`, then the API logs. Readiness needs PostgreSQL, so check that pod too |
| `PulseMeshApiAvailabilityFastBurn` | Many requests fail with a 5xx | Read the API logs. If it began with an upgrade, roll back |
| `PulseMeshApiLatencyFastBurn` | Many requests take over 500 ms | Check `kubectl get hpa` and CPU; raise `maxReplicas` if it is at the limit |
| `...SlowBurn` | The same, at a low rate for days | Plan a fix; not urgent |
| `PulseMeshProcessorBacklog` | 100 or more events waiting for 10 minutes | Check that the stream processor is running and read its logs. A record it cannot publish blocks its partition. After a load test, wait for it to drain |
| `PulseMeshApiMetricsMissing` | No API metrics, so the API alerts cannot fire | Check the `otel-collector` pod and the Prometheus targets |

## Pause

Stopping the cluster stops the node charge and keeps the data:

```sh
az aks stop --resource-group "$(tf output -raw resource_group_name)" --name "$(tf output -raw cluster_name)"
az aks start --resource-group "$(tf output -raw resource_group_name)" --name "$(tf output -raw cluster_name)"
```

The load balancer, IP address, disks and registry still cost about $1 a day. To
stop paying, destroy it.

## Destroy

This permanently deletes the cluster, its data and the images.

```sh
tf plan -destroy
tf destroy
```

Then check that nothing is left. Both commands must print `false`:

```sh
az group exists --name rg-pulsemesh-dev
az group exists --name rg-pulsemesh-dev-nodes
```

If `destroy` stops because a resource group still contains resources, something
was added by hand. Look at what it is before you delete it. The budget goes with
the rest. The state storage account stays, for cents a month; delete
`rg-pulsemesh-tfstate` by hand when you no longer need it.

## Known limits

- Sign-in is off in this setup, and the live gateway sends every event to every
  connected browser, whatever the tenant.
- The data services have one replica each, no backups and no TLS.
- The stream processor has no health check, so only the backlog alert shows that
  it is stuck.
- Prometheus keeps three days of data, which is too short to report on the
  30-day objectives.
- There is no metric for events waiting in the API outbox.

## Run log

| Date | Where | Commit | What ran | Result |
|---|---|---|---|---|
| 2026-12-18 | kind v0.33.0 (Kubernetes 1.37.0), one node on a GitHub-hosted runner, [run 50200738119](https://github.com/axxess-triaxis/pulsemesh/actions/runs/50200738119) | `d29b4f0` | Every step of the `kind` job | Passed. Numbers below |

Numbers from that run. They come from a shared CI runner, so they are not a
production baseline:

- k6, 5 virtual users for 30 seconds: 19,826 requests, 660.8 a second, 0
  failed. Latency median 4.53 ms, p95 16.79 ms, maximum 279 ms.
- The API autoscaler went from 2 to 3 pods at 289% of its CPU request (target
  70%, maximum 4).
- Prometheus straight after the load: error ratio 0, slow-request ratio 0,
  processor backlog 595 events, all 19 SLO rules healthy.
- Upgrade to revision 2 passed the smoke test. The upgrade to a missing image
  failed after 90 seconds while the old pods kept serving, and the smoke test
  passed during it. `helm rollback` to revision 2 succeeded.
- After the rollback the outbox was empty, but the stream processor's group was
  36,586 events behind. It drained in 195 seconds, about 190 events a second.
  That is about 1.8 events per incident created, which fits the duplicate
  publishing by several API pods described in pull request 13; this run does
  not prove it.
- With `api.environment=Production`, a request without a token got 401.

Earlier runs of the same job found three faults, fixed before this run: the
topic Job used an `rpk` option that does not exist; the API sent metrics every
60 seconds, so its first export already held the whole load test and `rate()`
saw nothing; and the last pipeline check ran before the backlog had drained.
