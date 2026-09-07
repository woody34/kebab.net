#!/usr/bin/env bash
# Build the kebab image, push it to Artifact Registry, and apply the Cloud Run
# service. Run infra/cloudrun/bootstrap.sh once first.
#
#   infra/cloudrun/deploy.sh                 preflight, build on Cloud Build, deploy
#   infra/cloudrun/deploy.sh --preflight     check everything, change nothing
#   infra/cloudrun/deploy.sh --local-build   build here with buildx instead
#   infra/cloudrun/deploy.sh --build-only    build and push, do not deploy
#   infra/cloudrun/deploy.sh --public        also open the service to the internet
#
# Cloud Build is the default because Cloud Run runs linux/amd64 only. On an Apple
# Silicon machine a local build goes through qemu emulation, which turns a
# two-minute .NET publish into a long one. --local-build is there for when you
# want the image on this machine too.
set -euo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
root="$(cd "${here}/../.." && pwd)"
config="${KEBAB_CLOUDRUN_CONFIG:-${here}/config.env}"

preflight_only=false
local_build=false
build_only=false
public=false
for arg in "$@"; do
  case "$arg" in
    --preflight) preflight_only=true ;;
    --local-build) local_build=true ;;
    --build-only) build_only=true ;;
    --public) public=true ;;
    *) echo "unknown option: ${arg}" >&2; exit 2 ;;
  esac
done

# shellcheck source=/dev/null
source "${here}/lib.sh"
load_config "$config" || exit $?

: "${PROJECT_ID:?set PROJECT_ID in config.env}"
: "${REGION:?set REGION in config.env}"
: "${SERVICE:?set SERVICE in config.env}"
: "${REPOSITORY:?set REPOSITORY in config.env}"
: "${BUCKET:?set BUCKET in config.env}"
: "${RUNTIME_SA:?set RUNTIME_SA in config.env}"
: "${MIN_INSTANCES:=0}" "${MAX_INSTANCES:=4}" "${VPC_CONNECTOR:=}"

gc() { gcloud --project "$PROJECT_ID" "$@"; }

# ----------------------------------------------------------------- preflight
# Everything that would fail halfway through a deploy, checked up front. A
# half-applied Cloud Run service is worse than one that never started.
problems=0
note_problem() { echo "  FAIL  $1" >&2; problems=$((problems + 1)); }
note_ok() { echo "  ok    $1"; }

echo "==> preflight"

account="$(gcloud config get-value account 2>/dev/null || true)"
if [[ -z "$account" || "$account" == "(unset)" ]]; then
  note_problem "not logged in. Run: gcloud auth login"
else
  note_ok "authenticated as ${account}"
fi

if gc projects describe "$PROJECT_ID" >/dev/null 2>&1; then
  note_ok "project ${PROJECT_ID}"
else
  note_problem "cannot see project ${PROJECT_ID}"
fi

for api in run artifactregistry secretmanager storage cloudbuild; do
  if gc services list --enabled --filter "config.name:${api}.googleapis.com" --format 'value(config.name)' 2>/dev/null | grep -q .; then
    note_ok "${api}.googleapis.com enabled"
  else
    note_problem "${api}.googleapis.com is not enabled. Re-run infra/cloudrun/bootstrap.sh"
  fi
done

if gc artifacts repositories describe "$REPOSITORY" --location "$REGION" >/dev/null 2>&1; then
  note_ok "Artifact Registry ${REPOSITORY} in ${REGION}"
else
  note_problem "Artifact Registry ${REPOSITORY} missing in ${REGION}"
fi

if gc storage buckets describe "gs://${BUCKET}" >/dev/null 2>&1; then
  note_ok "bucket gs://${BUCKET}"
else
  note_problem "bucket gs://${BUCKET} missing"
fi

# `describe` resolves any service account the caller can see, including ones
# owned by other projects, so it cannot answer "is this ours". Listing the
# project's own accounts can.
if ! gc iam service-accounts describe "$RUNTIME_SA" >/dev/null 2>&1; then
  note_problem "service account ${RUNTIME_SA} does not exist"
elif gc iam service-accounts list --format 'value(email)' 2>/dev/null | grep -qx "$RUNTIME_SA"; then
  note_ok "runtime service account belongs to ${PROJECT_ID}"
