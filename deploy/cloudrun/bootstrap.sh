#!/usr/bin/env bash
# One-time GCP setup for the kebab Cloud Run target: APIs, Artifact Registry,
# the assets bucket, the runtime service account, and the secrets.
# Re-running is safe; every step skips what already exists.
#
# It does not create MongoDB. Provision Atlas (or your own cluster) first and
# have its connection string ready.
set -euo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
config="${KEBAB_CLOUDRUN_CONFIG:-${here}/config.env}"
[[ -f "$config" ]] || { echo "missing ${config}. Copy config.example.env." >&2; exit 2; }
set -a
# shellcheck source=/dev/null
source "$config"
set +a
: "${PROJECT_ID:?}" "${REGION:?}" "${REPOSITORY:?}" "${BUCKET:?}" "${RUNTIME_SA:?}"

gcloud() { command gcloud --project "$PROJECT_ID" "$@"; }
sa_name="${RUNTIME_SA%%@*}"

echo "==> enabling APIs"
gcloud services enable \
  run.googleapis.com \
  artifactregistry.googleapis.com \
  secretmanager.googleapis.com \
  storage.googleapis.com \
  cloudbuild.googleapis.com \
  --quiet

echo "==> Artifact Registry ${REPOSITORY}"
gcloud artifacts repositories describe "$REPOSITORY" --location "$REGION" >/dev/null 2>&1 \
  || gcloud artifacts repositories create "$REPOSITORY" \
       --repository-format docker --location "$REGION" \
       --description "kebab production images" --quiet

echo "==> Cloud Build push access to ${REPOSITORY}"
# Cloud Run is amd64-only, so the image is built on Cloud Build rather than
# emulated locally. Which identity runs the build depends on the project's age:
# older projects use the legacy Cloud Build agent, newer ones default to the
# Compute Engine service account. Grant both; a missing one is a harmless no-op.
project_number="$(gcloud projects describe "$PROJECT_ID" --format 'value(projectNumber)')"
for builder in \
  "${project_number}@cloudbuild.gserviceaccount.com" \
  "${project_number}-compute@developer.gserviceaccount.com"; do
  gcloud artifacts repositories add-iam-policy-binding "$REPOSITORY" \
    --location "$REGION" \
    --member "serviceAccount:${builder}" \
    --role roles/artifactregistry.writer --quiet >/dev/null 2>&1 \
    && echo "    ${builder} can push" \
    || echo "    ${builder} not present, skipped"
done

echo "==> runtime service account ${RUNTIME_SA}"
gcloud iam service-accounts describe "$RUNTIME_SA" >/dev/null 2>&1 \
  || gcloud iam service-accounts create "$sa_name" \
       --display-name "kebab Cloud Run runtime" --quiet

echo "==> assets bucket gs://${BUCKET}"
if ! gcloud storage buckets describe "gs://${BUCKET}" >/dev/null 2>&1; then
  # Uniform access: the object sidecar uses IAM, never per-object ACLs.
  gcloud storage buckets create "gs://${BUCKET}" \
    --location "$REGION" --uniform-bucket-level-access --quiet
fi
# objectAdmin, not admin: the sidecar reads, writes and deletes objects but has
# no business changing the bucket's own policy.
gcloud storage buckets add-iam-policy-binding "gs://${BUCKET}" \
  --member "serviceAccount:${RUNTIME_SA}" \
  --role roles/storage.objectAdmin --quiet >/dev/null

echo "==> secrets"
create_secret() {
  local name="$1" generate="$2"
  if gcloud secrets describe "$name" >/dev/null 2>&1; then
    echo "    ${name} exists"
  elif [[ "$generate" == "generate" ]]; then
    gcloud secrets create "$name" --replication-policy automatic --quiet
    openssl rand -base64 48 | tr -d '\n' | gcloud secrets versions add "$name" --data-file=- --quiet >/dev/null
    echo "    ${name} created with a random value"
  else
    gcloud secrets create "$name" --replication-policy automatic --quiet
    echo "    ${name} created EMPTY -- add a version before deploying:"
    echo "      printf '%s' 'mongodb+srv://...' | gcloud secrets versions add ${name} --data-file=- --project ${PROJECT_ID}"
  fi
  gcloud secrets add-iam-policy-binding "$name" \
    --member "serviceAccount:${RUNTIME_SA}" \
    --role roles/secretmanager.secretAccessor --quiet >/dev/null
}

create_secret kebab-mongo-url manual
create_secret kebab-better-auth-secret generate
create_secret kebab-session-secret generate
create_secret kebab-ingest-token generate
create_secret kebab-publish-token generate

echo
echo "Bootstrap done."
echo
echo "One manual step remains: kebab-mongo-url is empty. Provision MongoDB"
echo "(Atlas, or your own cluster) and store its connection string:"
echo
echo "  printf '%s' 'mongodb+srv://user:pass@cluster/?retryWrites=true' \\"
echo "    | gcloud secrets versions add kebab-mongo-url --data-file=- --project ${PROJECT_ID}"
echo
echo "If the cluster is on a private address, set VPC_CONNECTOR in config.env."
echo "Atlas over public TLS needs no connector, but allowlist Cloud Run's egress."
echo
echo "Then check everything without changing anything:"
echo "  deploy/cloudrun/deploy.sh --preflight"
