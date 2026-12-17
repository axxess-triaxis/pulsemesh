# Kubernetes

`docs/KUBERNETES_RUNBOOK.md` explains how to deploy, scale, roll back and
destroy the development environment.

| Path | What it is |
|---|---|
| `infra/helm/pulsemesh` | Chart for the API, control room, live gateway, stream processor, AI service and OpenTelemetry collector |
| `infra/helm/pulsemesh/values-dev.yaml` | Full development setup, used by CI and AKS. API sign-in is off |
| `dev-dependencies.yaml` | Single-replica PostgreSQL, Redis and Redpanda for development clusters |
| `create-dev-secrets.sh` | Creates random development passwords in the cluster |

With the default values the chart installs only the API, as before. Before
production use it still needs TLS and ingress, managed data services, and broker
and Redis sign-in, which the gateway and the processor do not support yet.

The API deployment runs outside Development by default and intentionally fails
closed without JWT configuration. Set `authentication.authority` and
`authentication.audience` in a private environment values file; the chart does
not render without them. Also set
`authentication.tokenUse` to the expected `token_use` claim value; this is
required so an ID token cannot satisfy the API's audience check. Set
`authentication.tenantClaim` to the verified tenant claim. For Cognito access
tokens, use `authentication.tokenUse: access`. Do not commit credentials or
expose the development tenant header. Development mode renders only with
`api.allowDevelopmentAuthBypass: true`.

The existing Helm release named `pulsemesh` retains its original API Deployment
and Service selectors; other release names use release-scoped selectors.
