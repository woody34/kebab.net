#!/usr/bin/env bash
# Download glibc nats-server + nats CLI. TARGETARCH is docker's amd64/arm64.
set -euo pipefail

arch="${TARGETARCH:-amd64}"
nats_server_ver="${NATS_SERVER_VERSION:-2.11.17}"
nats_cli_ver="${NATS_CLI_VERSION:-0.4.0}"

curl -fsSL "https://github.com/nats-io/nats-server/releases/download/v${nats_server_ver}/nats-server-v${nats_server_ver}-linux-${arch}.tar.gz" \
  | tar -xz -C /tmp
mv "/tmp/nats-server-v${nats_server_ver}-linux-${arch}/nats-server" /usr/local/bin/nats-server
rm -rf "/tmp/nats-server-v${nats_server_ver}-linux-${arch}"

curl -fsSL "https://github.com/nats-io/natscli/releases/download/v${nats_cli_ver}/nats-${nats_cli_ver}-linux-${arch}.zip" -o /tmp/nats.zip
unzip -q /tmp/nats.zip -d /tmp
mv "/tmp/nats-${nats_cli_ver}-linux-${arch}/nats" /usr/local/bin/nats
rm -rf /tmp/nats.zip "/tmp/nats-${nats_cli_ver}-linux-${arch}"
chmod 755 /usr/local/bin/nats-server /usr/local/bin/nats
