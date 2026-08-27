#!/usr/bin/env bash
# Wait until URL returns HTTP 2xx. Usage: wait-http.sh URL [timeout-seconds]
set -euo pipefail

url="${1:?url required}"
timeout="${2:-60}"
deadline=$((SECONDS + timeout))

while (( SECONDS < deadline )); do
  if curl -fsS --max-time 2 "$url" >/dev/null; then
    exit 0
  fi
  sleep 1
done

echo "timed out waiting for ${url} after ${timeout}s" >&2
exit 1
