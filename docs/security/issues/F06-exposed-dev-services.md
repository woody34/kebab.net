# F06 — Local MongoDB is unauthenticated and published on all interfaces

**Severity:** High for reachable development networks · **Status:** Done

## What is wrong

`infra/docker-compose.local.yml` publishes `27017:27017` with no bind address
and no database authentication, so Docker binds it on `0.0.0.0` and `[::]`.
`docker ps` confirmed both. Anyone who can route to the host reads and writes
the knowledge base and the auth database directly, including changing roles,
without the application's permissions in the way. The audit connected without
credentials and created and removed identities.

The application container publishes 8080 the same way. The development NATS
compose file publishes 4222 and 8222 the same way.

This is about the local stack. It is not evidence that production MongoDB is
reachable from the internet.

## Fix

Bind the published development ports to loopback so they stay usable from the
machine running them and unreachable from the network it is on. Do it for both
address families, since binding `127.0.0.1` alone leaves `[::1]` to Docker's
default behaviour.

## Acceptance test

- `mongosh`, Compass and the browser still reach the stack from the host.
- Another machine on the same network cannot reach the database, the broker or
  the site.
- Checked over IPv4 and IPv6.

## What was done

Every published port in all six Compose files now binds loopback on both
address families: `127.0.0.1:X:X` and `[::1]:X:X`. That covers MongoDB, SQL
Server, Azurite, the fake GCS, NATS, the Entra stub and the site itself, across
`docker-compose.local.yml`, `compose.nats.yml`, `docker-compose.os.yml`,
`docker-compose-ms.yml` and both `prod-*` backing stacks, which are local
harnesses despite the names.

All six files parse, and `docker compose config` reports `host_ip: 127.0.0.1`
and `host_ip: ::1` for the local stack's 8080 and 27017.

A container already running keeps the binding it started with. Recreate the
stack to pick this up.
