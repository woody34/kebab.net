# Security audit remediation

Issues opened from the 7 September 2026 audit in `../2026-09-07/audit.md`.
One file per finding. Each carries its own status; this table is the summary.

| Issue | Severity | Title | Status |
| --- | --- | --- | --- |
| [F01](F01-session-revocation.md) | High | Logout and role changes do not revoke session privileges | Done |
| [F02](F02-login-rate-limit.md) | High | Public login has no application throttle | Done |
| [F03](F03-media-authorization.md) | High | Media URLs bypass KB authentication and publication checks | Done |
| [F04](F04-forwarded-scheme.md) | Medium | HTTPS termination is not reflected in cookie security / HSTS | Done |
| [F05](F05-dependency-advisories.md) | Medium | Locked dependencies have published advisories | Partly done |
| [F06](F06-exposed-dev-services.md) | High | Local MongoDB is unauthenticated and published on all interfaces | Done |

## How these are worked

Each issue states the fix and the acceptance test the audit asked for. A fix
is not done until a regression test asserts the **secure** behaviour. The
audit's own reproduction tests in `../2026-09-07/SecurityAuditReproductionTests.cs.txt`
deliberately pass against the insecure baseline, so they are evidence of the
problem, not of the fix; expect them to start failing as these close.

Statuses: Open, In progress, Done, or Decision needed (blocked on a call only
the owner can make).

## Verification against the audit's own reproductions

Copying `../2026-09-07/SecurityAuditReproductionTests.cs.txt` in and running it
is the sharpest check available, because those tests pass when the insecure
baseline is reproduced. Three of the four now fail, which is the result to
want:

| Reproduction | Now |
| --- | --- |
| Logout cookie replay still authorizes admin | Fails, F01 fixed |
| Login has no throttle after twenty failures | Fails, F02 fixed |
| Anonymous access to unpublished media, public cache | Fails, F03 fixed |
| Forwarded HTTPS login cookie lacks Secure and HSTS | Still passes |

The fourth is not F04 surviving. That reproduction runs the host in
Development, where a non-Secure cookie is correct: a `Secure` cookie on a
local `http://` origin is one the browser throws away. The finding was about a
production deployment behind an ingress, and
`TransportSecurityTests.A_production_login_issues_a_secure_cookie_over_a_plain_backend_hop`
covers that, failing if the policy is switched off.

The copied file is removed again after running, as the audit asks.
