#!/usr/bin/env bash
# Builds the two images and fails on known high or critical vulnerabilities that have a fix. Needs Docker.
set -euo pipefail
export MSYS_NO_PATHCONV=1 # For Git Bash on Windows.
cd "$(dirname "$0")/.."
trivy=aquasec/trivy@sha256:6c905f47039ccead7e05e9c452b9a880e02d5a410d7eb6b70fa71fd9f7f54a36
for name in api web; do
  docker build -q -f "deployment/docker/$name.Dockerfile" -t "protectz-$name" .
done
for name in api web; do
  docker run --rm -v /var/run/docker.sock:/var/run/docker.sock -v protectz-trivy:/root/.cache/trivy "$trivy"     image --quiet --severity HIGH,CRITICAL --ignore-unfixed --exit-code 1 "protectz-$name"
done
