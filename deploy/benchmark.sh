#!/usr/bin/env bash
# Build both production images and compare image size, time-to-healthy, and RSS.
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
results="${root}/deploy/benchmark-results.md"
mkdir -p /tmp/kebab-prod-bench

if docker info >/dev/null 2>&1; then
  docker=(docker)
elif sudo docker info >/dev/null 2>&1; then
  docker=(sudo docker)
else
  echo "Docker is required to benchmark kebab production images." >&2
  exit 1
fi

compose() {
  "${docker[@]}" compose "$@"
}

image_mb() {
  "${docker[@]}" image inspect --format '{{.Size}}' "$1" | awk '{ printf "%.1f", $1/1024/1024 }'
}

stats_mem_mib() {
  local raw
  raw="$("${docker[@]}" stats --no-stream --format '{{.MemUsage}}' "$1" | awk '{print $1}')"
  case "$raw" in
    *GiB) awk -v v="${raw%GiB}" 'BEGIN { printf "%.1f", v*1024 }' ;;
    *MiB) awk -v v="${raw%MiB}" 'BEGIN { printf "%.1f", v }' ;;
    *KiB) awk -v v="${raw%KiB}" 'BEGIN { printf "%.1f", v/1024 }' ;;
    *) echo "$raw" ;;
  esac
}

wait_http() {
  local url="$1"
  local timeout="$2"
  local deadline=$((SECONDS + timeout))
  while (( SECONDS < deadline )); do
    if curl -fsS --max-time 2 "$url" >/dev/null; then
      return 0
    fi
    sleep 1
  done
  return 1
}

bench_stack() {
  local name="$1"
  local compose_file="$2"
  local project="$3"
  local image="$4"
  local log="/tmp/kebab-prod-bench/${name}.log"

  echo "=== ${name}: starting backends + kebab ==="
  compose -p "$project" -f "$compose_file" down --remove-orphans >/dev/null 2>&1 || true
  local start=$SECONDS
  compose -p "$project" -f "$compose_file" up -d --no-build >"$log" 2>&1
  local kebab_cid
  kebab_cid="$(compose -p "$project" -f "$compose_file" ps -q kebab)"
  if [[ -z "$kebab_cid" ]]; then
    echo "${name}: kebab container did not start" >&2
    cat "$log" >&2
    return 1
  fi

  if ! wait_http http://127.0.0.1:3000/api/health 240; then
    echo "${name}: /api/health did not become ready" >&2
    "${docker[@]}" logs "$kebab_cid" | tail -n 80 >&2 || true
    compose -p "$project" -f "$compose_file" ps >&2 || true
    compose -p "$project" -f "$compose_file" down --remove-orphans >/dev/null 2>&1 || true
    return 1
  fi
  local healthy=$((SECONDS - start))
  sleep 3
  local kebab_mem backends_mem total_mem
  kebab_mem="$(stats_mem_mib "$kebab_cid")"
  backends_mem=0
  local cid
  for cid in $(compose -p "$project" -f "$compose_file" ps -q); do
    backends_mem="$(awk -v a="$backends_mem" -v b="$(stats_mem_mib "$cid")" 'BEGIN { printf "%.1f", a+b }')"
  done
  total_mem="$backends_mem"
  "${docker[@]}" inspect --format '{{.State.Status}} {{.State.ExitCode}}' "$kebab_cid" >>"$log"
  compose -p "$project" -f "$compose_file" down --remove-orphans >/dev/null 2>&1 || true
  printf '%s %s %s %s\n' "$name" "$healthy" "$kebab_mem" "$total_mem"
}

ensure_bridge_forward() {
  # Nested Docker hosts sometimes keep an iptables-legacy FORWARD DROP that
  # nftables Docker rules never see. Same-bridge traffic then black-holes.
  if ! command -v iptables-legacy >/dev/null 2>&1; then
    return 0
  fi
  iptables-legacy -P FORWARD ACCEPT >/dev/null 2>&1 || \
    sudo iptables-legacy -P FORWARD ACCEPT >/dev/null 2>&1 || true
}

cd "$root"
ensure_bridge_forward
# Dev stacks share backend ports with the prod compose files.
compose -p kebab down --remove-orphans >/dev/null 2>&1 || true
compose -p kebab-ms down --remove-orphans >/dev/null 2>&1 || true
compose -p kebab-os down --remove-orphans >/dev/null 2>&1 || true
compose -p kebab-mongodb down --remove-orphans >/dev/null 2>&1 || true

echo "Building images"
ms_build_start=$SECONDS
"$root/scripts/build-prod-ms.sh"
ms_build=$((SECONDS - ms_build_start))
os_build_start=$SECONDS
"$root/scripts/build-prod-os.sh"
os_build=$((SECONDS - os_build_start))

ms_size="$(image_mb kebab-prod-ms:latest)"
os_size="$(image_mb kebab-prod-os:latest)"

ms_row="$(bench_stack ms "$root/deploy/docker-compose.prod-ms.yml" kebab-prod-ms kebab-prod-ms:latest)"
os_row="$(bench_stack os "$root/deploy/docker-compose.prod-os.yml" kebab-prod-os kebab-prod-os:latest)"

ms_healthy="$(echo "$ms_row" | awk '{print $2}')"
ms_kebab_mem="$(echo "$ms_row" | awk '{print $3}')"
ms_total_mem="$(echo "$ms_row" | awk '{print $4}')"
os_healthy="$(echo "$os_row" | awk '{print $2}')"
os_kebab_mem="$(echo "$os_row" | awk '{print $3}')"
os_total_mem="$(echo "$os_row" | awk '{print $4}')"

{
  echo "# Kebab production image benchmark"
  echo
  echo "Measured on $(uname -srm) at $(date -u +%Y-%m-%dT%H:%M:%SZ)."
  echo "Time-to-healthy is compose-up (backends + kebab) until GET /api/health returns 200."
  echo
  echo "| stack | image | image size | build time | time to healthy | kebab RSS | stack RSS |"
  echo "| --- | --- | ---: | ---: | ---: | ---: | ---: |"
  echo "| Microsoft (Entra / Azure Storage / SQL) | kebab-prod-ms | ${ms_size} MiB | ${ms_build}s | ${ms_healthy}s | ${ms_kebab_mem} MiB | ${ms_total_mem} MiB |"
  echo "| Open (Better Auth / GCS / Mongo) | kebab-prod-os | ${os_size} MiB | ${os_build}s | ${os_healthy}s | ${os_kebab_mem} MiB | ${os_total_mem} MiB |"
} | tee "$results"
