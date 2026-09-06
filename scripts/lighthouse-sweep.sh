#!/usr/bin/env bash
#
# Runs Lighthouse over every route in the app and writes JSON + HTML reports.
#
# Most pages are behind a session cookie, and Lighthouse navigates with a clean
# profile, so the cookie is minted here and injected with --extra-headers rather
# than driven through the login form. /control needs Root; the review pages need
# Admin, because the API refuses /api/reviews to Root.
#
#   scripts/lighthouse-sweep.sh [base-url] [out-dir]
#
# Point it at a production build (the API's own origin) for numbers worth
# comparing: a dev server reports unminified bundles and no cache headers, which
# says nothing about what a reader would download.
set -euo pipefail

BASE="${1:-http://localhost:4200}"
OUT="${2:-lighthouse-reports}"
mkdir -p "$OUT"

cookie_for() {
  curl -sS -X POST "$BASE/api/auth/login" \
    -H 'content-type: application/json' \
    -d "{\"email\":\"$1\",\"password\":\"$2\"}" \
    -D - -o /dev/null \
    | sed -n 's/^[Ss]et-[Cc]ookie: \(kebab\.sid=[^;]*\).*/\1/p'
}

ADMIN="$(cookie_for ada@kebab.local admin)"
ROOT="$(cookie_for root@kebab.local root)"
[ -n "$ADMIN" ] && [ -n "$ROOT" ] || { echo "Could not sign in at $BASE" >&2; exit 1; }

ARTICLE="${KEBAB_LH_ARTICLE:-access-the-knowledge-base}"
REVIEW="${KEBAB_LH_REVIEW:-}"
if [ -z "$REVIEW" ]; then
  REVIEW="$(curl -sS "$BASE/api/reviews" -H "Cookie: $ADMIN" \
    | sed -n 's/.*"inReview":\[{"articleId":"\([^"]*\)".*/\1/p')"
fi

run() {
  local name="$1" path="$2" cookie="$3"
  echo "== $name"
  local headers='{}'
  [ -n "$cookie" ] && headers="{\"Cookie\":\"$cookie\"}"
  npx -y lighthouse "$BASE$path" \
    --preset=desktop \
    --only-categories=performance,accessibility,best-practices,seo \
    --output=json --output=html \
    --output-path="$OUT/$name.report" \
    --extra-headers="$headers" \
    --chrome-flags="--headless=new --no-sandbox --disable-gpu" \
    --quiet
}

run login          "/login"                  ""
run knowledge-base "/"                       "$ADMIN"
run article        "/articles/$ARTICLE"      "$ADMIN"
run reviews        "/reviews"                "$ADMIN"
run settings       "/settings"               "$ADMIN"
run feedback       "/feedback"               "$ADMIN"
run control        "/control"                "$ROOT"
[ -n "$REVIEW" ] && run review-detail "/reviews/$REVIEW" "$ADMIN"

# Lighthouse appends its own extension to --output-path.
for f in "$OUT"/*.report.report.*; do
  [ -e "$f" ] && mv "$f" "${f/.report.report./.}"
done

echo "Reports in $OUT"
