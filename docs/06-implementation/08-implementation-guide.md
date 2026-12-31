# Implementation Guide: the whole plan, in order

Companion to the [roadmap](01-development-roadmap.md), [tracker](05-implementation-tracker.md) and [open decisions](07-assumptions-and-clarifications.md). Task IDs for Phases 2–6 are an outline; each phase's specification refines them before coding.

No calendar dates: team size is not known (CL-11). Size: S small, M medium, L large (relative effort only).

## Part A. Set up your machine

Install: .NET 10 SDK, Node 22.22.3+ (or 24.15+), Docker with Compose, Git. On Windows use WSL2, because the scripts are bash.

```bash
git init && git add -A && git commit -m "SentinelMesh Phase 0 and Phase 1 start"
scripts/test.sh          # build and all current tests
scripts/dev-up.sh        # PostgreSQL, Redis, RabbitMQ, object storage, mail (not yet verified)
```
Push to GitHub to run CI. Protect `main`: require CI and one review.

## Part B. The loop for every feature

1. Write or update the spec: requirements, acceptance criteria, data, API, UI, security, tests.
2. Write the failing tests, including the abuse cases.
3. Database migration → domain → application → infrastructure → endpoint → screen.
4. Run `scripts/test.sh`; check the security gate for that area in `docs/04-security/`.
5. Update the tracker and traceability results with what actually ran.
6. Merge. Start the next feature only then.

## Part C. Phase 1, core platform

| Order | Task | Status | Size |
|---|---|---|---|
| 1 | P1-01 skeleton and boundaries | Done | S |
| 2 | P1-02 local services | Verify with Docker | S |
| 3 | P1-03 CI | Verify on GitHub | S |
| 4 | P1-04 persistence and tenancy | First tables done; the rest with their tasks | L |
| 5 | P1-05 API conventions | Done | S |
| 6 | P1-06 messaging | Done | M |
| 7 | P1-07, 08 identity, MFA, recovery | Done | L |
| 8 | P1-09, 10, 11 organizations, RBAC, audit | Done | L |
| 9 | P1-12 assets | Done | M |
| 10 | P1-13, 14 Angular | | L |
| 11 | P1-15 security review | | S |

### P1-04 persistence and tenancy (do this carefully)
1. EF Core, Npgsql and snake_case naming are in place, pinned in `backend/Directory.Packages.props` with lock files. Add `Microsoft.EntityFrameworkCore.Design`, `xunit` and `Testcontainers.PostgreSql`.
2. Add entities to `protectZ.domain/Modules/<Name>` and their configurations to `protectZ.application/Modules/<Name>/Persistence`; all tables go to the `public` schema through `ProtectZDbContext`. Add tenancy to `Common`. Run migrations from a separate job (an EF Core migration bundle), never at API start-up.
3. Create roles `sm_migrator`, `sm_app`, `sm_auth`, `sm_ops` with least grants.
4. Each tenant table: `organization_id`, composite keys, forced RLS (SQL pattern in [multi-tenancy](../03-database/04-multi-tenancy.md)).
5. Per request: open transaction, then `select set_config('app.tenant_id', @id, true)`.
6. Generate migrations:
```bash
dotnet tool restore
dotnet ef migrations add <Name> --context ProtectZDbContext \
  --project backend/src/protectZ.application --startup-project backend/src/protectZ.api
```
**Done when:** tenant B cannot read or write tenant A through the app or raw SQL; no context returns zero rows; a test fails if any tenant table lacks forced RLS.

### P1-05, 06 conventions and messaging
P1-05 is built: mark an action `[IdempotencyKey]` and do its work through `IOrganizationSession`, which stores key, route, request hash and result in `idempotency_keys` in the same transaction; OpenAPI at `/openapi/v1.json`, compared with `docs/05-api/openapi-v1.json` by Access.Tests.

P1-06 is built; how to send and receive is in the [event contracts](../05-api/03-event-contracts.md). Outbox row is written in the same transaction as the state change; a relay publishes with confirms; consumers record `inbox_messages`; delayed retries then dead-letter queue.
**Done when:** killing the relay or redelivering a message loses nothing and applies nothing twice.

### P1-07, 08 identity
Direct login with the ASP.NET Core password hasher and JWT components; OpenIddict is postponed (CL-17). Email tokens single-use; TOTP and recovery codes; refresh rotation with reuse detection; `auth_events`; lockout with backoff; identical responses for unknown accounts. Do not write your own cryptography.

### P1-09 to 11 organizations, RBAC, audit
P1-09 and P1-10 are built. New modules reach tenant data for a user through `IOrganizationSession`, which checks the permission; controllers contain no permission checks. Add each new endpoint to the list in `Access.Tests`, otherwise the test fails. P1-11 is built too: call `scope.Audit(...)` for every change and add the endpoint to the audit list in the same test. Details in [database design](../03-database/01-database-design.md).
**Done when:** a test walks every endpoint against every role.

