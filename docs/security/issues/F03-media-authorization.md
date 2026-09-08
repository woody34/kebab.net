# F03 — Media URLs bypass KB authentication and publication checks

**Severity:** High, if knowledge-base media is confidential · **Status:** Open

## What is wrong

`/assets/{**key}` is anonymous. It checks path safety and that the object
exists, and nothing else: not who is asking, not whether the owning revision
was ever published, not whether it was archived. Ingest writes media while a
revision is still being composed, so draft media is reachable the moment it is
stored. Ordinary media is sent `public, max-age=86400`, so a shared cache keeps
serving it after access is revoked.

The route's comment says authentication is impossible because `<img>` cannot
send a bearer header. That is true of the header and false of the cookie: a
same-origin image request carries `kebab.sid` like any other.

An unguessable key makes blind discovery hard. It is not authorization, and it
cannot be revoked.

## Decision this depends on

The product tells every reader "there is no public knowledge base; sign in".
Screenshots of a credentialing and compliance system carry the same
information as the articles that embed them, so this issue is worked on the
basis that **media follows its article's access policy**. Login-page branding
is the deliberate exception and stays public.

If that reading is wrong and all media is meant to be public, this becomes a
documented design decision instead of a fix.

## Fix

- Require a session for media, with a narrow public allowlist for branding
  used by the signed-out login page.
- Serve `private` cache directives for anything that is not public branding.
- Refuse media whose owning revision is not visible to the caller.

## Acceptance test

- Anonymous requests for article media are refused; branding still loads on the
  login page.
- A signed-in reader still loads images, videos and range requests in a normal
  page render.
- Media for an unpublished or archived revision is refused for a reader who
  may not see it.
- Responses are not stored by a shared cache.
