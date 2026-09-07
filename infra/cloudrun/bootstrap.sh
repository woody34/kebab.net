#!/usr/bin/env bash
# One-time GCP setup for the kebab Cloud Run target: APIs, Artifact Registry,
# the assets bucket, the runtime service account, and the secrets.
# Re-running is safe; every step skips what already exists.
#
# It does not create MongoDB. Provision Atlas (or your own cluster) first and
# have its connection string ready.
set -euo pipefail

if [[ $# -gt 0 ]]; then
  echo "bootstrap.sh takes no arguments (got: $*)." >&2
  echo "  --public is a deploy.sh flag: ./infra/cloudrun/deploy.sh --public" >&2
  exit 2
fi

here="$(cd "$(dirname "$0")" && pwd)"
config="${KEBAB_CLOUDRUN_CONFIG:-${here}/config.env}"
# shellcheck source=/dev/null
source "${here}/lib.sh"
load_config "$config" || exit $?
: "${PROJECT_ID:?}" "${REGION:?}" "${REPOSITORY:?}" "${BUCKET:?}" "${RUNTIME_SA:?}"

gcloud() { command gcloud --project "$PROJECT_ID" "$@"; }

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

echo "==> assets bucket gs://${BUCKET}"
if ! gcloud storage buckets describe "gs://${BUCKET}" >/dev/null 2>&1; then
  # Uniform access: the object sidecar uses IAM, never per-object ACLs.
  gcloud storage buckets create "gs://${BUCKET}" \
    --location "$REGION" --uniform-bucket-level-access --quiet
fi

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
    echo "      printf '%s' 'PASTE_YOUR_REAL_CONNECTION_STRING' | gcloud secrets versions add ${name} --data-file=- --project ${PROJECT_ID}"
  fi
}

create_secret kebab-mongo-url manual
create_secret kebab-better-auth-secret generate
create_secret kebab-session-secret generate
create_secret kebab-ingest-token generate
create_secret kebab-publish-token generate

# Last, because it binds roles on the bucket and on each secret: both have to
# exist first. Delegated so there is one definition of what the service may do;
# granting a broader storage role here would quietly undo that script.
echo "==> runtime identity and its grants"
"${here}/service-account.sh" | sed 's/^/  /' 

echo
echo "Bootstrap done."
echo

# Ask, do not assume. Claiming this is empty when it is not sends people to
# re-add a secret they already set, and the example value below would overwrite
# a real connection string with a placeholder if pasted.
if gcloud secrets versions list kebab-mongo-url --filter 'state:ENABLED' \
     --format 'value(name)' 2>/dev/null | grep -q .; then
  echo "kebab-mongo-url has a value. Nothing left to do by hand."
else
  echo "One manual step remains: kebab-mongo-url has no version yet."
  echo "Provision MongoDB (Atlas, or your own cluster), then store its"
  echo "connection string, substituting your own credentials and host:"
  echo
  echo "  printf '%s' 'PASTE_YOUR_REAL_CONNECTION_STRING' \\"
  echo "    | gcloud secrets versions add kebab-mongo-url --data-file=- --project ${PROJECT_ID}"
  echo
  echo "If the cluster is on a private address, set VPC_CONNECTOR in config.env."
  echo "Atlas over public TLS needs no connector, but allowlist Cloud Run's egress."
fi
echo
echo "Then check everything without changing anything:"
echo "  infra/cloudrun/deploy.sh --preflight"
