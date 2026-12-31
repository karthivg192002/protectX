# Assumptions, Conflicts, Risks and Clarifications

## Former Phase 1 blockers: decided
On 25 Dec 2026 the owner replied "start the task with order wise". This was taken as acceptance of the recommendations below. Say if any is wrong.

| ID | Question | Decision |
|---|---|---|
| CL-01 | Angular 20 left LTS on 28 Nov 2026. Which version? | Angular 22 |
| CL-03 | Approve roles and permissions (matrix in spec 001): who may invite, authorize scans, approve baselines and actions? | As proposed |
| CL-07 | Own identity (ASP.NET Core Identity + OpenIddict) or external identity provider? | Own, with OIDC federation later |
| CL-16 | Status values, which the documents did not define? | Users: pending, active, disabled. Members: active, suspended. Organizations: active, pending_deletion; kinds personal, organization |
| CL-17 | Direct login without OpenIddict for now (X-10)? | Yes. Add OpenIddict when a third-party client needs OAuth |
| CL-14 | Move Phases 3–4 ahead of the broad scanners? | Yes, decided by the owner on 28 Dec 2026: Phase 1 → 3 → Git connector → 4 → 2 → 5 → 6 |
| CL-20 | Lockout abuse (review finding R5): how should lockout work? | Decided by the owner on 28 Dec 2026: failures count in a time window per account and client address, so one address cannot lock the owner out elsewhere; a lock emails the owner a link that unlocks at once |
| CL-21 | A superadmin user? | Decided by the owner on 28 Dec 2026: a platform operator, separate from organization roles. Lists organizations and users, sees usage, unlocks, disables and enables accounts, ends sessions. Cannot read an organization's assets or findings. Needs MFA; every action is recorded |
| CL-18 | Partition `audit_logs` by month from the start? | No (confirmed 25 Dec 2026). Low volume, and a unique index then protects the chain. `created_at` replaces the separate `occurred_at` |
| CL-19 | Asset details the documents left open? | Confirmed 26 Dec 2026: classification is public, internal, confidential or restricted; repositories are identified by `host/owner/name`; archived assets can be restored; `asset_domains` and `asset_servers` wait for Phases 2 and 3 |

## Needed later (not blocking Phase 1)
| ID | Question | Needed by | Recommendation or default |
|---|---|---|---|
| CL-02 | Cloud provider and data residency region(s)? Which privacy and incident-reporting laws apply to you and your customers? | QA environment | Decide during Phase 1 |
| CL-04 | Accept MVP narrowing (GitHub only, Linux first, C# and TS, passive DAST)? | Phase 2 | Accept |
| CL-05 | May customer metadata or code go to an external LLM? | Phase 5 | Metadata only, opt-in |
| CL-06 | SAST: own or permissive rules, or buy a Semgrep licence? | Phase 2 | Opengrep with curated rules |
| CL-08 | In MVP, does "remediation" mean a person fixes and the platform verifies? | Phase 5 | Yes |
| CL-09 | May the agent ever upload file contents? | Phase 3 | Off; opt-in per directory |
| CL-10 | Approve retention periods | Phase 3 | See 05-data-retention |
| CL-11 | Team size, budget, target date? | Planning | — |
| CL-12 | Approve proposed NFR thresholds | Phase 2 | As listed |
| CL-13 | Success metrics, pricing, plan limits? | Phase 6 | — |
| CL-15 | MSSP cross-client view needed? | Phase 6 | Not in MVP |
| CL-22 | Signed requests with a pinned certificate instead of mTLS for agents (ADR-017)? | Before customers install the agent | Accept; built this way |
| CL-23 | BR-08: should a second person approve a baseline, a file change or an operator action? | Before the beta | Yes for organizations with two or more people who may approve; not built |
| CL-24 | Limits of 5 new organizations a day and 50 invitations an hour for each user? | Before others register | Keep; they are settings |

## Assumptions
| ID | Assumption | If wrong |
|---|---|---|
| A-01 | New greenfield repository | Re-run analysis |
| A-02 | English UI only at first | Add i18n in Phase 1 |
| A-03 | Customers can add a CI step to publish a manifest | Source-to-production verification is not possible; only manual baselines |
| A-04 | Customers can install an agent on monitored hosts | No integrity coverage for PaaS or static hosting; needs another collector |
| A-05 | One region at launch | Tenancy needs a region attribute |

## Conflicts found
| ID | Conflict | Resolution proposed |
|---|---|---|
| X-01 | Angular 20 requested, now unsupported | ADR-001 |
| X-02 | CodeQL listed; licence does not fit | ADR-005 |
| X-03 | Semgrep listed; its maintained rules are barred from SaaS | ADR-007 |
| X-04 | MVP needs AI and incidents (Phase 5) and deployments (Phase 4) | MVP is a cross-phase slice |
| X-05 | Phase 3 baseline "from approved deployment" precedes deployment records | Manual baseline in Phase 3 |
| X-06 | MVP steps 24–25 approve remediation, yet no autonomous remediation and agent is read-only | CL-08 |
| X-07 | Immutable audit and evidence versus data deletion | Pseudonymised audit; legal hold |
| X-08 | Stage 4 asks for executable migrations before implementation; Phase 0 instruction forbids implementation | Logical design now; migrations are P1-04 |
| X-09 | Dapper bypasses EF tenant filters | RLS with transaction-local context |
| X-10 | ADR-011 and the guide name OpenIddict with authorization code and PKCE; the API contract and data dictionary describe direct login with own `refresh_tokens` | Contract followed: ASP.NET Core password hasher and JWT components, no OpenIddict for now (accepted, CL-17) |

## Risks
| ID | Risk | Likelihood / impact | Mitigation |
|---|---|---|---|
| R-01 | Scope far exceeds a first release | High / High | Narrow MVP, phase gates |
| R-02 | Compromised host deceives the agent | Medium / High | State the limit; CI manifest as independent reference |
| R-03 | Deploy-time transforms cause false "unexpected" changes | High / High | Manifest from final artifact, declared mutable paths, pilot on real apps |
| R-04 | Sandbox escape or SSRF | Low / Critical | ADR-006, egress proxy, pentest |
| R-05 | Scanner or rule licence breach | Medium / High | Legal review before Phase 2 |
| R-06 | Scanner supply-chain compromise | Medium / Critical | Pin, verify, restrict |
| R-07 | Alert fatigue | High / Medium | Explainable classification, approvals, grouping |
| R-08 | LLM leakage or cost | Medium / High | Opt-in, redaction, budgets |
