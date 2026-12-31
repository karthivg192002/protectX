#!/usr/bin/env bash
# Applies pending migrations. The database must have been prepared with deployment/database/bootstrap.sql.
# Example: ConnectionStrings__Database='Host=localhost;Database=protect_z;Username=sm_migrator;Password=...' scripts/db-migrate.sh
set -euo pipefail
cd "$(dirname "$0")/.."
: "${ConnectionStrings__Database:?set it to a connection string for sm_migrator}"
dotnet tool restore
dotnet ef database update --context ProtectZDbContext \
  --project backend/src/protectZ.application --startup-project backend/src/protectZ.api
