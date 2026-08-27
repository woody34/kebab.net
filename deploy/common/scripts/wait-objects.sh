#!/usr/bin/env bash
set -euo pipefail
exec /usr/local/lib/kebab/wait-bus.sh kebab.objects.get '{"key":"sidecar-readiness"}' "${1:-90}"
