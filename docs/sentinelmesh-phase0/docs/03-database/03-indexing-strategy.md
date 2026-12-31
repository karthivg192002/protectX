# Indexing and Partitioning

- Tenant-first B-tree indexes: `(organization_id, <filter>, <sort>)`; keyset pagination on `(created_at, id)`.
- Every FK used in joins or deletes is indexed.
- Partial indexes for hot subsets: open findings, unpublished outbox, active agents, unused tokens.
- Index names, columns and uniqueness per table are in the data dictionary.

## Partitioning
Monthly range partitions for `file_change_events` (on `received_at`) and `audit_logs` (on `occurred_at`), created ahead by a scheduled job. Their unique keys include the partition column, as PostgreSQL requires. Therefore global event de-duplication uses `inbox_messages (consumer, message_id)`, not the partitioned unique index.

Other high-volume tables (`scan_execution_events`, `incident_events`) are partitioned only when measurements justify it (proposed trigger: over 50 million rows).