### P1-12 assets
Built; the code in `Modules/Assets` is the example for the next modules. Canonicalise identifiers per type (spec 002), unique on tenant, type and key; `If-Match` for updates; history on every change.

### P1-13, 14 frontend
P1-13 is built in `frontend` (Angular 22, ng-zorro-antd, Tailwind 4): core (auth, guards, interceptors, tenant context), both layouts, sign-in, registration, MFA and reset screens, organization switcher and navigation by permission. Follow its patterns for P1-14:
- API types come from `docs/05-api/openapi-v1.json` (`npm run api:types`); `test.sh` fails if they are out of date.
- The access token stays in memory; never store it. Refreshes go through `AuthService.refresh`, which runs only once at a time, also across tabs.
- Organization endpoints get `X-Organization-Id` from `tenantInterceptor`; add new path prefixes there.
- Hide what a role cannot do with `*pzCan` or `NAVIGATION`; the API still decides.
- Add each new screen to the axe check in `e2e/journeys.spec.ts` (WCAG 2.2 AA, NFR-A11Y-001).
P1-14 added the screens for assets (list with filters in the address, register, detail with edit, archive and history), members and invitations, the audit log with its integrity check, and the dashboard. Each wraps its content in `pz-organization-state`, reloads when the organization changes, and pages lists with `CursorList`.

**Phase 1 exit:** a user registers, creates an organization, invites a member, registers assets; isolation and role tests pass.

## Part D. Phases 2 to 6

Master order is shown. **Order decided by the owner on 28 Dec 2026 (CL-14):** Phase 1 → 3 → Git connector → 4 → 2 → 5 → 6, to prove source-to-production early.

### Phase 2, scanning (specs 003, 004, 006)
| Task | How | Size |
|---|---|---|
| P2-01 Ownership and authorization | DNS TXT or HTTPS token; time-boxed scan authorization | M |
| P2-02 Orchestrator and sandbox | Adapter interface, job states, gVisor or microVM, limits | L |
| P2-03 Egress proxy | Resolve, block private and metadata ranges, pin IP, recheck redirects | M |
| P2-04 Findings | Normalize, fingerprint, evidence to object storage, coverage | L |
| P2-05 Domain checks | DNS, TLS, certificates, headers | M |
| P2-06 Git connector | GitHub App, short-lived tokens, separate fetch step | M |
| P2-07 Gitleaks, OSV, SAST | Pinned images; own or permissive rules | L |
| P2-08 ZAP baseline | Passive only | M |
| P2-09 Risk and coverage | Versioned model; Not assessed state | M |

Gate: SSRF and sandbox-escape tests pass **before** any real target is scanned.

### Phase 3, integrity (spec 005)
P3-01 agent identity (one-time token, CSR, mTLS certificate). P3-02 watcher and stable-read hashing. P3-03 encrypted offline queue, sequence numbers. P3-04 ingest and de-duplication. P3-05 reconciliation and heartbeat. P3-06 baselines with approval. P3-07 classification and timeline. P3-08 alerts. P3-09 Windows build and signed installers. Sizes: mostly M; P3-01 and P3-02 L.
Start with Linux. Gate: independent agent security review before a customer installs it.

### Phase 4, source-to-production (spec 007)
P4-01 CI step that builds a manifest (path, SHA-256) from the **final** artifact and signs it with the pipeline identity (M). P4-02 provenance verification (L). P4-03 environments, deployments, approvals (M). P4-04 compare manifest with agent hashes; declared mutable paths (M). P4-05 relationship graph and release history (M).
Gate: on a real pilot application, a clean release shows zero unexplained differences and a hand-edited file is flagged.

### Phase 5, intelligence (specs 008–011)
P5-01 incidents and timeline (M). P5-02 provider abstraction, read-only tools, redaction, budgets (L). P5-03 citation validator and injection test set (M). P5-04 malware with ClamAV and YARA, isolated (M). P5-05 server and database assessment (L). P5-06 scheduled monitoring (M).
Gate: the 25-step MVP scenario passes end to end; needs CL-05, CL-08.

### Phase 6, production (spec 012)
Cloud integrations, reports, billing, webhooks, infrastructure as code, monitoring and alerts, load tests against NFRs, restore drill, penetration test, licence and legal review, runbooks.

## Part E. What you need to provide, and when

| When | You provide |
|---|---|
| Now | NuGet access; a GitHub repository; a machine with Docker |
| Before Phase 2 | A domain you own and test apps; SAST rule decision (CL-06); GitHub App registration |
| Before Phase 3 | Linux and Windows test servers; code-signing method; retention (CL-10) |
| Before Phase 4 | A pilot application with a GitHub Actions pipeline |
| Before Phase 5 | LLM provider and data policy (CL-05) |
| Before beta | Cloud account and region (CL-02); terms, privacy notice, lawyer, penetration tester |

## Part F. Releases
Internal (Phases 1–3) → private beta (MVP scenario, pentest, restore drill) → general availability (Phase 6). See [release plan](04-release-plan.md).
