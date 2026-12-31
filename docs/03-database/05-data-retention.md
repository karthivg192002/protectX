# Data Retention (proposed; approval needed, CL-10)

| Data | Proposed retention |
|---|---|
| Audit logs | 1 year online, 6 years archive |
| File change events | 13 months |
| Findings and history | Life of tenant |
| Evidence objects | 13 months, longer while linked to an open incident (legal hold) |
| Cloned source in workers | Deleted when the job ends |
| Scan execution events, application logs | 90 days |
| AI prompts and outputs | 90 days; usage counters 1 year |
| Sent messages (outbox) | 7 days; unsent ones stay. Deleted hourly |
| Inbox entries | 30 days. Deleted hourly |
| Links and MFA challenges | 7 days after they expired. Deleted hourly |
| Sessions with their refresh tokens | 90 days after they ended. Deleted hourly |
| Failed sign-in counters | 1 day. Deleted hourly |
| Processed agent batches | 7 days, already emptied. Deleted every minute |
| Security history of sign-ins, alerts | Not deleted yet: decide with CL-10 |
| Deleted tenant | 30-day recovery, then purge; backups age out within 35 days |

Conflict to resolve: immutable audit history versus erasure requests. Proposal: audit rows hold pseudonymous user IDs; erasing the user record removes the personal data without breaking the hash chain. P1-11 follows this proposal. Archiving old entries is not built; it must keep the last archived hash, otherwise the check reports the first remaining entry. The last hash of every log is noted hourly in files outside the database (`Audit:CheckpointDirectory`).
