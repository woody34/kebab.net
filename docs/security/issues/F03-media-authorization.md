# F03 — Media URLs bypass KB authentication and publication checks

**Severity:** High, if knowledge-base media is confidential · **Status:** Done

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

## What was done

Worked on the reading above: media follows its article. If that call is wrong,
this is the change to revisit, and `MediaAccess` is the one file to look at.

The route needs a session, from the cookie the way any same-origin image
request already sends it. Branding stays public, because the login page shows
it before anyone has signed in. Article media additionally needs the owning
revision to be one the caller may read: a published revision for anyone signed
in, anything else for people who can see the review. The key is
`slug/revisionId/file`, so the revision is resolvable from the URL.

A refusal is 404, not 401. Whether an object exists is itself something an
anonymous caller should not be able to measure, and the check runs before the
store is touched.

Caching is two questions rather than one. Mutable keys revalidate whoever may
read them, since a logo or a photo changes under a name that does not. Only
public branding may sit in a shared cache at all; anything a session was
needed for is `private`, so the bytes cannot outlive the access that earned
them.

Five tests. Anonymous article media is refused, branding still loads signed
out, a reader loads a published image, a reader is refused a draft that a
reviewer can see, and media with no owning article is refused to everyone.

Sixteen existing tests fetched media anonymously and passed, which is what the
finding was. They sign in now.
