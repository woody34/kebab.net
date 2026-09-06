# 00 — Establish a production baseline

**Size:** S · **Depends on:** nothing · **Blocks:** 14

## Why
Every performance number in the audit came from `ng serve`. Unminified JS
(~1.3 MB of estimated savings per page), unused JS (~1 MB), and the
`network-dependency-tree` finding are dev-server artifacts. Without a
production baseline we cannot tell whether the image work moved anything.

## Work
1. Build the SPA for production and serve it from `Kebab.Api` (`wwwroot` is
   already populated by the `CopyAngularSpa` MSBuild target).
2. Re-run the same Lighthouse sweep against the API origin, not `:4200`.
   Reuse the harness from the audit: `--preset=desktop`,
   `--only-categories=performance,accessibility,best-practices,seo`,
   cookie injected via `--extra-headers`.
3. Commit the runner script and the URL list so the sweep is repeatable.

## Suggested home for the script
`scripts/lighthouse-sweep.sh` plus `scripts/lighthouse-urls.tsv`.

## Acceptance
- One command runs all 8 routes against a production build.
- JSON + HTML reports land in a gitignored output directory.
- Baseline scores recorded in this file for comparison in task 14.

## Notes
Routes and the auth roles each one needs:

| Route | Role |
|---|---|
| `/login` | none |
| `/` | Admin |
| `/articles/access-the-knowledge-base` | Admin |
| `/reviews` | Admin |
| `/reviews/:articleId` | Admin |
| `/settings` | Admin |
| `/feedback` | Admin |
| `/control` | Root |

`Root` receives 403 from `GET /api/reviews`, so review pages must be audited
as Admin.
