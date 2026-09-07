# Kebab production image benchmark

Measured on Linux 6.12.94+ x86_64 (15.64 GiB RAM) at 2026-08-27T04:24:00Z.

Time-to-healthy is `docker compose up -d` (backends + kebab) until `GET /api/health` returns 200.
Image rebuild times are incremental (Angular and `dotnet publish` layers cached).
RSS is `docker stats` shortly after the API became healthy.

| stack | image | image size | rebuild | time to healthy | kebab RSS | stack RSS |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| Microsoft (Entra / Azure Storage / SQL) | kebab-prod-ms | 481.5 MiB | 12s | 16s | 138.2 MiB | 993.7 MiB |
| Open (Better Auth / GCS / Mongo) | kebab-prod-os | 640.5 MiB | 15s | 12s | 231.3 MiB | 417.8 MiB |

## What the numbers say

- **Image size:** the Microsoft image is ~159 MiB smaller. It ships three published .NET sidecars. The open image also copies a Node 22 runtime plus `tsx` for the Mongo/GCS sidecars.
- **Time to healthy:** the open stack wins (12s vs 16s). SQL Server's healthcheck is the Microsoft long pole; kebab itself is up a few seconds after the backends are ready.
- **Kebab RSS:** Microsoft is leaner inside the systemd container (138 MiB vs 231 MiB) because the sidecars are .NET, not Node + `tsx`.
- **Stack RSS:** the open stack is much smaller overall (418 MiB vs 994 MiB). SQL Server alone used 756 MiB; Mongo used 179 MiB.

## Fail-the-container

Stopping `kebab-data.service` after the watchdog was active made the container exit `1` in 5s. systemd then reached `exit.target`.
