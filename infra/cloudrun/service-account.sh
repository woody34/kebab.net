#!/usr/bin/env bash
# Create a least-privilege runtime identity for the kebab Cloud Run service.
#
#   infra/cloudrun/service-account.sh           create and grant
#   infra/cloudrun/service-account.sh --audit   show what it can do, change nothing
#
# The service gets exactly what it uses and nothing else:
#
#   storage.objects.create + storage.objects.get   on gs://$BUCKET only
#   secretmanager.secretAccessor                   on the five kebab secrets only
#
# The object sidecar serves two bus subjects, kebab.objects.put and
# kebab.objects.get, so it needs create and read on objects. It never deletes,
# never lists, and never touches bucket policy. No predefined role is that
# narrow -- objectViewer cannot write, objectCreator cannot read, and objectUser
# and objectAdmin both add delete -- so this defines a custom role with those
# two permissions and nothing more.
#
# Nothing here is granted at the project level. Compare that with the Compute
# Engine default service account, which normally carries Editor on the whole
# project: running the container as that makes a compromise of the app a
# compromise of everything in the project.
set -euo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
config="${KEBAB_CLOUDRUN_CONFIG:-${here}/config.env}"

audit=false
[[ "${1:-}" == "--audit" ]] && audit=true
if [[ -n "${1:-}" && "$1" != "--audit" ]]; then
  echo "usage: $0 [--audit]" >&2
  exit 2
fi

# shellcheck source=/dev/null
source "${here}/lib.sh"
load_config "$config" || exit $?
: "${PROJECT_ID:?}" "${BUCKET:?}"

# The account this script manages. Deliberately not RUNTIME_SA: that variable is
# what the service currently runs as, and the whole point is to replace it.
SA_NAME="${KEBAB_RUNTIME_SA_NAME:-kebab-run}"
SA="${SA_NAME}@${PROJECT_ID}.iam.gserviceaccount.com"
ROLE_ID="${KEBAB_OBJECT_ROLE_ID:-kebabObjectReadWrite}"
SECRETS=(kebab-mongo-url kebab-better-auth-secret kebab-session-secret kebab-ingest-token kebab-publish-token)

gc() { gcloud --project "$PROJECT_ID" "$@"; }

# ------------------------------------------------------------------- audit
if $audit; then
  echo "runtime identity: ${SA}"
  if ! gc iam service-accounts describe "$SA" >/dev/null 2>&1; then
    echo "  does not exist yet. Run this script without --audit."
    exit 0
  fi
  echo
  echo "project-level roles (should be empty):"
  gc projects get-iam-policy "$PROJECT_ID" \
    --flatten 'bindings[].members' \
    --filter "bindings.members:serviceAccount:${SA}" \
    --format 'value(bindings.role)' | sed 's/^/  /' || true
  echo
  echo "bucket gs://${BUCKET}:"
  gc storage buckets get-iam-policy "gs://${BUCKET}" \
    --flatten 'bindings[].members' \
    --filter "bindings.members:serviceAccount:${SA}" \
    --format 'value(bindings.role)' | sed 's/^/  /' || true
  echo
  echo "secrets:"
  for secret in "${SECRETS[@]}"; do
    roles="$(gc secrets get-iam-policy "$secret" \
      --flatten 'bindings[].members' \
      --filter "bindings.members:serviceAccount:${SA}" \
      --format 'value(bindings.role)' 2>/dev/null | tr '\n' ' ')"
    echo "  ${secret}: ${roles:-none}"
  done
  echo
  echo "custom role ${ROLE_ID} permissions:"
  gc iam roles describe "$ROLE_ID" --project "$PROJECT_ID" \
    --format 'value(includedPermissions)' 2>/dev/null | tr ',' '\n' | sed 's/^/  /' \
    || echo "  role not defined"
  exit 0
fi

# ------------------------------------------------------------------ create
echo "==> service account ${SA}"
if gc iam service-accounts describe "$SA" >/dev/null 2>&1; then
  echo "    exists"
else
  gc iam service-accounts create "$SA_NAME" \
    --display-name "kebab Cloud Run runtime" \
    --description "Runs the kebab service. Object read/write on one bucket, read on five secrets." \
    --quiet
  echo "    created"
fi

echo "==> custom role ${ROLE_ID}"
# gcloud takes these comma-separated, as one argument.
role_permissions="storage.objects.create,storage.objects.get"
role_spec=(
  --title "kebab object read/write"
  --description "Create and read objects. No delete, no list, no ACL changes."
  --permissions "$role_permissions"
  --stage GA
)
if gc iam roles describe "$ROLE_ID" --project "$PROJECT_ID" >/dev/null 2>&1; then
  gc iam roles update "$ROLE_ID" --project "$PROJECT_ID" "${role_spec[@]}" --quiet >/dev/null
  echo "    updated"
elif gc iam roles describe "$ROLE_ID" --project "$PROJECT_ID" 2>&1 | grep -q 'deleted'; then
  # A custom role deleted in the last 7 days blocks reuse of its id.
  gc iam roles undelete "$ROLE_ID" --project "$PROJECT_ID" --quiet >/dev/null
  gc iam roles update "$ROLE_ID" --project "$PROJECT_ID" "${role_spec[@]}" --quiet >/dev/null
  echo "    undeleted and updated"
else
  gc iam roles create "$ROLE_ID" --project "$PROJECT_ID" "${role_spec[@]}" --quiet >/dev/null
  echo "    created"
fi

echo "==> bucket gs://${BUCKET}"
gc storage buckets add-iam-policy-binding "gs://${BUCKET}" \
  --member "serviceAccount:${SA}" \
  --role "projects/${PROJECT_ID}/roles/${ROLE_ID}" --quiet >/dev/null
echo "    granted ${ROLE_ID} on the bucket only"

echo "==> secrets"
for secret in "${SECRETS[@]}"; do
  if gc secrets describe "$secret" >/dev/null 2>&1; then
    gc secrets add-iam-policy-binding "$secret" \
      --member "serviceAccount:${SA}" \
      --role roles/secretmanager.secretAccessor --quiet >/dev/null
    echo "    ${secret}: accessor"
  else
    echo "    ${secret}: MISSING, run bootstrap.sh first" >&2
  fi
done

# Deploying a Cloud Run service that runs as another identity requires acting as
# it. Without this the deploy fails on permission, not on anything in the image.
echo "==> letting you deploy services that run as it"
deployer="$(gcloud config get-value account 2>/dev/null)"
gc iam service-accounts add-iam-policy-binding "$SA" \
  --member "user:${deployer}" \
  --role roles/iam.serviceAccountUser --quiet >/dev/null
echo "    ${deployer} can act as ${SA_NAME}"

# ------------------------------------------------------------------ finish
current="${RUNTIME_SA:-}"
echo
if [[ "$current" == "$SA" ]]; then
  echo "config.env already points at this account. Redeploy to pick up the grants:"
  echo "  ./infra/cloudrun/deploy.sh"
else
  echo "Now point the service at it. In ${config} set:"
  echo
  echo "  RUNTIME_SA=${SA}"
  echo
  if [[ "$current" == *-compute@developer.gserviceaccount.com ]]; then
    echo "That replaces the Compute Engine default account, which normally holds"
    echo "Editor on the whole project. This script does not touch that account:"
    echo "Cloud Build and anything else in ${PROJECT_ID} may still rely on it."
    echo
  fi
  echo "Then redeploy, and check what the new identity can actually do:"
  echo "  ./infra/cloudrun/deploy.sh"
  echo "  ./infra/cloudrun/service-account.sh --audit"
fi
