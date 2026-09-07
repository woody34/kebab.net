#!/usr/bin/env python3
"""Create kebab demo users in the Entra emulator admin API (idempotent)."""

from __future__ import annotations

import json
import os
import time
import urllib.error
import urllib.request

BASE = os.environ.get("ENTRA_URL", "http://127.0.0.1:8443").rstrip("/")
TENANT = os.environ.get(
    "TENANT_ID", "6f89cf12-978b-4d23-ac18-9ef0c127cf87"
)

USERS = [
    {
        "userPrincipalName": "rhea@kebab.local",
        "displayName": "Rhea",
        "givenName": "Rhea",
        "mail": "rhea@kebab.local",
        "password": "reader",
    },
    {
        "userPrincipalName": "rae@kebab.local",
        "displayName": "Rae",
        "givenName": "Rae",
        "mail": "rae@kebab.local",
        "password": "reviewer",
    },
    {
        "userPrincipalName": "ada@kebab.local",
        "displayName": "Ada",
        "givenName": "Ada",
        "mail": "ada@kebab.local",
        "password": "admin",
    },
    {
        "userPrincipalName": "root@kebab.local",
        "displayName": "Root",
        "givenName": "Root",
        "mail": "root@kebab.local",
        "password": "root",
    },
]


def call(method: str, path: str, body=None):
    data = None if body is None else json.dumps(body).encode()
    request = urllib.request.Request(BASE + path, data=data, method=method)
    if body is not None:
        request.add_header("Content-Type", "application/json")
    try:
        with urllib.request.urlopen(request, timeout=8) as response:
            raw = response.read()
            parsed = json.loads(raw.decode()) if raw else None
            return response.status, parsed
    except urllib.error.HTTPError as error:
        raw = error.read().decode(errors="replace")
        try:
            parsed = json.loads(raw) if raw else raw
        except json.JSONDecodeError:
            parsed = raw
        return error.code, parsed


def wait() -> None:
    paths = (
        "/health",
        "/admin/api/health",
        f"/{TENANT}/v2.0/.well-known/openid-configuration",
    )
    for _ in range(45):
        for path in paths:
            try:
                status, _ = call("GET", path)
                if status == 200:
                    return
            except Exception:
                pass
        time.sleep(2)
    raise SystemExit(f"Entra emulator at {BASE} did not become ready")


def create_user(user: dict) -> None:
    status, _ = call("POST", "/admin/api/users", user)
    if status in (200, 201, 409):
        print(f"user {user['userPrincipalName']}: {status}")
        return
    # Graph-shaped body, in case the admin surface expects passwordProfile.
    graph = {
        "accountEnabled": True,
        "displayName": user["displayName"],
        "mailNickname": user["userPrincipalName"].split("@", 1)[0],
        "userPrincipalName": user["userPrincipalName"],
        "mail": user["mail"],
        "passwordProfile": {
            "password": user["password"],
            "forceChangePasswordNextSignIn": False,
        },
    }
    status, detail = call("POST", "/v1.0/users", graph)
    print(f"user {user['userPrincipalName']}: {status} {detail}")


def main() -> None:
    wait()
    for user in USERS:
        create_user(user)


if __name__ == "__main__":
    main()
