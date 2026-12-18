#!/usr/bin/env bash
# Checks that Prometheus loaded the SLO rules and has real values for them, and
# prints the values. Run it soon after load-test.sh.
#
# Usage: check-slo-metrics.sh [monitoring-namespace] [--wait-for-api]
# With --wait-for-api it only waits until Prometheus has API request metrics.
# Run it that way before a load test: rate() ignores traffic that arrives
# before a counter's first sample.
set -euo pipefail

monitoring="${1:-monitoring}"
port=19090

kubectl --namespace "$monitoring" port-forward svc/prometheus-operated "$port:9090" >/dev/null &
forward=$!
trap 'kill "$forward" 2>/dev/null || true' EXIT

# Prints what Prometheus can see, to tell a missing scrape from a wrong name.
diagnose() {
  echo "--- scrape targets" >&2
  curl --silent "http://127.0.0.1:$port/api/v1/targets?state=active" |
    jq --raw-output '.data.activeTargets[] | select(.scrapePool | test("pulsemesh|redpanda"))
      | "\(.scrapePool) \(.health) \(.lastError)"' >&2 || true
  echo "--- SLO rule groups: health, last error, last evaluation" >&2
  curl --silent "http://127.0.0.1:$port/api/v1/rules" |
    jq --raw-output '.data.groups[] | select(.name | startswith("pulsemesh-")) | .file as $f | .rules[]
      | "\($f) \(.name) \(.health) \(.lastError // "") \(.lastEvaluation)"' >&2 || true
  echo "--- parts of the API error ratio, evaluated directly" >&2
  for query in \
    'sum(rate(http_server_request_duration_seconds_count{job="pulsemesh-api"}[5m]))' \
    'sum by (http_route, http_response_status_code) (rate(http_server_request_duration_seconds_count{job="pulsemesh-api",http_route=~"/?api/v1/.*"}[5m]))'; do
    echo "$query" >&2
    curl --silent --get "http://127.0.0.1:$port/api/v1/query" --data-urlencode "query=$query" |
      jq --compact-output '.data.result // .error' >&2 || true
  done
  echo "--- HTTP server series, first 20" >&2
  curl --silent --get "http://127.0.0.1:$port/api/v1/series" \
    --data-urlencode 'match[]={__name__=~"http_server.*"}' |
    jq --compact-output '.data[:20][]' >&2 || true
}

value() {
  curl --silent --get "http://127.0.0.1:$port/api/v1/query" --data-urlencode "query=$1" |
    jq --raw-output '.data.result[0].value[1] // empty' 2>/dev/null || true
}

if [[ "${2:-}" == --wait-for-api ]]; then
  series='count(http_server_request_duration_seconds_count{job="pulsemesh-api",http_route=~"/?api/v1/.*"})'
  for _ in $(seq 1 36); do
    if [[ -n "$(value "$series")" ]]; then
      echo "ok   Prometheus has API request metrics"
      exit 0
    fi
    sleep 5
  done
  echo "FAIL Prometheus has no API request metrics after three minutes" >&2
  diagnose
  exit 1
fi

for name in \
  pulsemesh:api_errors:ratio_rate5m \
  pulsemesh:api_slow:ratio_rate5m \
  pulsemesh:processor_backlog:events \
  'sum(kube_deployment_status_replicas_available{deployment="pulsemesh-api"})'; do
  result=""
  for _ in $(seq 1 36); do
    result="$(value "$name")"
    if [[ -n "$result" && "$result" != NaN ]]; then break; fi
    result=""
    sleep 5
  done
  if [[ -z "$result" ]]; then
    echo "FAIL no value for $name after three minutes" >&2
    diagnose
    exit 1
  fi
  echo "ok   $name = $result"
done

loaded="$(curl --silent "http://127.0.0.1:$port/api/v1/rules" |
  jq '[.data.groups[] | select(.name | startswith("pulsemesh-")) | .rules[] | select(.health == "ok")] | length')"
wanted="$(grep --count --extended-regexp '^ +- (record|alert):' \
  "$(cd "$(dirname "$0")" && pwd)/../../infra/helm/pulsemesh/files/slo-rules.yaml")"
if [[ "$loaded" != "$wanted" ]]; then
  echo "FAIL $loaded of $wanted SLO rules are healthy in Prometheus" >&2
  exit 1
fi
echo "ok   all $loaded SLO rules are healthy in Prometheus"
