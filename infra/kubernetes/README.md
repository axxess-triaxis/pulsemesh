# Kubernetes foundation

The Helm chart in `infra/helm/pulsemesh` is the starting point for deploying
service workloads. Before production use, add dedicated service accounts,
network policies, TLS/ingress, autoscaling, probes, resource sizing, secret
references, and environment-specific storage/broker dependencies.

The API deployment runs outside Development and intentionally fails closed
without JWT configuration. Set `authentication.authority` and
`authentication.audience` in a private environment values file. Also set
`authentication.tokenUse` to the expected `token_use` claim value; this is
required so an ID token cannot satisfy the API's audience check. Set
`authentication.tenantClaim` to the verified tenant claim. For Cognito access
tokens, use `authentication.tokenUse: access`. Do not commit credentials or
expose the development tenant header.

The existing Helm release named `pulsemesh` retains its original API Deployment
and Service selectors; other release names use release-scoped selectors.
