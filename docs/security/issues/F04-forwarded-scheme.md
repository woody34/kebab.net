# F04 — Cookie security depends on an unprocessed backend scheme

**Severity:** Medium · **Status:** Done

## What is wrong

The session cookie sets `Secure = Request.IsHttps`, and HSTS is emitted only
when `Request.IsHttps`. Cloud Run terminates TLS at the front end and speaks
plain HTTP to the container, and the API configures no forwarded-headers
processing, so `Request.IsHttps` is false for every request that arrived over
HTTPS.

A login through a proxy issued a cookie with `httponly` and `samesite=lax` and
no `Secure`, and the response carried no HSTS. A cookie without `Secure` goes
out on a plain HTTP request, which is exactly the request an attacker on the
path wants.

## Fix

- Process `X-Forwarded-Proto` from the ingress, so the app knows the scheme the
  reader actually used.
- Only from trusted ingress. An untrusted caller must not be able to assert its
  own scheme or address, which matters here and again for F02's client-address
  limit.
- Require `Secure` in production regardless, so a misconfigured proxy fails
  closed rather than quietly downgrading.
- Keep plain HTTP working for local development.

## Acceptance test

- A production-mode request arriving with the ingress's forwarded scheme gets a
  `Secure`, `HttpOnly`, `SameSite` cookie and an HSTS header.
- The same headers from an untrusted source do not change the scheme the app
  believes, or the address it attributes the request to.
- Local HTTP development still issues a usable cookie.

## What was done

Transport security no longer asks the request what scheme it arrived on.
Outside Development the session cookie is `Secure` and the response carries
HSTS whatever the headers say, so a proxy that is misconfigured or missing
fails closed instead of quietly downgrading a session. A browser ignores HSTS
on a genuinely insecure response, so sending it always costs nothing.

Forwarded headers are read only where `KEBAB_TRUSTED_PROXIES` names a proxy:
addresses, CIDR ranges, or the word `ingress` for a platform whose front end is
the only route in and has no stable address. Cloud Run is the second case and
is configured that way in `infra/cloudrun/service.yaml`. With nothing
configured the middleware is not registered at all, so a forwarded header is
inert data. `ForwardLimit` is 1 and the loopback defaults are cleared, so a
sidecar sharing the container cannot pose as the ingress.

Four tests in `TransportSecurityTests.cs` assert the secure answer: a
production login over a plain backend hop gets a Secure cookie, a deployed
response carries HSTS, development still gets a usable non-Secure cookie, and
an untrusted caller's own `X-Forwarded-Proto` changes nothing. Flipping the
policy off fails the first two.

The audit's own reproduction for this still passes, and should: it runs in
Development, where a non-Secure cookie is right, because a `Secure` cookie on
a local `http://` origin is one the browser discards. The production path is
covered by `TransportSecurityTests` instead.
