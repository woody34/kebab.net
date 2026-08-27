#!/usr/bin/env bash
# Stay up while NATS, sidecars, and the API are healthy. Exit (and take PID 1
# with us via FailureAction=exit) on the first sustained failure.
set -euo pipefail

units=(kebab-nats.service kebab-data.service kebab-objects.service kebab-auth.service kebab-api.service)
api_url="${KEBAB_HEALTH_URL:-http://127.0.0.1:3000/api/health}"
nats_url="${KEBAB_NATS_HEALTH_URL:-http://127.0.0.1:8222/healthz}"
extra_url="${KEBAB_WATCHDOG_EXTRA_URL:-}"
startup_timeout="${KEBAB_HEALTH_STARTUP_TIMEOUT:-180}"
poll="${KEBAB_HEALTH_POLL_SECONDS:-5}"
fail_limit="${KEBAB_HEALTH_FAIL_LIMIT:-3}"

healthy() {
  local unit
  for unit in "${units[@]}"; do
    systemctl is-active --quiet "$unit" || return 1
  done
  curl -fsS --max-time 2 "$nats_url" >/dev/null || return 1
  curl -fsS --max-time 2 "$api_url" >/dev/null || return 1
  if [[ -n "$extra_url" ]]; then
    curl -fsS --max-time 2 "$extra_url" >/dev/null || return 1
  fi
  return 0
}

echo "kebab-watchdog: waiting up to ${startup_timeout}s for a healthy stack"
deadline=$((SECONDS + startup_timeout))
while (( SECONDS < deadline )); do
  if healthy; then
    echo "kebab-watchdog: stack is healthy"
    break
  fi
  if (( SECONDS + 1 >= deadline )); then
    echo "kebab-watchdog: startup health timeout" >&2
    systemctl --no-pager --full status "${units[@]}" || true
    systemctl exit 1
    exit 1
  fi
  sleep 1
done

failures=0
while true; do
  if healthy; then
    failures=0
  else
    failures=$((failures + 1))
    echo "kebab-watchdog: health check failed (${failures}/${fail_limit})" >&2
    if (( failures >= fail_limit )); then
      echo "kebab-watchdog: stack is unhealthy; stopping the container" >&2
      systemctl --no-pager --full status "${units[@]}" || true
      systemctl exit 1
      exit 1
    fi
  fi
  sleep "$poll"
done
