# Database Design

PostgreSQL (managed). Logical model: [data dictionary](06-data-dictionary.md), [ER diagrams](02-er-diagram.md).

## Conventions
- One database; one schema per module; a module's tables are written only by that module.
- UUIDv7 keys (time ordered). `timestamptz` in UTC. Enumerations as `text` with CHECK constraints.
- `jsonb` only for variable metadata, never for relations or filterable core fields.
- Large evidence, manifests and reports live in object storage; rows hold key and SHA-256.
- Cross-module references are by ID. FKs across schemas are kept for tenant-safety; modules still do not query each other's tables.

## Refinements to the master prompt's table list
- `roles` with null `organization_id` are system roles; `users` is global because one person may belong to several tenants.
- A personal workspace is an `organizations` row with `kind='personal'`.
- Sign-in events happen before a tenant is chosen, so they go to the global `auth_events` table (append-only); tenant actions go to `audit_logs`.
- Added: sessions, refresh tokens, MFA, invitations, asset history, scan authorizations, enrolment tokens, outbox, inbox, idempotency keys.
- `file_change_details`, `file_approvals` and `malware_scan_results` reference events by `event_ref` without an FK, because the partitioned parent's key includes the partition column. Integrity is enforced by the owning module and checked by a reconciliation job.

## Migrations and seed data
EF Core migrations, one DbContext per module, applied by a dedicated migrator job with a DDL role (never at API start-up). RLS policies, grants, partitions and triggers are explicit SQL inside migrations. Expand–migrate–contract for breaking changes; `Down` scripts where lossless, otherwise roll forward. Seed: permissions, system roles, plans (when decided). The `__EFMigrationsHistory` table per schema is the history record.

Executable migrations are **not** part of Phase 0; they are Phase 1 task P1-04. No .NET SDK or PostgreSQL was available to validate them.

## Backup and recovery
Continuous WAL archiving with point-in-time recovery, daily snapshots, encrypted copies in a second region within the chosen residency boundary. Object storage versioned. Quarterly restore drill against NFR-DR-001.
