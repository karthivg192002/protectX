#!/usr/bin/env bash
# Secret and dependency scans with checksum-pinned tools (Linux x64).
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
bin="$root/.tools"; mkdir -p "$bin"; cd "$bin"
fetch() { # url, file, sha256
  [ -f "$2" ] || curl -sSfL -o "$2" "$1"
  echo "$3  $2" | sha256sum -c --quiet
}
fetch https://github.com/gitleaks/gitleaks/releases/download/v8.30.1/gitleaks_8.30.1_linux_x64.tar.gz gitleaks.tgz \
  551f6fc83ea457d62a0d98237cbad105af8d557003051f41f3e7ca7b3f2470eb
fetch https://github.com/google/osv-scanner/releases/download/v2.7.1/osv-scanner_linux_amd64 osv-scanner \
  fb7dab19a8bd9bbe5c3189f09d4b7ee1820c9553a23bac202648a56efd2f6ee8
tar xzf gitleaks.tgz gitleaks; chmod +x osv-scanner
cd "$root"
"$bin/gitleaks" dir . --no-banner --redact
"$bin/osv-scanner" scan source --recursive --allow-no-lockfiles .
