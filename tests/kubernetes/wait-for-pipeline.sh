#!/usr/bin/env bash
# Waits until the event pipeline is idle: no unpublished outbox rows and no lag
# in the stream processor's consumer group. Prints both every 10 seconds and the
# time it took, so the drain after a load test is measured, not guessed.
#
# Usage: wait-for-pipeline.sh [namespace] [max-seconds]
set -euo pipefail

namespace="${1:-pulsemesh}"
limit="${2:-600}"

kc() { kubectl --namespace "$namespace" "$@"; }
outbox() {
  kc exec postgres-0 -- psql --username pulsemesh --dbname pulsemesh --tuples-only --no-align \
    --command 'SELECT count(*) FROM "OutboxMessages" WHERE "PublishedAt" IS NULL' 2>/dev/null || echo "?"
}
lag() {
  kc exec redpanda-0 -- rpk group describe pulsemesh-stream-processor -X brokers=redpanda:9092 2>/dev/null |
    awk '$1 == "TOTAL-LAG" { print $2 }' || true
}

start=$SECONDS
while true; do
  pending="$(outbox)"
  behind="$(lag)"
  elapsed=$((SECONDS - start))
  echo "after ${elapsed}s: ${pending} unpublished outbox rows, processor lag ${behind:-?}"
  if [[ "$pending" == 0 && "$behind" == 0 ]]; then
    echo "ok   pipeline drained in ${elapsed}s"
    exit 0
  fi
  if ((elapsed >= limit)); then
    echo "FAIL pipeline still busy after ${limit}s" >&2
    exit 1
  fi
  sleep 10
done
