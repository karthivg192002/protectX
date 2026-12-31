# Testing Strategy

| Level | Tooling (proposed) | Scope |
|---|---|---|
| Unit | xUnit; Angular's supported runner | Rules, classification, risk, parsers |
| Architecture | NetArchTest or ArchUnitNET | Module boundaries |
| Integration, database, API | Testcontainers with real PostgreSQL, RabbitMQ, Redis | Repositories, RLS, contracts, authorization |
| Frontend | Component, service, form, routing, permission tests | |
| E2E | Playwright | Journeys and MVP scenario |
| Scanner | Vulnerable and clean fixtures, golden files, timeout, failure | |
| Agent | Windows and Linux VMs: create, modify, delete, permissions, overflow, disconnect, duplicate, approved and unapproved change | |
| Security | See 04-security/06 | |
| Performance | k6 against NFR thresholds; soak for agent | |

A test counts as passed only with a recorded run (CI link). Coverage target (proposed): 80 % line on domain and application code, plus 100 % of the permission matrix. Every FR has an AC and a test entry in the [traceability matrix](06-traceability-matrix.md).
