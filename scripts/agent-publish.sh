#!/usr/bin/env bash
# Builds the agent as one program for Linux and Windows (x64), with installers and SHA-256 sums, into dist/agent.
# The packages are not signed: that needs a code signing certificate (see the pending work list).
set -euo pipefail
cd "$(dirname "$0")/.."
out=dist/agent; rm -rf "$out"; mkdir -p "$out"
for runtime in linux-x64 win-x64; do
  dotnet publish agent/protectZ.agent -c Release -r "$runtime" --self-contained -p:PublishSingleFile=true -p:DebugType=none \
    -p:IncludeNativeLibrariesForSelfExtract=true --nologo -v q -o "$out/$runtime"
done
cp agent/install/protectz-agent.service agent/install/install.sh "$out/linux-x64/"
cp agent/install/install.ps1 "$out/win-x64/"
(cd "$out" && sha256sum linux-x64/* win-x64/* > SHA256SUMS)
echo "Built $out"
