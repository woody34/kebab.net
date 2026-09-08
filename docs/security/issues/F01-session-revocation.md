# F01 — Logout and role changes do not revoke session privileges

**Severity:** High · **Status:** Open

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
