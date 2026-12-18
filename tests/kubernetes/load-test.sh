#!/usr/bin/env bash
# Runs the k6 load test as a Job in the cluster and prints its summary. Fails if
# a threshold is missed. Expects a release named pulsemesh.
#
# Usage: load-test.sh [namespace]
set -euo pipefail

namespace="${1:-pulsemesh}"
directory="$(cd "$(dirname "$0")" && pwd)"
job=k6-incident-submission

kc() { kubectl --namespace "$namespace" "$@"; }

kc delete job "$job" --ignore-not-found >/dev/null
kc create configmap k6-script --from-file="$directory/../load/incident-submission.js" \
  --dry-run=client --output yaml | kc apply -f - >/dev/null
kc apply -f "$directory/load-job.yaml" >/dev/null

for _ in $(seq 1 60); do
  finished="$(kc get job "$job" --output jsonpath='{.status.succeeded}/{.status.failed}')"
  case "$finished" in
    1/*)
      kc logs "job/$job"
      exit 0
      ;;
    */1)
      kc logs "job/$job"
      echo "The load test failed or missed a threshold." >&2
      exit 1
      ;;
  esac
  sleep 5
done

kc describe job "$job"
echo "The load test did not finish within five minutes." >&2
exit 1
