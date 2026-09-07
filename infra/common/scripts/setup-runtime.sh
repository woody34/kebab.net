#!/usr/bin/env bash
# Install systemd and the kebab runtime user. Used by both prod images.
set -euo pipefail

export DEBIAN_FRONTEND=noninteractive
apt-get update
# libfontconfig1: SkiaSharp's x64 native build links against it, and the API
# loads Skia to measure and resize every ingested screenshot. The aspnet base
# does not ship it, so without this line ingest fails on amd64 only.
apt-get install -y --no-install-recommends systemd systemd-sysv curl ca-certificates unzip tar libfontconfig1
rm -rf /var/lib/apt/lists/*

mkdir -p /etc/systemd/journald.conf.d /etc/systemd/system.conf.d
cat >/etc/systemd/journald.conf.d/console.conf <<'EOF'
[Journal]
ForwardToConsole=yes
MaxLevelConsole=info
EOF
cat >/etc/systemd/system.conf.d/console.conf <<'EOF'
[Manager]
LogTarget=console
DefaultStandardOutput=journal+console
DefaultStandardError=journal+console
DefaultFailureActionExitStatus=1
EOF

systemctl mask \
  systemd-udevd.service \
  systemd-udevd-kernel.socket \
  systemd-udevd-control.socket \
  systemd-ask-password-wall.path \
  systemd-ask-password-console.path \
  getty@.service \
  getty@tty1.service \
  console-getty.service \
  systemd-logind.service \
  systemd-firstboot.service \
  systemd-machine-id-commit.service \
  systemd-hwdb-update.service \
  systemd-networkd.service \
  systemd-networkd.socket \
  systemd-networkd-wait-online.service \
  systemd-resolved.service \
  systemd-sysctl.service \
  systemd-timedated.service \
  systemd-timesyncd.service \
  systemd-modules-load.service \
  iptables.service \
  ip6tables.service \
  nftables.service \
  ufw.service \
  firewalld.service \
  apt-daily.timer \
  apt-daily-upgrade.timer

id kebab >/dev/null 2>&1 || useradd --system --home /opt/kebab --shell /usr/sbin/nologin kebab
mkdir -p /opt/kebab /var/lib/kebab /etc/kebab /usr/local/lib/kebab
chown kebab:kebab /opt/kebab /var/lib/kebab
