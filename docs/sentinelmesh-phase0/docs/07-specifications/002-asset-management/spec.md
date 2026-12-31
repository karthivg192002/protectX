# Spec 002: Asset Management
Status: Draft. Phase 1: FR-ASSET-001, 004, 006. Phase 2: FR-ASSET-002, 003. Later: FR-ASSET-005, FR-GRAPH-001.

## User stories
- I register what I own, mark its criticality, and find it quickly.
- I see how an asset changed and who changed it.
- I am stopped from creating the same asset twice.

## Types
domain, subdomain, ip_address, website, web_application, api, repository, server, cloud_resource, container, database, deployment_environment, monitored_directory.

## Canonical identifier (duplicate key, proposed)
Domain: lower-case punycode without trailing dot. IP: canonical form. Web: scheme, host, port, base path. Repository: provider plus external ID. Server: user-supplied host identifier until an agent binds.

## Rules
Criticality 1–5, default 3 (proposed). Archive, never hard delete, in normal use. Registering does **not** permit scanning.

## Database
assets, asset_domains, asset_servers, asset_tags, asset_tag_mappings, asset_history.

## API and UI
/assets endpoints in contracts; list with filters (type, criticality, status, tag), detail with history, create and edit form, archive confirmation built into the page.

## Security
Permission and tenant checks; identifiers validated and never fetched in Phase 1 (no SSRF surface yet).

## Test cases
TC-ASSET-001, 004, 006, plus: unicode look-alike domains, concurrent duplicate creation, stale If-Match, cross-tenant ID, Viewer write attempt.

## Tasks
P1-12, P1-14.
