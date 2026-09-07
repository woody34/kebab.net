#!/usr/bin/env bash
# Wait until a kebab sidecar replies on NATS with a BusReply envelope.
# Usage: wait-bus.sh SUBJECT PAYLOAD_JSON [timeout-seconds]
set -euo pipefail

subject="${1:?subject required}"
payload="${2:?payload json required}"
timeout="${3:-90}"
server="${KEBAB_NATS_URL:-nats://127.0.0.1:4222}"
deadline=$((SECONDS + timeout))

while (( SECONDS < deadline )); do
  request_id="$(cat /proc/sys/kernel/random/uuid | tr -d '-')"
  body=$(printf '{"requestId":"%s","payload":%s}' "$request_id" "$payload")
  if output="$(nats --server "$server" req --timeout=2s "$subject" "$body" 2>&1)" \
    && grep -q '"requestId"' <<<"$output"; then
    echo "kebab bus ready: ${subject}"
    exit 0
  fi
  echo "kebab bus wait ${subject}: ${output:-no reply}" >&2
  sleep 1
done

echo "timed out waiting for ${subject} after ${timeout}s" >&2
exit 1
