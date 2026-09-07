#!/usr/bin/env bash
# Stay up while every unit and every HTTP probe is healthy. Exit (and take PID 1
# with us via FailureAction=exit) on the first sustained failure.
#
# The unit list and probe URLs come from /etc/kebab/health-plan.sh, generated
# from deploy/services.json. Do not hardcode services here.
set -euo pipefail

plan="${KEBAB_HEALTH_PLAN:-/etc/kebab/health-plan.sh}"
if [[ ! -r "$plan" ]]; then
  echo "kebab-watchdog: missing health plan at ${plan}" >&2
  exit 1
fi
# shellcheck source=/dev/null
source "$plan"

# An operator can bolt on one more URL without regenerating the plan.
extra_url="${KEBAB_WATCHDOG_EXTRA_URL:-}"
[[ -n "$extra_url" ]] && KEBAB_PROBE_URLS+=("$extra_url")

poll="${KEBAB_HEALTH_POLL_SECONDS}"
fail_limit="${KEBAB_HEALTH_FAIL_LIMIT}"
startup_timeout="${KEBAB_HEALTH_STARTUP_TIMEOUT}"

healthy() {
  local unit url
  for unit in "${KEBAB_UNITS[@]}"; do
    systemctl is-active --quiet "$unit" || return 1
  done
  for url in "${KEBAB_PROBE_URLS[@]}"; do
    curl -fsS --max-time 2 "$url" >/dev/null || return 1
  done
  return 0
}

fail() {
  echo "kebab-watchdog: $1" >&2
  systemctl --no-pager --full status "${KEBAB_UNITS[@]}" || true
  systemctl exit 1
  exit 1
}

echo "kebab-watchdog: ${KEBAB_STACK} stack, waiting up to ${startup_timeout}s for health"
deadline=$((SECONDS + startup_timeout))
until healthy; do
  (( SECONDS < deadline )) || fail "startup health timeout"
  sleep 1
done
echo "kebab-watchdog: stack is healthy"

failures=0
while true; do
  if healthy; then
    failures=0
  else
    failures=$((failures + 1))
    echo "kebab-watchdog: health check failed (${failures}/${fail_limit})" >&2
    (( failures < fail_limit )) || fail "stack is unhealthy; stopping the container"
  fi
  sleep "$poll"
done
