# Docker env for docker-compose-ms.yml (SQL Server, Azurite, Entra sidecars).
# moon run kebab:deps-start-ms copies this to .env.
# Alternate stacks: .env.compose, .env.compose.os
# The API only produces on NATS. Sidecars consume kebab.data.*, kebab.objects.*,
# kebab.auth.*. Do not set KEBAB_*_PLUGIN, KEBAB_REPOSITORY, or KEBAB_AUTH.
# KEBAB_INGEST_TOKEN / KEBAB_PUBLISH_TOKEN / KEBAB_REVIEWER_TOKEN are required
# for kebab:seed and kebab:docs-capture (ingest, approve, publish).
# Watch events: docker compose -f docker-compose-ms.yml logs -f nats-log
# Watch request-reply: docker compose -f docker-compose-ms.yml logs -f data-sidecar auth-sidecar

KEBAB_BUS=nats
KEBAB_NATS_URL=nats://127.0.0.1:4222
KEBAB_INGEST_TOKEN=dev-ingest-token
KEBAB_PUBLISH_TOKEN=dev-publish-token
KEBAB_REVIEWER_TOKEN=dev-reviewer
KEBAB_ENTRA_DEMO=[{"email":"rhea@kebab.local","password":"reader","name":"Rhea","roles":["Reader"]},{"email":"rae@kebab.local","password":"reviewer","name":"Rae","roles":["Reviewer"]},{"email":"ada@kebab.local","password":"admin","name":"Ada","roles":["Admin"]},{"email":"root@kebab.local","password":"root","name":"Root","roles":["Root"]}]
KEBAB_SESSION_SECRET=kebab-dev-session-secret-change-me!!
