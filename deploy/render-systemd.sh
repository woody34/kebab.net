#!/usr/bin/env bash
# Regenerate the systemd units from deploy/services.json. Pass --check to fail on drift.
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
for stack in os ms; do
  node "${root}/deploy/render-systemd.mjs" "$stack" "${root}/deploy/${stack}/systemd" "$@"
done
