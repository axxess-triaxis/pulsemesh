# Contributing to PulseMesh

PulseMesh is a polyglot repository: one Angular app, four services in four
languages, shared event contracts, and infrastructure. This guide covers how to
get a working setup, run each suite exactly as CI does, and get a change merged.
`README.md` covers what the platform does and how to run the full stack.

Use only synthetic incident data in code, fixtures, tests, screenshots, and
issues. Never commit secrets; local Compose defaults are development-only.

## Where things live

| Path | Language | Toolchain CI uses |
|---|---|---|
| `apps/web/` | Angular + TypeScript | Node 22, headless Chrome for Karma |
| `services/api/` | .NET 10 + C# (tests in `services/api.tests/`) | .NET SDK 10.0 |
| `services/live-gateway/` | Go | Go 1.23 |
| `services/stream-processor/` | Rust | stable Rust; `rdkafka` builds librdkafka with CMake |
| `services/ai/` | Python + FastAPI | Python 3.12 |
| `contracts/events/` | JSON Schema | Python 3.12 + `jsonschema` |
| `contracts/models/` | JSON Schema | Python 3.12 + `jsonschema` |
| `infra/` | Compose, Helm, Terraform, OpenTelemetry, Prometheus | Docker Compose, Helm 4, Terraform, promtool, kind |

`ROADMAP.md` lists the planned phases. `docs/ROADMAP_STATUS.md` records which
roadmap items are built and tested, with the files and tests behind each claim;
update it when your change moves an item.

## Running the checks

Every command below is what `.github/workflows/ci.yml` runs.
`tests/docs/test_contributing.py` fails if CI gains a command this guide does
not list, runs one from a different directory than the "(from ...)" line
above its block, or stops running a command listed here. You only need the
toolchain for the part you are changing.

Contracts, AI service, and this guide (from the repository root):

```sh
python -m pip install -r tests/contracts/requirements.txt
python -m unittest discover -s tests/contracts
python -m unittest discover -s tests/docs
python -m pip install -r services/ai/requirements-dev.txt
python -m pytest services/ai/tests
```

.NET API (from the repository root):

```sh
dotnet test services/api.tests/PulseMesh.Api.Tests.csproj
```

The outbox publisher tests need a real PostgreSQL server, because they test row
locks. CI starts a `postgres:17-alpine` service container for them. Locally, set
`PULSEMESH_TEST_POSTGRES` to a connection string for a development server, such
as the Compose `postgres` service; the user must be allowed to create
databases. Each test creates its own database and deletes it. Without the
variable these tests are skipped, so check the skipped count before you say they
passed. In CI (`CI` is set) a missing variable makes them fail.

Go live gateway (from `services/live-gateway/`):

```sh
go test ./...
```

Rust stream processor (from `services/stream-processor/`):

```sh
cargo test
```

On Windows this needs the MSVC C++ build tools. Without them, `link.exe`
resolves to Git Bash's `link` and the build fails. Running it in the
`rust:1` container (with `cmake` installed) works too.

Angular control room (from `apps/web/`):

```sh
npm ci
npm run build
npm test
```

`npm test` runs Karma with `ChromeHeadless`, so Chrome must be installed.

Compose files (from the repository root):

```sh
docker compose config --quiet
docker compose -f docker-compose.yml -f docker-compose.apache.yml --profile apache config --quiet
```

## Checking Kubernetes and Terraform changes

`.github/workflows/kubernetes.yml` runs on changes to `infra/`, the services,
the control room and the Kubernetes tests. Its quick checks need Helm 4,
Terraform and promtool:

```sh
helm lint infra/helm/pulsemesh --strict --values infra/helm/pulsemesh/values-dev.yaml
promtool test rules infra/observability/tests/slo-rules.test.yaml
terraform fmt -check -recursive infra/terraform
terraform -chdir=infra/terraform/environments/aks-dev init -backend=false
terraform -chdir=infra/terraform/environments/aks-dev validate
```

The workflow's second job installs the chart on a kind cluster. Never run
`terraform apply` from a pull request; it costs money. See
`docs/KUBERNETES_RUNBOOK.md`.

## Making a change

1. Branch from `main`. Never commit directly to `main`.
2. Fix bugs test-first: add a test that fails on `main` and shows the bug, then
   make it pass in the same pull request.
3. Changing an event? Event schemas are immutable once published. Add a new
   versioned schema and example in `contracts/events/` instead of editing one,
   and follow the compatibility policy in `contracts/events/README.md`. The
   contract tests check every `*.example.json` against its schema.
4. Keep each pull request to one concern, and say in the description what
   changed, what did not, and the exact commands you ran with their results.
5. A pull request is ready to merge when it is not a draft, has no conflicts,
   every check has passed on a head that includes current `main`, and every
   review thread is resolved. Merge with a merge commit, one pull request at a
   time.
6. Do not force-push shared branches. If a check fails, find out what failed
   and why before you re-run it.

## Reporting security issues

This repository has no private vulnerability reporting channel yet: GitHub
private vulnerability reporting is turned off and no security contact is
published. Until one exists, do not post vulnerability details in issues, pull
requests, or discussions, and do not open a public issue that says a
vulnerability exists. Setting up a private channel is an open item. See
`docs/THREAT_MODEL.md` for the current threat model and known gaps.
