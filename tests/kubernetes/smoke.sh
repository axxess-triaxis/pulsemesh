#!/usr/bin/env bash
# Checks a release installed with values-dev.yaml, from inside the cluster.
# Creates one synthetic incident per run.
#
# Usage: smoke.sh [namespace] [release]
# Set SKIP_PIPELINE=1 to skip the wait for the event to pass through Kafka, for
# example while a load test backlog is still draining.
set -euo pipefail

namespace="${1:-pulsemesh}"
release="${2:-pulsemesh}"
directory="$(cd "$(dirname "$0")" && pwd)"

api="http://${release}-api:8080"
web="http://${release}-web:8080"
gateway="http://${release}-live-gateway:8082"
ai="http://${release}-ai:8000"

kc() { kubectl --namespace "$namespace" "$@"; }
curl_in() { kc exec "$1" -- curl --silent --max-time 10 "${@:2}"; }
status() { curl_in smoke-client --output /dev/null --write-out '%{http_code}' "$@" || true; }

pass() { echo "ok   $1"; }
fail() { echo "FAIL $1" >&2; exit 1; }
expect() { # description, wanted, actual
  if [[ "$2" == "$3" ]]; then pass "$1"; else fail "$1: wanted $2, got $3"; fi
}

kc apply -f "$directory/client-pods.yaml" >/dev/null
kc wait --for=condition=Ready pod/smoke-client pod/smoke-outsider --timeout=120s >/dev/null

expect "API is ready" 200 "$(status "$api/health/ready")"
expect "live gateway is up" 200 "$(status "$gateway/health")"
expect "control room page loads" 200 "$(status "$web/")"

# Submit through the web proxy, which is the path a browser uses.
created="$(curl_in smoke-client --fail --request POST "$web/api/v1/incidents" \
  --header 'Content-Type: application/json' --header 'X-Tenant-Id: smoke-a' \
  --data '{"title":"Synthetic smoke-test incident","description":"Generated test data.","severity":"low"}')" \
  || fail "submitting an incident through the control room proxy"
id="$(jq --raw-output '.id' <<<"$created")"
[[ "$id" =~ ^[0-9a-f-]{36}$ ]] || fail "submitted incident has no id"
pass "incident submitted through the control room proxy"

expect "its tenant can read it" 200 \
  "$(status --header 'X-Tenant-Id: smoke-a' "$api/api/v1/incidents/$id")"
expect "another tenant cannot read it" 404 \
  "$(status --header 'X-Tenant-Id: smoke-b' "$api/api/v1/incidents/$id")"
expect "an invalid incident is refused" 400 \
  "$(status --request POST --header 'Content-Type: application/json' --data '{"title":"x"}' "$api/api/v1/incidents")"

websocket=(--http1.1 --max-time 3 --header 'Connection: Upgrade' --header 'Upgrade: websocket'
  --header 'Sec-WebSocket-Version: 13' --header "Sec-WebSocket-Key: $(head -c 16 /dev/urandom | base64)")
expect "WebSocket opens for an allowed origin" 101 \
  "$(status "${websocket[@]}" --header 'Origin: http://localhost:4200' "$web/ws")"
expect "WebSocket is refused for another origin" 403 \
  "$(status "${websocket[@]}" --header 'Origin: http://other.example' "$web/ws")"

triage="$(curl_in smoke-client --request POST "$ai/v1/triage" --header 'Content-Type: application/json' \
  --data '{"incident_id":"smoke","tenant_id":"smoke-a","severity":"low"}' | jq --raw-output '.status')"
expect "AI triage makes no recommendation" insufficient_evidence "$triage"

# 000 is curl's status when no HTTP response arrived at all.
outsider="$(curl_in smoke-outsider --max-time 5 --output /dev/null --write-out '%{http_code}' "$api/health" || true)"
expect "network policy refuses other pods" 000 "$outsider"

if [[ "${SKIP_PIPELINE:-0}" != 1 ]]; then
  for _ in $(seq 1 30); do
    # Read everything first: a pipe that grep closes early counts as a failure.
    events="$(kc exec redpanda-0 -- rpk topic consume pulsemesh.incidents.validated.v1 \
      --offset :end --format '%v\n' -X brokers=redpanda:9092 2>/dev/null || true)"
    if [[ "$events" == *"$id"* ]]; then
      pass "event went through the outbox, the broker and the stream processor"
      exit 0
    fi
    sleep 2
  done
  fail "event did not reach the validated topic within a minute"
fi
