# F05 — Locked dependencies have published advisories

**Severity:** Medium, exposure-dependent · **Status:** Partly done

## What is wrong

| Lockfile | Reported | Note |
| --- | --- | --- |
| Better Auth sidecar | 1 critical | Pinned 1.2.12; remediation was 1.7.3 at audit time |
| GCS sidecar | 5 moderate | One `uuid` advisory through dependency parents |
| Capture and end-to-end tooling | 6 high | `adm-zip`, `sharp`/libvips; tooling, not a request path |
| Web, MongoDB sidecar, NuGet | 0 | Clean in this snapshot |

The audit is careful that the critical label is not a demonstrated critical
exploit here. The unauthenticated API-key advisory needs the API-key plugin,
which is not enabled; the others need OAuth, OIDC, magic-link, email-OTP,
organization or two-factor surfaces this deployment does not turn on, and the
sidecar's HTTP port is not published on Cloud Run. Only bearer and JWT are on.

That bounds today's exposure. It does not make an authentication library five
minor versions behind a good place to stay.

## Fix

- Upgrade Better Auth and exercise login, session, roles and any storage
  migration before it goes anywhere near production.
- Update the GCS and capture chains.
- Add a recurring lockfile and container scan, with triage that asks whether a
  finding is reachable rather than counting advisories.

Do not force-upgrade the tree without running the tests; the sidecar is the
thing that holds the front door.

## Acceptance test

- Sign-in, session, and role behaviour unchanged on the upgraded version, shown
  by the existing suites plus the F01 and F02 regressions.
- The scanner no longer reports the critical entry for the auth sidecar.

## What was done

| Lockfile | Before | After |
| --- | --- | --- |
| Better Auth sidecar | 1 critical | 0 |
| GCS sidecar | 5 moderate | 0 |
| Capture and end-to-end tooling | 6 high | 6 high, no fix published |

Better Auth is on 1.7.3. It wants `better-sqlite3` 12, so that moved too, which
is a native module and the reason to check rather than assume: the sqlite path
is what the sidecar migrates and seeds demo users through. All ten of its
tests pass on the new version, including the migration and idempotent-reseed
one, and the native module loads.

The GCS sidecar is on `@google-cloud/storage` 8, which cleared four of the
five; the remaining `uuid` advisory came through `gaxios` and went with a
lockfile fix. Its three tests pass.

A weekly scan runs in `.github/workflows/dependency-audit.yml`, over all five
npm lockfiles and the NuGet tree including transitives. It reports rather than
gates, because the audit was clear that counting advisories is not counting
exploitable ones, and a deploy already in flight is the wrong thing to stop
over an advisory nobody has triaged yet.

## What is left

The six high advisories in the capture and end-to-end tooling have no fix
published: `@argo-video/cli`, `@huggingface/transformers`, `adm-zip`,
`kokoro-js`, `onnxruntime-node`, `sharp`. npm reports `fixAvailable: false`
for each. They are build and capture tooling rather than anything on a request
path, which is why they are worth watching rather than worth forcing. The
weekly scan will pick up a fix when one lands.

The upgrade has not been exercised against a real Better Auth deployment,
only against the sidecar's own suite. Sign-in, session and role behaviour
should be checked against the Docker stack before this goes to production,
which is the acceptance test above and is not something the unit tests can
stand in for.
