#!/usr/bin/env bash
# Creates the development secrets in the current cluster with random passwords.
# Nothing is printed or written to disk. Existing secrets are left alone, because
# PostgreSQL keeps the password it was first started with.
#
# Usage: create-dev-secrets.sh [namespace] [monitoring-namespace]
set -euo pipefail

namespace="${1:-pulsemesh}"
monitoring="${2:-monitoring}"

for name in "$namespace" "$monitoring"; do
  kubectl get namespace "$name" >/dev/null 2>&1 || kubectl create namespace "$name"
done

if kubectl --namespace "$namespace" get secret pulsemesh-postgres >/dev/null 2>&1; then
  echo "Secret pulsemesh-postgres exists; keeping it."
else
  password="$(openssl rand -hex 24)"
  # Standard input, so the password never appears in a process list.
  kubectl --namespace "$namespace" create -f - <<EOF
apiVersion: v1
kind: Secret
metadata:
  name: pulsemesh-postgres
stringData:
  password: "${password}"
---
apiVersion: v1
kind: Secret
metadata:
  name: pulsemesh-api
stringData:
  postgres-connection-string: "Host=postgres;Port=5432;Database=pulsemesh;Username=pulsemesh;Password=${password};Maximum Pool Size=20"
  kafka-bootstrap-servers: "redpanda:9092"
EOF
fi

if kubectl --namespace "$monitoring" get secret grafana-admin >/dev/null 2>&1; then
  echo "Secret grafana-admin exists; keeping it."
else
  kubectl --namespace "$monitoring" create -f - <<EOF
apiVersion: v1
kind: Secret
metadata:
  name: grafana-admin
stringData:
  admin-user: admin
  admin-password: "$(openssl rand -hex 16)"
EOF
fi
