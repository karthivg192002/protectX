# Architecture Decision Records

All are **Proposed** until review.

| ADR | Decision | Reason | Consequence / alternative |
|---|---|---|---|
| 001 | Use Angular 22 instead of 20 | Angular 20 LTS ended 28 Nov 2026; the prompt permits a compatible supported version | Check ng-zorro, Node and TypeScript compatibility first. Alternative: Angular 21, supported to mid-2027 |
| 002 | Modular monolith plus independent workers | Prompt; small operational surface | Boundaries need automated tests |
| 003 | .NET 10, EF Core, Dapper only for measured complex reads | Prompt | Dapper relies on RLS |
| 004 | Shared-schema tenancy with forced RLS | Cost and simplicity, two layers of defence | Dedicated database per enterprise tenant stays possible |
| 005 | Exclude CodeQL | Licence does not cover private customer code here | Revisit with a GitHub agreement or customer-run CodeQL with SARIF import |
| 006 | microVM or gVisor-class sandbox per scan | Scanners process hostile input | Higher cost than plain containers |
| 007 | Opengrep or Semgrep CE with own or permissive rules | Semgrep rule licence | Rule curation effort; alternative is a commercial licence |
| 008 | Transactional outbox and inbox | No lost or double-applied events | Extra tables and relay |
| 009 | Read-only agent, outbound mTLS only | Limits blast radius | Remediation is manual in MVP |
| 010 | Own thin RabbitMQ abstraction | Avoid unplanned licence dependency | Write retry and DLQ code |
| 011 | ASP.NET Core Identity plus OpenIddict, federate external OIDC | Keeps tenancy and audit in one system | We own credential security. Alternative: Keycloak or managed IdP (CL-07) |
| 012 | CI-signed manifest is the source of truth for production comparison; Sigstore-compatible signing, in-toto/SLSA provenance format | Agent cannot derive what was approved | Customers must add a CI step; transforms at deploy time must be declared |
| 013 | Relationship graph in PostgreSQL with recursive queries | Bounded depth; no new datastore | Revisit if traversal latency misses targets |
| 014 | Risk model is deterministic and versioned; no AI in scoring | Explainability | Weights need approval |
| 015 | UUIDv7 keys | Index locality | — |

## Proposed risk model (ADR-014, not approved)
Finding score 0–100 = `min(100, (0.5×CVSS×10 + 0.2×EPSS×100 + 0.3×exposure) × criticalityFactor × confidenceFactor)`; known exploitation sets a floor of 80 before the confidence factor; verified compensating controls reduce by a stated percentage. Missing inputs are listed, not treated as zero. Assets with no successful assessment have state `NotAssessed` and no score.
