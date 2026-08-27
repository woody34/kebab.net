#!/usr/bin/env bash
# Install systemd and the kebab runtime user. Used by both prod images.
set -euo pipefail

export DEBIAN_FRONTEND=noninteractive
apt-get update
apt-get install -y --no-install-recommends systemd systemd-sysv curl ca-certificates unzip tar
rm -rf /var/lib/apt/lists/*

mkdir -p /etc/systemd/journald.conf.d
cat >/etc/systemd/journald.conf.d/console.conf <<'EOF'
[Journal]
ForwardToConsole=yes
MaxLevelConsole=info
EOF

systemctl mask \
  systemd-udevd.service \
  systemd-udevd-kernel.socket \
  systemd-udevd-control.socket \
  systemd-ask-password-wall.path \
  systemd-ask-password-console.path \
  getty@tty1.service \
  console-getty.service \
  systemd-logind.service \
  systemd-firstboot.service \
  systemd-machine-id-commit.service \
  systemd-hwdb-update.service \
  apt-daily.timer \
  apt-daily-upgrade.timer

id kebab >/dev/null 2>&1 || useradd --system --home /opt/kebab --shell /usr/sbin/nologin kebab
mkdir -p /opt/kebab /var/lib/kebab /etc/kebab /usr/local/lib/kebab
chown kebab:kebab /opt/kebab /var/lib/kebab
