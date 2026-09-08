# F05 — Locked dependencies have published advisories

**Severity:** Medium, exposure-dependent · **Status:** Open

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
