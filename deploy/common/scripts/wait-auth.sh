#!/usr/bin/env bash
set -euo pipefail
exec /usr/local/lib/kebab/wait-bus.sh kebab.auth.verify '{"token":"sidecar-readiness"}' "${1:-90}"
