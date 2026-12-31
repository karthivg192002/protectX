#!/usr/bin/env bash
# Starts local services and waits until they are healthy. Passwords that are missing or empty in .env get random values.
set -euo pipefail
cd "$(dirname "$0")/../deployment/docker"
umask 077
touch .env
while IFS='=' read -r key _ || [ -n "$key" ]; do
  key="${key%$'\r'}"
  [[ "$key" =~ ^[A-Z_]+$ ]] || continue
  if ! grep -qE "^$key=[^[:space:]]" .env; then
    grep -vE "^$key=" .env > .env.new || true
    echo "$key=$(openssl rand -hex 24)" >> .env.new
    mv .env.new .env
  fi
done < .env.example
docker compose up -d --wait --wait-timeout 180
docker compose ps
