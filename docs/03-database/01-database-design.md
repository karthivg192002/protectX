# Database Design

PostgreSQL (managed). Logical model: [data dictionary](06-data-dictionary.md), [ER diagrams](02-er-diagram.md).

## Conventions
- One database, `protect_z`. Every table is in the `public` schema; other schemas are not used. A module's tables are written only by that module.
- Database, table, column, key and index names are snake_case (`sample_name`). `ProtectZDbContext` applies this and rejects a model with another schema or a table or column that is not snake_case.
- UUIDv7 keys (time ordered). `timestamptz` in UTC. Enumerations as `text` with CHECK constraints.
- `jsonb` only for variable metadata, never for relations or filterable core fields.
- Large evidence, manifests and reports live in object storage; rows hold key and SHA-256.
- Cross-module references are by ID. FKs across modules are kept for tenant-safety; modules still do not query each other's tables.

## Refinements to the master prompt's table list
- `roles` with null `organization_id` are system roles; `users` is global because one person may belong to several tenants.
- A personal workspace is an `organizations` row with `kind='personal'`.
- Sign-in events happen before a tenant is chosen, so they go to the global `auth_events` table (append-only); tenant actions go to `audit_logs`.
- Added: sessions, refresh tokens, MFA, invitations, asset history, scan authorizations, enrolment tokens, outbox, inbox, idempotency keys.
- `file_change_details`, `file_approvals` and `malware_scan_results` reference events by `event_ref` without an FK, because the partitioned parent's key includes the partition column. Integrity is enforced by the owning module and checked by a reconciliation job.

## Audit log
- `audit_logs` has one SHA-256 hash chain per organization. The trigger `audit_log_append` sets number, time and hashes; `audit_log_hash` calculates a row's hash.
- `sm_app` can read and add rows, but not change or delete them or choose the trigger's values.
- An entry is written in the same transaction as the change: `scope.Audit(...)` in an organization session, otherwise `actor.Entry(...)` as the last step.
- Entries hold IDs, never names, addresses or secrets. Names are looked up when reading.
- The check cannot notice that the newest entries were removed, or that someone with full database rights recalculated the whole chain. That needs the last hash stored outside the database (T09), which is not built.

## Migrations and seed data
EF Core migrations, one `ProtectZDbContext` for all modules, applied by a dedicated migrator job with a DDL role (never at API start-up). RLS policies, grants, partitions and triggers are explicit SQL inside migrations. Expand–migrate–contract for breaking changes; `Down` scripts where lossless, otherwise roll forward. Seed: permissions, system roles, plans (when decided). The `public.__ef_migrations_history` table is the history record.

Migrations are in `backend/src/protectZ.application/Migrations`; apply them with `scripts/db-migrate.sh` as `sm_migrator`. Seed rows for roles and permissions are generated from `AccessPolicy`; changing the policy without a new migration fails the architecture tests.

## Backup and recovery
Continuous WAL archiving with point-in-time recovery, daily snapshots, encrypted copies in a second region within the chosen residency boundary. Object storage versioned. Quarterly restore drill against NFR-DR-001.
