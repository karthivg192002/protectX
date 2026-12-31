# Indexing and Partitioning

- Tenant-first B-tree indexes: `(organization_id, <filter>, <sort>)`; keyset pagination on `(created_at, id)`.
- Every FK used in joins or deletes is indexed.
- Partial indexes for hot subsets: open findings, unpublished outbox, active agents, unused tokens.
- Index names, columns and uniqueness per table are in the data dictionary.

## Partitioning
Monthly range partitions for `file_change_events` (on `received_at`), created ahead by a scheduled job. Its unique keys include the partition column, as PostgreSQL requires. Therefore global event de-duplication uses `inbox_messages (consumer, message_id)`, which is its primary key, not the partitioned unique index.

`audit_logs` is not partitioned (decided at P1-11, CL-18): its volume is low, and without partitions a unique index on `(organization_id, chain_seq)` protects the hash chain. Decide again when archiving is built.

Other high-volume tables (`scan_execution_events`, `incident_events`) are partitioned only when measurements justify it (proposed trigger: over 50 million rows).
