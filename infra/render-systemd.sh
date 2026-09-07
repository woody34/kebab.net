#!/usr/bin/env bash
# Regenerate the systemd units from infra/services.json. Pass --check to fail on drift.
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
for stack in os ms; do
  node "${root}/infra/render-systemd.mjs" "$stack" "${root}/infra/${stack}/systemd" "$@"
done
