#!/usr/bin/env bash
# Wait until a kebab sidecar replies on NATS. A business error still counts:
# no-responders is the failure we care about.
# Usage: wait-bus.sh SUBJECT PAYLOAD_JSON [timeout-seconds]
set -euo pipefail

subject="${1:?subject required}"
payload="${2:?payload json required}"
timeout="${3:-90}"
server="${KEBAB_NATS_URL:-nats://127.0.0.1:4222}"
deadline=$((SECONDS + timeout))
request_id="watchdog$(date +%s)"
body=$(printf '{"requestId":"%s","payload":%s}' "$request_id" "$payload")

while (( SECONDS < deadline )); do
  if nats --server "$server" req --timeout=2s "$subject" "$body" >/dev/null 2>&1; then
    exit 0
  fi
  sleep 1
done

echo "timed out waiting for ${subject} after ${timeout}s" >&2
exit 1
