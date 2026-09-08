# Kebab security audit — 7 September 2026

Assessment ran on 8 September UTC / 7 September America/Chicago.

## Conclusion

Six prioritized findings need remediation or an explicit security decision. The most serious application issue is that a valid privileged session remains privileged after logout and account demotion. Login requests also bypass Better Auth's rate limiter, and knowledge-base media is served without checking a user's access. No anonymous takeover of the production website was demonstrated.

| ID | Severity | Finding | Evidence level |
| --- | --- | --- | --- |
| F01 | High | Logout and role changes do not revoke session privileges | Reproduced against running Docker build and isolated API |
| F02 | High | Public login has no application throttle | Docker requests, API tests, source and vendor documentation |
| F03 | High if KB media is confidential | Media URLs bypass KB authentication and publication checks | Source and isolated API reproduction; existing Docker media samples returned 404 |
| F04 | Medium | HTTPS termination is not reflected in cookie security / HSTS | Missing HSTS on public website; insecure cookie reproduced in Docker with forwarded HTTPS |
| F05 | Medium, exposure-dependent | Better Auth 1.2.12 and other locked dependencies have published advisories | Current registry audit; critical scanner label is not a confirmed critical site exploit |
| F06 | High for reachable development networks | Local MongoDB is unauthenticated and published on all interfaces | Running Docker port map, database access, Compose source |

## Scope and method

- Public website: `https://kb.devchismo.com/`, anonymous GET requests and HTTP redirect check. No production credential guessing, account changes, content changes, exploitation load, or database mutation.
- Authenticated target supplied by Matt: `http://localhost:8080/`, using temporary accounts created specifically for this audit in the local MongoDB. Tested Reader, Reviewer, Admin and Root. Demoted a temporary Root and replayed its cookie; removed temporary users and their account/session records afterward. Local sign-in events/logs may remain.
- Source baseline: `b8fb029dec608b36f7c7cce3b594a5898b4855d4`. Reviewed routing/role gates, cookie authentication, sidecar authentication, article presentation, uploads/ZIP limits, media delivery, image transforms, storage adapters, frontend Markdown/assistant persistence, CI and deployment configuration.
- Read-only Google Cloud checks: Cloud Run identity/revision, direct project IAM bindings for the runtime account, bucket public-access settings/IAM and the runtime storage role. No secret values retrieved.
- Cloud Run revision observed: `kebab-00007-zzm`; image digest ends `ef0c7c2196a7d4b669a9121e8bdb0afa1a89bafe3339abb993ff1fdc4df059c3`. Full reference is in evidence. A source-to-image provenance match was not established.
- Dependency checks: all five app npm lockfiles, plus solution-wide transitive NuGet vulnerability listing. Limited tracked-file secret-pattern scan, without printing matching values.

## F01 — Session privileges survive logout and role demotion

**Impact:** A stolen cookie, or a cookie retained by a demoted/deleted user, remains usable for up to 12 hours plus one minute of clock skew. Demoting a Root therefore does not promptly remove control-panel access. This requires an already-issued cookie; it does not let an anonymous caller mint one.

**Evidence:** `libs/Kebab.Infrastructure.Auth/SessionTickets.cs:17` sets the 12-hour lifetime; lines 46–49 embed roles. `Read()` validates the signature/expiry and returns those embedded roles without consulting current account or session state. `apps/api/Transport/HumanEndpoints.cs:938` and `ControlEndpoints.cs:114` use this ticket directly. `apps/api/Transport/AuthEndpoints.cs:55` only deletes the browser cookie on logout.

Against Docker, a temporary Root could GET `/api/control/appearance` with HTTP 200 after its database role was changed to Reader. The identical cookie still returned 200 after POST `/api/auth/logout`. All four test roles retained KB access when their pre-logout cookies were replayed. The isolated test additionally verifies that the normal client is logged out while a second client replaying the saved cookie can still read an Admin API.

