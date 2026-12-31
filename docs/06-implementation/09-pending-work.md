# Pending Work (as of 30 Dec 2026)

What is still to be built. Evidence for finished work is in the [tracker](05-implementation-tracker.md), the full plan in the [implementation guide](08-implementation-guide.md). The skill `update-pending-work` keeps this file current after each task.

**Now:** Phase 1 is finished except for running CI on GitHub. Phase 3 (file integrity: server agent, baselines, alerts) is built and tested on Windows and Linux; before customers use it, it needs signed installers and an independent review. Your local `protect_z` database needs two new migrations (below).

**Next:** by your order (CL-14) the Git connector. It needs a GitHub App that you register (below). Then Phase 4.

| | Built | Total |
|---|---|---|
| Functional requirements | 23 | 72 |
| Modules | 5 | 20 |
| Database tables | 37 | 97 |

## Phase 1: open tasks

| Task | Status | What is missing |
|---|---|---|
| P1-03 CI | Written; every step that needs no GitHub was run locally | The first push, and what that run shows |

## Phase 1: gaps in finished tasks

| Task | Gap |
|---|---|
| P1-06 Messaging | Alerts on dead letters need monitoring; TLS to the broker, separate broker logins for each service (R14), several broker nodes and load not tested |
| P1-07 Sign-in | Email over TLS with a real mail server not tested (tested with a local mail catcher without TLS) |
| P1-11 Audit log | No archiving: needs the retention decision (CL-10) and object storage |
| P1-13, P1-14 web application | No manual screen reader check; no dark mode (removed because it was unreadable; needs the dark styles of the component library) |
| Platform operators | No second approval for operator actions (CL-23) |

## Phase 3: open tasks

| Task | Status | What is missing |
|---|---|---|
| P3-09 Installers | Linux tested in a container with systemd; Windows written, never run | Run `agent/install/install.ps1` on a Windows test server; signing needs a code signing certificate |
| Security review of the agent | Not started | Someone independent, before a customer installs it |
| Agent, small gaps | Known | Settings are not signed on their own (protected by HTTPS and the local list of folders); memory with 50,000 files is 146 MB, close to the limit of 150 MB; a load test with many agents |
| Retention | Not built | File changes and alerts are never deleted: decide with CL-10 (proposal: 13 months) |
| Two-person rule (BR-08) | Not built | Decision CL-23 |

## Later phases

Each phase needs its specification first.

| Phase | Status | Modules and functions | Open requirements |
|---|---|---|---|
| 2 Scanning | Git connector is next (CL-14), not started | Domain ownership checks, CSV import, scan engine, domain, TLS and header checks, website scan, GitHub connection, code, secret and dependency scans, findings, risk score | 13 of 13 |
| 3 File integrity | Built, see above | Server agent, directory monitoring, baselines, change classification, alerts | 0 of 9 |
| 4 Source to production | Not started | Build records from CI, deployments and approvals, comparison of production files with the release, relationship graph | 5 of 5 |
| 5 Intelligence | Not started | AI investigation, incidents, malware, server and database checks, scheduled scans | 21 of 21 |
| 6 Commercial | Not started | External sign-in, cloud checks, reports, billing, webhooks, other Git providers, signed agent updates | 10 of 10 |

## Waiting for the owner

- **Update your local database** (API stopped): `powershell -ExecutionPolicy Bypass -File scripts/db-migrate.ps1`. Two migrations wait: `Phase1Hardening` and `FileIntegrity`. The API does not work with the old tables.
- The project is now in your clone of the GitHub repository `protectX` (moved on 30 Dec 2026). Commit and push it; that also runs CI for the first time.
- For the Git connector: register a GitHub App and give its ID and key through user-secrets.
- Decide: signed requests instead of mTLS for agents (CL-22), second approver (CL-23), limits for each user (CL-24), retention (CL-10).
- A code signing certificate, and a Windows and a Linux test server for the agent.
- If emails should really be sent: an SMTP server, account and sender address (in user-secrets). Until then, emails are only written as files to `backend/src/protectZ.api/mail-pickup`.
- Ask IT to correct the clock of the domain time server `adcchennai.aravind.org`: it is about 80 seconds fast, so this computer is too, even after "Sync now". Until then the local API accepts authenticator codes up to 2 minutes off (`Auth:TotpClockSteps` = 4 in user-secrets, development only). Then set up two-step sign-in; platform pages need it.

## Completed since this list was started

| Date | Task |
|---|---|
| 30 Dec 2026 | Phase 3, P3-01 to P3-08: agent for Linux and Windows, enrolment, monitoring, offline queue, baselines, classification, alerts, and the screens Servers, File changes and Alerts |
| 30 Dec 2026 | New design of the web application, with a start page that shows the state of file integrity |
| 30 Dec 2026 | Review findings R6 to R13 fixed: limits for each user, sessions after MFA, sign-in timing, row locks, invitation rights, database policies, tags, web headers |
| 30 Dec 2026 | Turn MFA off; MFA reset by a platform operator for a lost device; cleaning up of old tokens and sessions; refused attempts in the audit log; last audit hash outside the database; audit check from the platform pages |
| 30 Dec 2026 | P1-02 local services run for the first time, images pinned by digest; `dev-up.sh` fills empty passwords; `bootstrap.sql` refuses empty ones |
| 30 Dec 2026 | Shared request counters with Redis; 10,000 assets tested; secret, dependency and image scans run; container images for API and web application; Firefox and WebKit (Safari) tested |
| 28 Dec 2026 | Lockout fix (R5): per account and address, unlock link by email; platform operators (CL-21); browser-test email flake found and fixed; your decisions CL-14, CL-20, CL-21 recorded |
| 28 Dec 2026 | Local `protect_z` database prepared, all 8 migrations applied; API and web application run against it |
| 28 Dec 2026 | P1-15 security review: record, threat model, ASVS checklist; 4 findings fixed (takeover before verification, proxy addresses, production settings, response headers) |
| 28 Dec 2026 | P1-14 web screens: assets, members and invitations, audit log, dashboard (FR-ASSET-006) |
| 28 Dec 2026 | P1-13 Angular base: sign-in, registration, MFA, reset, organization switcher, navigation by permission, browser tests |
| 28 Dec 2026 | P1-05 API conventions: `Idempotency-Key` on invitations, limits per user and organization, OpenAPI |
