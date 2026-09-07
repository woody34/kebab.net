#!/usr/bin/env bash
# Create or update one kebab account in the deployed database.
#
#   infra/cloudrun/create-user.sh
#   infra/cloudrun/create-user.sh --email you@example.com --role Admin
#
# The connection string and the auth secret come out of Secret Manager, so
# neither is pasted, echoed, or left in shell history. Everything reaches the
# node process as environment variables and dies with it.
set -euo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
root="$(cd "${here}/../.." && pwd)"
config="${KEBAB_CLOUDRUN_CONFIG:-${here}/config.env}"
ROLES="Reader Reviewer Admin Root"

email=""
name=""
role=""
while [[ $# -gt 0 ]]; do
  case "$1" in
    --email) email="${2:?--email needs a value}"; shift 2 ;;
    --name)  name="${2:?--name needs a value}"; shift 2 ;;
    --role)  role="${2:?--role needs a value}"; shift 2 ;;
    -h|--help)
      echo "usage: $0 [--email you@example.com] [--name 'Your Name'] [--role Reader|Reviewer|Admin|Root]"
      exit 0 ;;
    *) echo "unknown option: $1" >&2; exit 2 ;;
  esac
done

# shellcheck source=/dev/null
source "${here}/lib.sh"
load_config "$config" || exit $?
: "${PROJECT_ID:?}"

gc() { gcloud --project "$PROJECT_ID" "$@"; }

read_secret() {
  local secret="$1" value
  value="$(gc secrets versions access latest --secret "$secret" 2>/dev/null)" || {
    echo "cannot read secret ${secret} in ${PROJECT_ID}" >&2
    return 1
  }
  [[ -n "$value" ]] || { echo "secret ${secret} is empty" >&2; return 1; }
  printf '%s' "$value"
}

echo "==> reading connection details from Secret Manager"
mongo_url="$(read_secret kebab-mongo-url)"
auth_secret="$(read_secret kebab-better-auth-secret)"

# Prompting lives here rather than in node: `read -rs` hides input correctly on
# a real terminal, which is fiddly and hang-prone to reproduce in readline.
[[ -t 0 ]] || { echo "this needs a terminal; pass --email and --role, and set KEBAB_USER_PASSWORD" >&2; exit 2; }

if [[ -z "$email" ]]; then
  read -r -p "email: " email
fi
[[ "$email" == *@* ]] || { echo "\"${email}\" is not an email address" >&2; exit 1; }

if [[ -z "$name" ]]; then
  read -r -p "name [${email%%@*}]: " name
  name="${name:-${email%%@*}}"
fi

if [[ -z "$role" ]]; then
  read -r -p "role (${ROLES// / / }) [Root]: " role
  role="${role:-Root}"
fi
grep -qw -- "$role" <<<"$ROLES" || { echo "role must be one of: ${ROLES}" >&2; exit 1; }

password="${KEBAB_USER_PASSWORD:-}"
if [[ -z "$password" ]]; then
  # `read -rs` twice re-enables the terminal echo between the two calls, and
  # anything already buffered -- a paste, or typing ahead -- is echoed in that
  # window. Turn echo off once, around both, and restore it even on Ctrl-C:
  # leaving a terminal with echo disabled is a nasty thing to hand someone.
  saved_stty="$(stty -g)"
  restore_stty() { stty "$saved_stty" 2>/dev/null || true; }
  trap 'restore_stty; echo; exit 130' INT TERM
  trap restore_stty EXIT
  stty -echo

  read -r -p "password (not echoed): " password; echo
  read -r -p "again: " again; echo

  restore_stty
  trap - INT TERM EXIT
  [[ "$password" == "$again" ]] || { echo "passwords do not match" >&2; exit 1; }
fi

# The auth sidecar's own dependencies, installed once and reused.
if [[ ! -d "${root}/apps/sidecar-better-auth/node_modules" ]]; then
  echo "==> installing the auth sidecar's dependencies"
  npm --prefix "${root}/apps/sidecar-better-auth" ci --omit=dev --silent
fi

# These must match what the Cloud Run service uses, or the account lands in a
# database the running service never reads.
auth_db="${KEBAB_AUTH_DATABASE:-kebab_auth}"
echo "==> writing to the deployed database (${auth_db})"

KEBAB_MONGO_URL="$mongo_url" \
KEBAB_AUTH_STORE=mongodb \
KEBAB_AUTH_DATABASE="$auth_db" \
BETTER_AUTH_SECRET="$auth_secret" \
KEBAB_USER_EMAIL="$email" \
KEBAB_USER_NAME="$name" \
KEBAB_USER_ROLE="$role" \
KEBAB_USER_PASSWORD="$password" \
  node "${here}/create-user.mjs"
