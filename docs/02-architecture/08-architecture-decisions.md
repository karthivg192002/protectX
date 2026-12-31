# Architecture Decision Records

All are **Proposed** until review, except 001 and 011, **Accepted** on 25 Dec 2026 (see CL-01, CL-07). ADR-001 verified by a build: Angular 22.3.4, TypeScript 6.0.3, ng-zorro 22.2.1, Tailwind 4.1.18 on Node 22.24.0.

| ADR | Decision | Reason | Consequence / alternative |
|---|---|---|---|
| 001 | Use Angular 22 instead of 20 | Angular 20 LTS ended 28 Nov 2026; the prompt permits a compatible supported version | Compatibility verified (above). Alternative: Angular 21, supported to mid-2027 |
| 002 | Modular monolith plus independent workers | Prompt; small operational surface | Boundaries need automated tests |
| 003 | .NET 10, EF Core, Dapper only for measured complex reads | Prompt | Dapper relies on RLS |
| 004 | Shared-schema tenancy with forced RLS | Cost and simplicity, two layers of defence | Dedicated database per enterprise tenant stays possible |
| 005 | Exclude CodeQL | Licence does not cover private customer code here | Revisit with a GitHub agreement or customer-run CodeQL with SARIF import |
| 006 | microVM or gVisor-class sandbox per scan | Scanners process hostile input | Higher cost than plain containers |
| 007 | Opengrep or Semgrep CE with own or permissive rules | Semgrep rule licence | Rule curation effort; alternative is a commercial licence |
| 008 | Transactional outbox and inbox | No lost or double-applied events | Extra tables and relay |
| 009 | Read-only agent, outbound connections only (mTLS replaced by ADR-017) | Limits blast radius | Remediation is manual in MVP |
| 010 | Own thin RabbitMQ abstraction | Avoid unplanned licence dependency | Write retry and DLQ code |
| 011 | ASP.NET Core Identity plus OpenIddict, federate external OIDC. OpenIddict is postponed (CL-17); login uses framework components directly | Keeps tenancy and audit in one system | We own credential security. Alternative: Keycloak or managed IdP (CL-07) |
| 012 | CI-signed manifest is the source of truth for production comparison; Sigstore-compatible signing, in-toto/SLSA provenance format | Agent cannot derive what was approved | Customers must add a CI step; transforms at deploy time must be declared |
| 013 | Relationship graph in PostgreSQL with recursive queries | Bounded depth; no new datastore | Revisit if traversal latency misses targets |
| 014 | Risk model is deterministic and versioned; no AI in scoring | Explainability | Weights need approval |
| 015 | UUIDv7 keys | Index locality | — |
| 016 | Three projects (`protectZ.api`, `.application`, `.domain`) with a folder per module; controllers; one DbContext; all tables in `public` | Owner's instruction, 25 Dec 2026 (**Accepted**) | Replaces a project set and a schema per module. Boundaries between modules are checked by tests, not the compiler; per-module database grants must be given per table |
| 017 | Agents sign every request with the key of a self-signed device certificate that is pinned at enrolment, instead of mutual TLS (**Proposed**, 30 Dec 2026; built this way) | Works behind any proxy or CDN; no certificate authority key to guard; revocation, replay and use by two computers are checked for each request in the database | HTTPS alone protects the answers, so the agent refuses `http`. mTLS can be added at the gateway with the same certificates |

## Proposed risk model (ADR-014, not approved)
Finding score 0–100 = `min(100, (0.5×CVSS×10 + 0.2×EPSS×100 + 0.3×exposure) × criticalityFactor × confidenceFactor)`; known exploitation sets a floor of 80 before the confidence factor; verified compensating controls reduce by a stated percentage. Missing inputs are listed, not treated as zero. Assets with no successful assessment have state `NotAssessed` and no score.
