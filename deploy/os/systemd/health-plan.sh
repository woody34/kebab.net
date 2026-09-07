# Generated from deploy/services.json by deploy/render-systemd.mjs. Do not edit.
KEBAB_STACK=os
KEBAB_UNITS=(kebab-nats.service kebab-data.service kebab-objects.service kebab-auth.service kebab-api.service)
KEBAB_PROBE_URLS=("http://127.0.0.1:8222/healthz" "http://127.0.0.1:3301/healthz" "http://127.0.0.1:3000/api/health")
KEBAB_HEALTH_POLL_SECONDS=${KEBAB_HEALTH_POLL_SECONDS:-2}
KEBAB_HEALTH_FAIL_LIMIT=${KEBAB_HEALTH_FAIL_LIMIT:-2}
KEBAB_HEALTH_STARTUP_TIMEOUT=${KEBAB_HEALTH_STARTUP_TIMEOUT:-180}
