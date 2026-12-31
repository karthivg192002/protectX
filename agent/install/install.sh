#!/usr/bin/env bash
# Installs the agent on Linux with systemd. Run as root in the unpacked folder:
#   sudo ./install.sh https://protectz.example.com /var/www/html [more folders]
# The folders are the only ones that protectZ may ask to monitor. The token is asked for.
set -euo pipefail
[ "$(id -u)" = 0 ] || { echo "Run as root." >&2; exit 1; }
[ $# -ge 2 ] || { sed -n '2,4p' "$0" >&2; exit 1; }
cd "$(dirname "$0")"
server="$1"; shift
allow=(); for folder in "$@"; do [ -d "$folder" ] || { echo "No such folder: $folder" >&2; exit 1; }; allow+=(--allow "$folder"); done

id protectz-agent >/dev/null 2>&1 || useradd --system --home-dir /var/lib/protectz --shell /usr/sbin/nologin protectz-agent
systemctl stop protectz-agent 2>/dev/null || true
install -d -m 0755 /opt/protectz /etc/protectz
install -m 0755 protectZ.agent /opt/protectz/protectZ.agent
install -d -m 0700 -o protectz-agent -g protectz-agent /var/lib/protectz
# As root, so that the agent cannot change its own list of folders; its key and data belong to its account.
/opt/protectz/protectZ.agent enrol --server "$server" "${allow[@]}"
chmod 0644 /etc/protectz/agent.json
chown -R protectz-agent:protectz-agent /var/lib/protectz
install -m 0644 protectz-agent.service /etc/systemd/system/protectz-agent.service
systemctl daemon-reload
systemctl enable --now protectz-agent
systemctl --no-pager --lines=0 status protectz-agent
