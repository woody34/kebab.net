#!/usr/bin/env bash
# Build a kebab production image. Usage: deploy/build.sh ms|os
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
stack="${1:-}"
case "$stack" in
  ms)
    file="deploy/ms/Dockerfile"
    tag="kebab-prod-ms:latest"
    ;;
  os)
    file="deploy/os/Dockerfile"
    tag="kebab-prod-os:latest"
    ;;
  *)
    echo "usage: $0 ms|os" >&2
    exit 2
    ;;
esac

if docker info >/dev/null 2>&1; then
  docker=(docker)
elif sudo docker info >/dev/null 2>&1; then
  docker=(sudo docker)
else
  echo "Docker is required to build kebab production images." >&2
  exit 1
fi

cd "$root"
echo "Building ${tag} from ${file}"
"${docker[@]}" build -t "$tag" -f "$file" .
echo "Built ${tag}"
