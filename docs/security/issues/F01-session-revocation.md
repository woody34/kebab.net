# F01 — Logout and role changes do not revoke session privileges

**Severity:** High · **Status:** Done

## What is wrong

`SessionTickets` mints a self-contained signed JWT carrying the roles held at
login, valid for 12 hours plus a minute of skew. Nothing consults live state
when it comes back, so `Read()` re-issues whatever privileges were embedded.
Logout only deletes the browser's copy of the cookie; a copy taken beforehand
keeps working. Demoting a Root in the database does not remove control-panel
access until the ticket expires on its own.

Reproduced against the Docker build and the isolated API: a demoted Root still
read `/api/control/appearance` with 200, and the same cookie still worked after
`POST /api/auth/logout`.

## Fix

A ticket must name a session rather than be one.

- Issue a random session id, store the session server-side in the record layer
  so every instance sees the same state, and carry only `sub` and `sid` in the
  cookie.
- Take roles from the stored session, not from the cookie, so rewriting or
  removing the record changes authority at once.
- Revoke on logout, and expose revoking every session a user has for deletion,
  password reset and role change.
- Keep the signature check: the cookie still has to be ours before its id is
  worth a lookup.

Shortening the lifetime is not a fix. It narrows the window and leaves the
hole.

## Acceptance test

- A cookie captured before logout fails an authenticated read afterwards.
- After demotion, a pre-existing cookie no longer authorizes the removed
  privilege.
- Both hold when the cookie is replayed against a second application instance,
  which means the revocation state cannot live in one process's memory.

## What was done

The cookie names a session; it is no longer one. The ticket carries a subject
and a random session id and nothing else: no roles, no name, no email. A test
decodes the payload and asserts they are absent, because roles in the ticket
are exactly what survived a demotion.

Two live things decide what the holder may do. `ISessionRegistry` says whether
the session still exists, so logout, deletion and `RevokeAllFor` end it on
every instance at once; it lives in the data store, with Mongo keeping
`sessions` under a TTL on expiry and an index on the person so revoking
everything they hold is one query. `IAccountDirectory` says what their roles
are today, so a demotion is seen rather than remembered. Expiry is enforced on
read as well as by the TTL, which sweeps on its own schedule.

Failing closed throughout: a registry that cannot answer refuses rather than
falling back to trusting the cookie, a sign-in that cannot register its
session refuses rather than issuing one that could never be taken back, and an
account that has gone revokes the session it was holding.

An auth backend with no account lookup leaves the roles recorded at sign-in
standing. Revocation still works there; only the demotion half is weaker. The
Better Auth sidecar answers it from the stored user, and memory auth answers
it from its account list.

Seven API tests and two Mongo tests. A cookie copied before logout stops
working after it, a demoted Root loses the control panel on its next request,
a deleted account ends its session, a validly signed ticket naming an
unopened session is refused, and an expired session is refused even with a
ticket still in date.

Sessions issued before this are refused: they name no session, and there is
nothing to check them against. Everyone signs in again once.