else
  note_problem "service account ${RUNTIME_SA} belongs to another project.
        Cloud Run will not run as it without cross-project grants.
        Create one here: infra/cloudrun/service-account.sh"
fi

# A secret with no version deploys fine and then crashes the container on the
# first read, so check for versions rather than for the secret.
for secret in kebab-mongo-url kebab-better-auth-secret kebab-session-secret kebab-ingest-token kebab-publish-token; do
  if ! gc secrets describe "$secret" >/dev/null 2>&1; then
    note_problem "secret ${secret} does not exist"
  elif ! gc secrets versions list "$secret" --filter 'state:ENABLED' --format 'value(name)' 2>/dev/null | grep -q .; then
    note_problem "secret ${secret} has no enabled version. Add one:
          printf '%s' '<value>' | gcloud secrets versions add ${secret} --data-file=- --project ${PROJECT_ID}"
  else
    note_ok "secret ${secret}"
  fi
done

if $local_build; then
  docker info >/dev/null 2>&1 || note_problem "Docker is not running, needed for --local-build"
fi

if (( problems > 0 )); then
  echo >&2
  echo "${problems} problem(s). Nothing was changed." >&2
  exit 1
fi
echo "  preflight clean"

if $preflight_only; then
  exit 0
fi

# --------------------------------------------------------------------- build
tag="$(git -C "$root" rev-parse --short HEAD)"
git -C "$root" diff --quiet || tag="${tag}-dirty"
IMAGE="${REGION}-docker.pkg.dev/${PROJECT_ID}/${REPOSITORY}/${SERVICE}:${tag}"

if $local_build; then
  echo "==> building ${IMAGE} locally for linux/amd64"
  docker build --platform linux/amd64 --target cloudrun \
    -t "$IMAGE" -f "${root}/infra/os/Dockerfile" "$root"
  echo "==> pushing"
  gcloud auth configure-docker "${REGION}-docker.pkg.dev" --quiet
  docker push "$IMAGE"
else
  echo "==> building ${IMAGE} on Cloud Build (native amd64)"
  # --config, not --tag: --tag cannot name a Dockerfile or a build target.
  # .gcloudignore keeps the upload to what the Dockerfile actually reads.
  gc builds submit "$root" \
    --config "${here}/cloudbuild.yaml" \
    --substitutions "_IMAGE=${IMAGE}"
fi

if $build_only; then
  echo "built ${IMAGE}"
  exit 0
fi

# -------------------------------------------------------------------- render
# Pure bash substitution: no envsubst (not on a stock macOS) and no sed, so a
# value containing a slash or ampersand cannot corrupt the output.
render() {
  local content var
  content="$(cat "${here}/service.yaml")"
  for var in SERVICE REGION IMAGE PROJECT_ID BUCKET RUNTIME_SA MIN_INSTANCES MAX_INSTANCES VPC_CONNECTOR; do
    content="${content//\$\{${var}\}/${!var}}"
  done
  if [[ -z "$VPC_CONNECTOR" ]]; then
    # An empty connector annotation is rejected outright, so drop both lines.
    content="$(printf '%s\n' "$content" | grep -v 'vpc-access-connector:' | grep -v 'vpc-access-egress:')"
  fi
  printf '%s\n' "$content"
}

rendered="$(mktemp)"
trap 'rm -f "$rendered"' EXIT
render > "$rendered"

echo "==> applying service"
gc run services replace "$rendered" --region "$REGION" --quiet

url="$(gc run services describe "$SERVICE" --region "$REGION" --format 'value(status.url)')"

if $public; then
  # Outward-facing and not undone by a later deploy: only on an explicit flag.
  echo "==> granting public access (--public)"
  gc run services add-iam-policy-binding "$SERVICE" --region "$REGION" \
    --member allUsers --role roles/run.invoker --quiet >/dev/null
fi

echo
echo "deployed ${IMAGE}"
echo "  ${url}"
if ! $public; then
  echo
  echo "The service is private. Reach it with an identity token:"
  echo "  curl -H \"Authorization: Bearer \$(gcloud auth print-identity-token)\" ${url}/api/health"
  echo "Open it to the internet with: infra/cloudrun/deploy.sh --public"
fi
