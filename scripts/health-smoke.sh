#!/usr/bin/env bash
# Starts the built API and checks the liveness endpoint.
set -euo pipefail
# Without a database: the outbox relay must not send emails that wait in a developer's own database.
export ConnectionStrings__Ops="Host=127.0.0.1;Port=1;Timeout=1" ConnectionStrings__RabbitMq=""
port="${HEALTH_PORT:-5089}" # Not 5080, where a developer's own API may be running and would answer instead.
cd "$(dirname "$0")/../backend/src/protectZ.api"
ASPNETCORE_ENVIRONMENT=Development ASPNETCORE_URLS="http://127.0.0.1:$port" dotnet bin/Debug/net10.0/protectZ.api.dll >/tmp/protectz-api.log 2>&1 &
pid=$!
trap 'kill $pid' EXIT
curl -sSf --retry 20 --retry-delay 1 --retry-connrefused "http://127.0.0.1:$port/health/live"
echo
