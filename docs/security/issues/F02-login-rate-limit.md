# F02 — Public login has no application throttle

**Severity:** High · **Status:** Done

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

## What was done

`ILoginThrottle` counts failures against two subjects per attempt, the
normalized account and the client address, and the login endpoint asks it
before a password reaches the verifier. Over the limit answers 429 with
`Retry-After` and hashes nothing. A correct password inside a lockout is
refused the same way, so the limit cannot be used to tell which accounts
exist. A success clears the history, so someone who mistypes twice and then
gets it right starts clean.

The attempt that reaches the limit is still answered as the wrong password it
was; the next one is turned away. A refusal already standing is not pushed
out by further attempts, which would have let an attacker keep the owner
locked out indefinitely and buys nothing when the attempts are refused anyway.

Counters live in the data store, not in a process, so replicas decide against
the same numbers. Mongo keeps them in `loginAttempts` with a TTL that sweeps
on the later of the window and any refusal, incremented with
`findOneAndUpdate` so two instances failing the same account at once cannot
both read nine and both store ten. Thresholds travel with the call, from
`KEBAB_LOGIN_MAX_FAILURES`, `KEBAB_LOGIN_WINDOW_SECONDS` and
`KEBAB_LOGIN_REFUSAL_SECONDS`.

If the counter cannot answer, the request fails rather than proceeding: it is
the only thing between an anonymous caller and unbounded hashing.

Six API tests and three Mongo tests. Two hosts sharing one counter prove the
limit is not one budget per replica, and a rotated `X-Forwarded-For` buys
nothing because no proxy is trusted by default and the account subject catches
it regardless.
