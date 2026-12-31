# MVP Scope and Acceptance

MVP = every requirement marked `Y` in the functional requirements. It is a thin vertical slice through Phases 1–5, **not** Phases 1–5 in full.

## Proposed narrowing (needs approval, CL-04)
- Repository and CI: GitHub and GitHub Actions only.
- Agent: Linux x64 first, Windows x64 before MVP exit (master prompt requires both eventually).
- Analysis languages: C# and TypeScript/JavaScript first.
- DAST: passive baseline only.
- Remediation: the platform recommends, a person performs it, the platform verifies.

## Out of MVP
Malware engines, cloud/Kubernetes/database assessment, billing, OIDC federation, compliance reports, other Git providers, sandbox detonation.

Consequence: without malware analysis, the MVP can classify a change as *approved*, *unexpected* or (by explicit rules) *suspicious*, never *confirmed malicious*.

## End-to-end acceptance (all must pass in one run on one tenant)
| # | Step | Requirement |
|---|---|---|
| 1–2 | Register; create workspace | FR-IAM-001, FR-ORG-001 |
| 3–4 | Verify domain; register application | FR-ASSET-003, FR-ASSET-001 |
| 5–6 | Connect and scan repository | FR-SRC-001, FR-SRC-002 |
| 7–9 | Authorized web scan; findings; risk | FR-APP-001, FR-SCAN-003, FR-RISK-001 |
| 10–12 | Install, enrol and configure agent | FR-FILE-001, FR-FILE-002 |
| 13 | Baseline from approved deployment | FR-DEP-001, FR-DEP-002, FR-FILE-006 |
| 14–18 | Modify file; detect; compare; classify | FR-FILE-002, FR-FILE-007, FR-DEP-003 |
| 19 | Investigate deployment and history | FR-GRAPH-001 |
| 20 | Evidence-backed AI investigation | FR-AI-001, FR-AI-002 |
| 21–22 | Incident and alert | FR-INC-001, FR-NOTIF-001 |
| 23–25 | Review, approve, verify result | FR-INC-002 |
