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
| Deleted tenant | 30-day recovery, then purge; backups age out within 35 days |

Conflict to resolve: immutable audit history versus erasure requests. Proposal: audit rows hold pseudonymous user IDs; erasing the user record removes the personal data without breaking the hash chain.
