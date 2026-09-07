#!/usr/bin/env bash
# Build a kebab production image. Usage: deploy/build.sh ms|os
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
stack="${1:-}"
case "$stack" in
  ms)
    file="deploy/ms/Dockerfile"
    tag="kebab-prod-ms:latest"
    target=""
    ;;
  os)
    file="deploy/os/Dockerfile"
    tag="kebab-prod-os:latest"
    # deploy/os/Dockerfile also builds the Cloud Run image, and that stage is
    # last. Name the target rather than taking docker's default.
    target="--target systemd"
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
# shellcheck disable=SC2086 -- target is a deliberate word split
"${docker[@]}" build $target -t "$tag" -f "$file" .
echo "Built ${tag}"
