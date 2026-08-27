#!/usr/bin/env bash
set -euo pipefail
exec /usr/local/lib/kebab/wait-bus.sh kebab.data.appearance.load '{}' "${1:-120}"
