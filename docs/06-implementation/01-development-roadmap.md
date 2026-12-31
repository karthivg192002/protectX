# Feature-wise Roadmap

Exit conditions are those in the master prompt. No dates are given: team size is unknown (CL-11).

| Phase | Features (spec) | Depends on | Exit |
|---|---|---|---|
| 0 | Specifications | — | Blocking decisions documented and approved |
| 1 | Foundation (001), assets (002) | CL-01, 03, 07 | Create organization, register assets, manage access |
| 2 | Domain (003), scan orchestration, DAST, SAST, SCA, risk (004, 006) | CL-06 | Authorized scan yields evidence-backed findings |
| 3 | Agent, baselines, changes, alerts (005) | Phase 1 | Change detected and compared to approved baseline |
| 4 | Git, CI provenance, deployments, comparison (007) | 2 (Git), 3 | Production matches or differs from approved artifact |
| 5 | Malware, infrastructure (009), database (010), monitoring, AI (008), incidents (011) | 2–4, CL-05 | Correlated, evidence-based investigation |
| 6 | Cloud, reports, advanced RBAC, billing, hardening, DR (012) | all | Release and security readiness reviews pass |

## Sequencing points
- The signature feature (source-to-production) completes only at Phase 4. **Recommendation:** after Phase 1, run the agent (Phase 3) and deployment verification (Phase 4) before the broad scanners of Phase 2, keeping only the Git connector early. This proves the differentiator sooner. Approved by the owner on 28 Dec 2026 (CL-14): Phase 3 comes next.
- Phase 3 baselines are approved manually; Phase 4 links them to deployments.
- The MVP needs slices of Phase 5 (AI, incidents) only.

Specifications 003–012 are written before their phase starts, not now, so they reflect what earlier phases teach.

## Phase 1 implementation tasks
| ID | Task | Requirements | Tests |
|---|---|---|---|
| P1-01 | Repository, solution, module skeletons as they gain code, SDK and package version verification | NFR-MAINT-001 | Architecture tests |
| P1-02 | Docker Compose (PostgreSQL, Redis, RabbitMQ, object storage, mail catcher); env templates | — | Smoke |
| P1-03 | CI: build, test, secret, dependency, image scan; pinned actions | NFR-SEC-002 | Pipeline |
| P1-04 | Persistence, tenant context, RLS, DB roles, migrations, seed | FR-ORG-004 | Isolation suite |
| P1-05 | API conventions: errors, correlation, pagination, idempotency, rate limits, OpenAPI | NFR-OBS-001 | Integration |
| P1-06 | Outbox, inbox, RabbitMQ retry and DLQ | (supports FR-MON-002) | Fault injection |
| P1-07 | Registration, email verification, login, sessions, refresh rotation | FR-IAM-001..003 | API, security |
| P1-08 | MFA, password reset and recovery | FR-IAM-004, 005 | Security |
| P1-09 | Workspaces, organizations, invitations | FR-ORG-001, 002, 005 | Integration |
| P1-10 | RBAC and permission matrix | FR-ORG-003 | Matrix test |
| P1-11 | Audit log and viewer | FR-AUD-001 | Tamper test |
| P1-12 | Asset inventory, tags, history, duplicates, archive | FR-ASSET-001, 004 | API, E2E |
| P1-13 | Angular shell, auth screens, tenant switch, permission-aware navigation | NFR-A11Y-001 | Component, E2E |
| P1-14 | Asset, member, audit and dashboard screens using real data | FR-ASSET-001, 006 | E2E |
| P1-15 | Security review, threat model update, tracker and docs | — | Review record |

Order: 01–03 → 04–06 → 07–11 → 12 → 13–14 (UI can follow each API) → 15.
