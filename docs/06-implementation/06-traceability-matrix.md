# Requirement-to-Test Traceability Matrix

Chain: PRD → requirement → specification → task → test case → result. Task IDs exist for Phases 1 and 3 (specs 001, 002 and 005); rows marked later get tasks when their specification is written. Results are recorded only for tests that were actually run.

| PRD | Requirement | AC | Spec | Task | Test case | Test strategy | Result |
|---|---|---|---|---|---|---|---|
| PRD-001 | FR-IAM-001 | AC-001 | 001 | P1-07 | TC-IAM-001 | Integration, API, E2E | Passed locally 30 Dec 2026 (Identity.Tests) |
| PRD-001 | FR-IAM-002 | AC-002 | 001 | P1-07 | TC-IAM-002 | Integration, security | Passed locally 30 Dec 2026 (Identity.Tests) |
| PRD-001 | FR-IAM-003 | AC-003 | 001 | P1-07 | TC-IAM-003 | Integration, security | Passed locally 30 Dec 2026 (Identity.Tests) |
| PRD-001 | FR-IAM-004 | AC-004 | 001 | P1-08 | TC-IAM-004 | Unit, integration, E2E | Passed locally 30 Dec 2026 (Identity.Tests) |
| PRD-001 | FR-IAM-005 | AC-005 | 001 | P1-08 | TC-IAM-005 | API, security | Passed locally 30 Dec 2026 (Identity.Tests) |
| PRD-001 | FR-IAM-006 | AC-006 | 012 | later | TC-IAM-006 | Integration, security | Not run |
| PRD-001 | FR-ORG-001 | AC-007 | 001 | P1-09 | TC-ORG-001 | Integration, E2E | Passed locally 30 Dec 2026 (Access.Tests) |
| PRD-001 | FR-ORG-002 | AC-008 | 001 | P1-09 | TC-ORG-002 | Integration, API | Passed locally 30 Dec 2026 (Access.Tests) |
| PRD-001 | FR-ORG-003 | AC-009 | 001 | P1-10 | TC-ORG-003 | Authorization matrix test | Passed locally 30 Dec 2026 (Access.Tests) |
| PRD-001 | FR-ORG-004 | AC-010 | 001 | P1-04 | TC-ORG-004 | Tenant isolation suite | Passed locally 30 Dec 2026 (Database.Tests) |
| PRD-001 | FR-ORG-005 | AC-011 | 001 | P1-09 | TC-ORG-005 | API | Passed locally 30 Dec 2026 (Access.Tests) |
| PRD-001 | FR-ORG-006 | AC-012 | 012 | later | TC-ORG-006 | Integration | Not run |
| PRD-001 | FR-AUD-001 | AC-013 | 001 | P1-11 | TC-AUD-001 | Integration, security | Passed locally 30 Dec 2026 (Access.Tests) |
| PRD-002 | FR-ASSET-001 | AC-014 | 002 | P1-12,P1-14 | TC-ASSET-001 | API, component, E2E | Passed locally 30 Dec 2026 (Assets.Tests) |
| PRD-002 | FR-ASSET-002 | AC-015 | 002 | later | TC-ASSET-002 | Integration | Not run |
| PRD-002 | FR-ASSET-003 | AC-016 | 002 | later | TC-ASSET-003 | Integration, security | Not run |
| PRD-002 | FR-ASSET-004 | AC-017 | 002 | P1-12 | TC-ASSET-004 | Unit, integration | Passed locally 30 Dec 2026 (Assets.Tests) |
| PRD-002 | FR-ASSET-005 | AC-018 | 002 | later | TC-ASSET-005 | Integration, security | Not run |
| PRD-002 | FR-ASSET-006 | AC-019 | 002 | P1-14 | TC-ASSET-006 | Integration, component | Passed locally 30 Dec 2026 (Assets.Tests) |
| PRD-002 | FR-GRAPH-001 | AC-020 | 007 | later | TC-GRAPH-001 | Integration, E2E | Not run |
| PRD-003 | FR-SCAN-001 | AC-021 | 004 | later | TC-SCAN-001 | Integration | Not run |
| PRD-003 | FR-SCAN-002 | AC-022 | 004 | later | TC-SCAN-002 | Integration, fault injection | Not run |
| PRD-003 | FR-SCAN-003 | AC-023 | 004 | later | TC-SCAN-003 | Golden-file unit tests | Not run |
| PRD-003 | FR-SCAN-004 | AC-024 | 004 | later | TC-SCAN-004 | Unit, integration | Not run |
| PRD-003 | FR-DOM-001 | AC-025 | 003 | later | TC-DOM-001 | Scanner integration | Not run |
| PRD-003 | FR-DOM-002 | AC-026 | 003 | later | TC-DOM-002 | Integration | Not run |
| PRD-003 | FR-DOM-003 | AC-027 | 003 | later | TC-DOM-003 | Integration | Not run |
| PRD-003 | FR-APP-001 | AC-028 | 004 | later | TC-APP-001 | Scanner integration, traffic capture | Not run |
| PRD-003 | FR-APP-002 | AC-029 | 004 | later | TC-APP-002 | Security, integration | Not run |
| PRD-003 | FR-SRC-001 | AC-030 | 006 | later | TC-SRC-001 | Integration, secret-leak test | Not run |
| PRD-003 | FR-SRC-002 | AC-031 | 006 | later | TC-SRC-002 | Scanner integration | Not run |
| PRD-003 | FR-SRC-003 | AC-032 | 006 | later | TC-SRC-003 | Integration | Not run |
| PRD-003 | FR-SRC-004 | AC-033 | 006 | later | TC-SRC-004 | Contract tests | Not run |
| PRD-004 | FR-FILE-001 | AC-034 | 005 | P3-01 | TC-FILE-001 | Agent, security | Passed locally 30 Dec 2026 (FileIntegrity.Tests) |
| PRD-004 | FR-FILE-002 | AC-035 | 005 | P3-02 | TC-FILE-002 | Agent tests on Windows and Linux | Passed locally 30 Dec 2026 (FileIntegrity.Tests) |
| PRD-004 | FR-FILE-003 | AC-036 | 005 | P3-03 | TC-FILE-003 | Agent, fault injection | Passed locally 30 Dec 2026 (FileIntegrity.Tests) |
| PRD-004 | FR-FILE-004 | AC-037 | 005 | P3-05 | TC-FILE-004 | Agent | Passed locally 30 Dec 2026 (FileIntegrity.Tests) |
| PRD-004 | FR-FILE-005 | AC-038 | 005 | P3-05 | TC-FILE-005 | Integration | Passed locally 30 Dec 2026 (FileIntegrity.Tests) |
| PRD-004 | FR-FILE-006 | AC-039 | 005 | P3-06 | TC-FILE-006 | Unit, integration | Passed locally 30 Dec 2026 (FileIntegrity.Tests) |
| PRD-004 | FR-FILE-007 | AC-040 | 005 | P3-07 | TC-FILE-007 | Unit (decision table) | Passed locally 30 Dec 2026 (FileIntegrity.Tests) |
| PRD-004 | FR-FILE-008 | AC-041 | 005 | later | TC-FILE-008 | Agent security | Not run |
| PRD-004 | FR-MAL-001 | AC-042 | 005 | later | TC-MAL-001 | Scanner integration, security | Not run |
| PRD-004 | FR-MAL-002 | AC-043 | 005 | later | TC-MAL-002 | Corpus tests | Not run |
| PRD-004 | FR-MAL-003 | AC-044 | 005 | later | TC-MAL-003 | Integration | Not run |
| PRD-003 | FR-INF-001 | AC-045 | 009 | later | TC-INF-001 | Integration | Not run |
| PRD-003 | FR-INF-002 | AC-046 | 009 | later | TC-INF-002 | Integration, IAM policy test | Not run |
| PRD-003 | FR-INF-003 | AC-047 | 009 | later | TC-INF-003 | Integration | Not run |
| PRD-003 | FR-DB-001 | AC-048 | 010 | later | TC-DB-001 | Integration with query log check | Not run |
| PRD-005 | FR-DEP-001 | AC-049 | 007 | later | TC-DEP-001 | Contract, security | Not run |
| PRD-005 | FR-DEP-002 | AC-050 | 007 | later | TC-DEP-002 | API, integration | Not run |
| PRD-005 | FR-DEP-003 | AC-051 | 007 | later | TC-DEP-003 | Unit, E2E | Not run |
| PRD-005 | FR-DEP-004 | AC-052 | 007 | later | TC-DEP-004 | Integration | Not run |
| PRD-005 | FR-DEP-005 | AC-053 | 007 | later | TC-DEP-005 | Contract tests | Not run |
| PRD-005 | FR-DEP-006 | AC-054 | 007 | later | TC-DEP-006 | Integration | Not run |
| PRD-006 | FR-MON-001 | AC-055 | 005 | later | TC-MON-001 | Integration | Not run |
| PRD-006 | FR-MON-002 | AC-056 | 005 | P3-04 | TC-MON-002 | Fault injection | Passed locally 30 Dec 2026 (FileIntegrity.Tests,Messaging.Tests) |
| PRD-006 | FR-MON-003 | AC-057 | 005 | later | TC-MON-003 | Integration | Not run |
| PRD-006 | FR-MON-004 | AC-058 | 005 | later | TC-MON-004 | Contract, security | Not run |
| PRD-006 | FR-NOTIF-001 | AC-059 | 005 | P3-08 | TC-NOTIF-001 | Integration, E2E | Passed locally 30 Dec 2026 (FileIntegrity.Tests) |
| PRD-007 | FR-RISK-001 | AC-060 | 004 | later | TC-RISK-001 | Unit | Not run |
| PRD-007 | FR-RISK-002 | AC-061 | 004 | later | TC-RISK-002 | Unit, component | Not run |
| PRD-007 | FR-RISK-003 | AC-062 | 004 | later | TC-RISK-003 | Integration | Not run |
| PRD-008 | FR-AI-001 | AC-063 | 008 | later | TC-AI-001 | Authorization, prompt injection | Not run |
| PRD-008 | FR-AI-002 | AC-064 | 008 | later | TC-AI-002 | Unit, evaluation set | Not run |
| PRD-008 | FR-AI-003 | AC-065 | 008 | later | TC-AI-003 | Security, unit | Not run |
| PRD-008 | FR-AI-004 | AC-066 | 008 | later | TC-AI-004 | Evaluation set | Not run |
| PRD-008 | FR-INC-001 | AC-067 | 011 | later | TC-INC-001 | E2E | Not run |
| PRD-008 | FR-INC-002 | AC-068 | 011 | later | TC-INC-002 | Integration, E2E | Not run |
| PRD-008 | FR-INC-003 | AC-069 | 011 | later | TC-INC-003 | Snapshot test | Not run |
| PRD-009 | FR-CMP-001 | AC-070 | 012 | later | TC-CMP-001 | Snapshot tests | Not run |
| PRD-009 | FR-INT-001 | AC-071 | 012 | later | TC-INT-001 | Contract, security | Not run |
| PRD-009 | FR-BILL-001 | AC-072 | 012 | later | TC-BILL-001 | Integration | Not run |
| all | NFR-SEC-001 | AC-073 | cross-cutting | later | TC-SEC-001 | IaC policy test | Not run |
| all | NFR-SEC-002 | AC-074 | cross-cutting | P1-03 | TC-SEC-002 | CI, security | Not run |
| all | NFR-SEC-003 | AC-075 | cross-cutting | later | TC-SEC-003 | Security | Not run |
| all | NFR-ISO-001 | AC-076 | cross-cutting | later | TC-ISO-001 | Load | Not run |
| all | NFR-PERF-001 | AC-077 | cross-cutting | later | TC-PERF-001 | Performance | Not run |
| all | NFR-PERF-002 | AC-078 | cross-cutting | later | TC-PERF-002 | Performance | Not run |
| all | NFR-PERF-003 | AC-079 | cross-cutting | later | TC-PERF-003 | Agent performance | Not run |
| all | NFR-SCALE-001 | AC-080 | cross-cutting | later | TC-SCALE-001 | Performance | Not run |
| all | NFR-AVAIL-001 | AC-081 | cross-cutting | later | TC-AVAIL-001 | Operational review | Not run |
| all | NFR-DR-001 | AC-082 | cross-cutting | later | TC-DR-001 | Restore test | Not run |
| all | NFR-OBS-001 | AC-083 | cross-cutting | P1-05 | TC-OBS-001 | Integration | Not run |
| all | NFR-A11Y-001 | AC-084 | cross-cutting | P1-13 | TC-A11Y-001 | Automated and manual | Automated part passed locally 30 Dec 2026 (Browser.Tests); no manual screen reader check |
| all | NFR-MAINT-001 | AC-085 | cross-cutting | P1-01 | TC-MAINT-001 | Architecture tests | Passed locally 30 Dec 2026 (Architecture.Tests) |
