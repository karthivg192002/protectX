#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
dotnet build backend/protectZ.slnx --nologo -v q
dotnet run --no-build --project tests/UnitTests/Organizations.Tests
dotnet run --no-build --project tests/UnitTests/AssetIdentifier.Tests
dotnet run --no-build --project tests/IntegrationTests/Web.Tests
dotnet run --no-build --project tests/ArchitectureTests/Architecture.Tests
# Web application: build, unit tests, types of the e2e tests, and API types generated from the reviewed OpenAPI document.
(cd frontend && npx ng build && npm test && npm run typecheck:e2e && npm --prefix tools/api-types run check)
bash scripts/test-database.sh
bash tests/ArchitectureTests/boundaries.sh
bash scripts/health-smoke.sh
