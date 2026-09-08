# F02 — Public login has no application throttle

**Severity:** High · **Status:** Open

## What is wrong

`POST /api/auth/login` runs no rate limit, and the API registers no
rate-limiting middleware. The Better Auth sidecar calls `auth.api.signInEmail`
directly, and Better Auth documents that its built-in limiter covers its own
HTTP surface, not server-side `auth.api` calls. So neither layer bounds
attempts.

An anonymous caller can guess passwords, or simply make the server hash
passwords, as fast as it will answer. Twelve consecutive failures returned 401
and never 429; an isolated test took 20 failures then a success.

## Fix

Bound attempts before any password reaches the verifier, so a refusal costs a
lookup rather than a hash.

- Limit on the normalized account and on the client address, whichever trips
  first, since one attacker spraying many accounts and many attackers on one
  account are different shapes.
- Keep counters in shared state so two instances cannot each grant the budget.
- Refuse with 429 and `Retry-After`.
- Do not trust a client-supplied forwarded address; see F04 for where a
  trustworthy one comes from.

## Acceptance test

- Past the threshold the endpoint answers 429 and performs no password check.
- A correct password inside a lockout is still refused, so the limit cannot be
  probed for validity.
- The limit holds across two instances and cannot be reset by varying a
  spoofed forwarding header.