**Fix:** Use a revocable server-side session identifier, or require a session/account version check for signed tickets. Revoke on logout, deletion, password reset and privilege changes; use shared state across Cloud Run instances. Reducing lifetime alone does not restore immediate revocation.

**Acceptance test:** Old cookies must fail authenticated reads after logout/deletion; after demotion they must no longer authorize removed privileges, including when sent to another application instance.

## F02 — The public login path bypasses rate limiting

**Impact:** An internet caller can make repeated password guesses or consume password-hashing resources without an application-enforced limit. Strong production passwords reduce guessing success but do not bound this work. No production brute-force/load test was performed, and external edge limits were not proven absent.

**Evidence:** `apps/api/Transport/AuthEndpoints.cs:18` invokes the login service without a rate-limit policy; `apps/api/Program.cs` has no rate-limit middleware. `apps/sidecar-better-auth/src/bus.mjs:37` invokes `auth.api.signInEmail` directly. Better Auth explicitly documents that its server-side `auth.api` calls bypass the built-in limiter: [vendor rate-limit documentation](https://better-auth.com/docs/concepts/rate-limit).

Twelve consecutive failed logins for a nonexistent audit identity against Docker all returned 401, never 429. An isolated API test accepted 20 failed attempts followed by a successful login. The isolated test uses memory auth, while source/vendor analysis confirms why the Better Auth deployment also lacks this control.

**Fix:** Enforce bounded login attempts before submitting password checks to the sidecar. Combine normalized-account and trusted-client-address limits, progressive delays, concurrency bounds and monitoring. Counters must work across instances; do not rely solely on Better Auth HTTP settings or client-supplied forwarded IPs.

**Acceptance test:** Exceeding the configured threshold produces a controlled refusal and avoids another password hash; limits remain effective across two replicas and spoofed forwarding headers.

## F03 — Media delivery has no authentication or publication checks

**Impact:** Anyone who obtains an asset URL can retrieve its bytes, including draft or archived media, without signing in. Shared URLs remain usable after access is revoked. Severity assumes KB screenshots/videos contain information that should follow the authenticated article's access policy. If all such media is intentionally public, document that policy and classify this as an accepted design choice.

**Evidence:** `apps/api/AssetServing.cs:26` maps anonymous `/assets/{**key}` access. The handler checks path safety and storage existence, but not the user, article, revision or publication state; it assigns ordinary media `public, max-age=86400`. `libs/Kebab.Application/Ingest/IngestService.cs:226` writes media while composing a revision, before publication. A UUID in the URL makes blind guessing difficult but provides no revocation or authorization. Same-origin `<img>`/`<video>` requests can carry the session cookie, despite the comment at the top of AssetServing suggesting authentication cannot be used there.

The isolated API test stored synthetic media with no published article, verified that anonymous article access returned 401, and retrieved the media anonymously with HTTP 200 and public caching. Existing media sampled from the running Docker database returned 404, so this audit does **not** claim a successful disclosure of those media files or of production media.

**Fix:** Check the session and owning revision's visibility before serving protected media; use private caching consistent with access revocation. If some login-page branding must be public, give it an explicit narrow public policy. Short-lived signed URLs are an alternative when designed with a documented expiry/revocation window.

**Acceptance test:** Anonymous, unauthorized, archived and unreviewed revision access must be refused as appropriate, while permitted browser image/video/range requests continue working. Test cache behavior after logout and archival.

## F04 — Cookie security depends on an unprocessed backend scheme

**Impact:** The app can issue a session cookie without `Secure` when HTTPS terminates at a proxy. Such a cookie can be sent on an HTTP request before a redirect, exposing it to a network attacker where HSTS/preloading does not already protect the host.

**Evidence:** `apps/api/Transport/AuthEndpoints.cs:94` uses `Secure = Request.IsHttps`; `apps/api/SecurityHeaders.cs:57` similarly only emits HSTS for an HTTPS backend request. Program does not configure forwarded headers. The Cloud Run topology binds the API to HTTP (`infra/services.json`, API port environment).

The public homepage and sampled APIs did not send `Strict-Transport-Security`; plain HTTP redirected to HTTPS with 302. In Docker, a login sent with `X-Forwarded-Proto: https` issued `max-age=43200; path=/; samesite=lax; httponly`, with no `Secure`, and no HSTS. The same behavior was reproduced in the isolated host. Production Set-Cookie was **not** tested because no production test account was provided.

**Fix:** Require secure cookies in production and correctly process scheme headers only from trusted ingress proxies. Configure HSTS on the public HTTPS response after evaluating subdomain coverage. Preserve an explicit local-HTTP development exception if needed.

**Acceptance test:** A production-mode request arriving through the intended HTTPS proxy issues a Secure/HttpOnly/SameSite cookie and HSTS. Untrusted callers must not be able to control forwarded scheme/address interpretation.

## F05 — Vulnerable dependency versions need upgrading and reachability review

`apps/sidecar-better-auth/package.json:10` pins Better Auth **1.2.12**. npm reports one critical-severity vulnerable package and multiple advisories. Its proposed remediation was **1.7.3** at audit time; test migrations and behavior before deployment.

The most alarming critical finding, [unauthenticated API-key creation](https://github.com/advisories/GHSA-99h5-pjcv-gr6v), requires the API-key plugin, which this application does not enable. Other findings involve OAuth, OIDC, magic-link, email-OTP, organization or two-factor features absent from the inspected configuration. Only bearer and JWT plugins are enabled, and Cloud Run does not publish the auth sidecar's HTTP port. [The basePath denial-of-service advisory](https://github.com/advisories/GHSA-569q-mpph-wgww) also requires the affected HTTP surface. These constraints prevent calling the scanner's aggregate critical rating a demonstrated public-site critical vulnerability.

| Lockfile area | Scanner results | Interpretation |
| --- | --- | --- |
| Web | 0 | No registry-reported issues in this snapshot |
| Better Auth sidecar | 1 critical package | Old authentication dependency; feature-specific exposure assessment above |
| MongoDB sidecar | 0 | No registry-reported issues in this snapshot |
| GCS sidecar | 5 moderate package entries | One underlying uuid advisory propagated through dependency parents |
| E2E/capture tooling | 6 high package entries | Includes adm-zip memory allocation and sharp/libvips advisories; tooling rather than public API path |
| NuGet solution, transitive | 0 reported | Package listing succeeded; does not cover OS/.NET runtime image vulnerabilities |

GCS's [uuid advisory](https://github.com/advisories/GHSA-w5hq-g745-h8pq) concerns buffer-based UUID operations; an attacker-controlled path to those operations was not established. Capture tooling advisories include [adm-zip](https://github.com/advisories/GHSA-xcpc-8h2w-3j85) and [sharp](https://github.com/advisories/GHSA-f88m-g3jw-g9cj). Counts include dependency parents and are not counts of independently exploitable vulnerabilities.

**Fix:** Upgrade the auth dependency with login/session/role/migration tests, update capture and GCS chains, and add recurring lockfile/container scans with reachability triage. Do not apply a blanket force-upgrade without compatibility tests.

## F06 — Docker MongoDB accepts unauthenticated access beyond loopback

**Impact:** A machine that can reach the host's published port can access the local KB/auth database without the website's permissions, including changing roles. Host firewall/network reachability limits were not tested. This is a **local Docker deployment finding**, not evidence that the production MongoDB is internet-accessible.

**Evidence:** `infra/docker-compose.local.yml:23` publishes `27017:27017` without a loopback address or database authentication. `docker ps` showed IPv4 `0.0.0.0:27017` and IPv6 `[::]:27017`. The audit connected through localhost without credentials and created/removed temporary test identities. The website itself is likewise bound on all host interfaces at 8080.

**Fix:** Remove the database publication if host access is unnecessary, or bind it to `127.0.0.1:27017:27017`; use database authentication for any shared environment. Bind the local website to loopback if it is intended only for this machine. Development NATS Compose also publishes unauthenticated 4222/8222 on all interfaces and needs the same treatment when that stack is used.

**Acceptance test:** Local clients still work; a separate host cannot reach the database or development broker. Confirm both IPv4 and IPv6 behavior.

## Controls that held and remaining hardening

- Public `/api/kb/articles`, `/api/reviews`, `/api/admin/feedback` and `/api/control/appearance` returned 401 anonymously. `/api/me` returned `null`; `/api/auth/demo` returned `[]`.
- Fresh Docker sessions followed the tested read-role matrix: Reader could read published articles; Reviewer could also read reviews; Admin could access feedback but not Root control; Root could access control. Root's inability to review is explicit in the current domain role model, not a bypass.
- CSP, frame denial, nosniff, referrer policy, permissions policy and API no-store headers were present. Static homepage used no-cache. Invalid asset paths and SVG sandbox behavior passed existing tests.
- ZIP expansion/count limits, machine-token refusal, upload checks, record ownership, role gates and Markdown/URL handling have existing test coverage. No XSS or SQL/NoSQL injection exploit was confirmed in this audit; this is not an exhaustive proof of absence.
- Cloud Run uses `kebab-run@devchismo.iam.gserviceaccount.com`, with no direct project-level role binding found for that identity. Bucket public-access prevention is enforced and uniform access is enabled. Its custom storage role contains only `storage.objects.create` and `storage.objects.get`. Broader inherited/group/org access was not exhaustively evaluated. Bucket IAM also retains objectAdmin for an older Compute service account; review whether it is still necessary.
- Production image defaults in `infra/os/env` include known development secrets and demo seeds. The Cloud Run template replaces the secrets and disables seeds, but generic image deployments should fail closed unless configured explicitly. No known-secret token was tried against production.
- Assistant answers remain in per-user localStorage after logout (`assistant-store.service.ts:512`). They are hidden from the next user's app session, but persist on the browser's disk. Decide whether shared-workstation use requires deletion on logout or explicit persistence consent.
- Image decoding permits up to 80 million pixels and de-duplicates work only per derivative key. Consider a global decode concurrency budget under the 1 GiB container limit. No memory-exhaustion test was attempted.
- The limited secret-pattern scan found no matches. It covered common private-key/GitHub/Google/AWS token patterns in tracked text files, not arbitrary credentials, ignored files or Git history.

## Validation and deliverables

- **228 .NET checks passed:** 224 existing security-related/API checks plus 4 new audit observation tests; zero failed or skipped.
- **102 frontend checks passed**, including Markdown, return-path and agent-tool tests.
- Audit observation tests are preserved in `SecurityAuditReproductionTests.cs.txt` outside the normal suite. They deliberately pass when the insecure baseline is reproduced. They are not remediation tests. Copy to `tests/Kebab.Api.Tests/SecurityAuditReproductionTests.cs` and run `dotnet test tests/Kebab.Api.Tests/Kebab.Api.Tests.csproj --filter FullyQualifiedName~SecurityAuditReproductionTests` to repeat against the isolated memory-backed host; remove the copied file afterward. No external database or production credentials are required.
- Sanitized HTTP/Docker/IAM/dependency evidence is in `evidence/`. Credentials and cookie values are omitted. Full temporary test logs/TRX remain under `/tmp/kebab-security-audit/` on the audit machine.
- All temporary Docker users were removed, along with their account/session records. No production changes, source fixes, commits, pushes or OpenSpec edits were made. Independent staged static-asset changes appeared during the audit and were left untouched.

## Coverage limits and next work

Prioritize F01 and F02, decide media confidentiality and fix F03 accordingly, then address F04 and dependency updates. F06 can be resolved independently in the local Compose configuration.

This assessment does not certify the website as secure. It did not include authenticated production validation, a container/OS vulnerability scanner, exhaustive business-logic/concurrency tests, destructive availability tests, a complete cloud/network/IAM review, or a verified match between the audited source and the running production image. Repeat the targeted checks against the deployed fixes using dedicated accounts, and retain regression tests that assert the secure behavior.
