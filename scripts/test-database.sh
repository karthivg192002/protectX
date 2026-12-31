#!/usr/bin/env bash
# Runs the database tests on a throwaway PostgreSQL 18.
# Arguments: suites to run, such as Access.Tests; all of them without arguments.
# PROTECTZ_TEST_CONFIGURATION=Release builds into bin/Release, for example while the API runs from bin/Debug.
# Browser.Tests needs `npm ci` and `npx playwright install chromium` in frontend.
# Default: starts a temporary local server from installed binaries (set PG_BIN if they are not found) and deletes it.
# With PROTECTZ_TEST_PGHOST, PROTECTZ_TEST_PGPORT and PGPASSWORD set, uses that server as user postgres instead.
# That must be a disposable server: the sm_* roles are created there and their passwords are changed.
# Messaging.Tests also needs a RabbitMQ 4 in PROTECTZ_TEST_RABBITMQ, such as amqp://guest:guest@127.0.0.1:5672. Without it
# the tests that need a broker are skipped, with a message. They use and delete queues, so use a disposable broker.
set -euo pipefail
cd "$(dirname "$0")/.."
work="$(mktemp -d)"; started=0
cleanup() {
  [ "$started" = 0 ] || "$PG_BIN/pg_ctl" -D "$data" -m immediate -w stop >/dev/null || true
  rm -rf "$work"
}
trap cleanup EXIT

if [ -z "${PROTECTZ_TEST_PGHOST:-}" ]; then
  if [ -z "${PG_BIN:-}" ]; then
    for dir in "/c/Program Files/PostgreSQL/18/bin" /usr/lib/postgresql/18/bin /opt/homebrew/opt/postgresql@18/bin; do
      if [ -x "$dir/initdb" ]; then PG_BIN="$dir"; fi
    done
  fi
  : "${PG_BIN:?PostgreSQL 18 binaries not found; set PG_BIN}"
  data="$work/data"; if command -v cygpath >/dev/null; then data="$(cygpath -m "$data")"; fi
  export PROTECTZ_TEST_PGHOST=127.0.0.1 PROTECTZ_TEST_PGPORT="${PROTECTZ_TEST_PGPORT:-54329}"
  PGPASSWORD="$(openssl rand -hex 24)"; export PGPASSWORD
  printf '%s\n' "$PGPASSWORD" > "$work/password"
  "$PG_BIN/initdb" -D "$data" -U postgres -A scram-sha-256 --pwfile="$work/password" -E UTF8 --no-locale --no-sync >/dev/null
  "$PG_BIN/pg_ctl" -D "$data" -w -l "$work/server.log" \
    -o "-p $PROTECTZ_TEST_PGPORT -c listen_addresses=127.0.0.1 -c unix_socket_directories= -c fsync=off" start >/dev/null \
    || { cat "$work/server.log"; exit 1; }
  started=1
  psql="$PG_BIN/psql"
else
  psql=psql
fi

export PROTECTZ_TEST_PGDATABASE="protect_z_test_$$"
for role in MIGRATOR APP AUTH OPS; do export "SM_${role}_PASSWORD=$(openssl rand -hex 24)"; done
sql() { "$psql" -X -q -v ON_ERROR_STOP=1 -h "$PROTECTZ_TEST_PGHOST" -p "$PROTECTZ_TEST_PGPORT" -U postgres "$@"; }
sql -d postgres -c "CREATE DATABASE $PROTECTZ_TEST_PGDATABASE"
sql -d "$PROTECTZ_TEST_PGDATABASE" -f deployment/database/bootstrap.sql
sql -d "$PROTECTZ_TEST_PGDATABASE" -f deployment/database/bootstrap.sql 2>/dev/null # Must be repeatable.
suites=("$@"); [ ${#suites[@]} -gt 0 ] || suites=(Database.Tests Identity.Tests Access.Tests Assets.Tests FileIntegrity.Tests Messaging.Tests Browser.Tests)
for suite in "${suites[@]}"; do
  dotnet build "tests/IntegrationTests/$suite" --nologo -v q -c "${PROTECTZ_TEST_CONFIGURATION:-Debug}"
  dotnet run --no-build -c "${PROTECTZ_TEST_CONFIGURATION:-Debug}" --project "tests/IntegrationTests/$suite"
done
