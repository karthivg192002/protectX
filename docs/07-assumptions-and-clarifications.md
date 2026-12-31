# Assumptions, Conflicts, Risks and Clarifications

## Blocking Phase 1
| ID | Question | Recommendation |
|---|---|---|
| CL-01 | Angular 20 left LTS on 28 Nov 2026. Which version? | Angular 22 |
| CL-03 | Approve roles and permissions (matrix in spec 001): who may invite, authorize scans, approve baselines and actions? | As proposed |
| CL-07 | Own identity (ASP.NET Core Identity + OpenIddict) or external identity provider? | Own, with OIDC federation later |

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
| CL-14 | Move Phases 3–4 ahead of the broad scanners? | End of Phase 1 | Yes |
| CL-15 | MSSP cross-client view needed? | Phase 6 | Not in MVP |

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
