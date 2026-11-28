# Kubernetes foundation

The Helm chart in `infra/helm/pulsemesh` is the starting point for deploying
service workloads. Before production use, add dedicated service accounts,
network policies, TLS/ingress, autoscaling, probes, resource sizing, secret
references, and environment-specific storage/broker dependencies.
