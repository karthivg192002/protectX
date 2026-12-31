# Threat Model (STRIDE)

## Assets to protect
Customer source and credentials, finding data (a map of weaknesses), file inventories, agent identity, audit evidence, scan capability itself.

## Actors
External attacker, malicious tenant, compromised customer host, malicious repository or file, compromised dependency or scanner, insider.

| ID | STRIDE | Threat | Mitigation | Residual | Test |
|---|---|---|---|---|---|
| T01 | S | Account takeover | MFA, rate limits, rotation, reuse detection | Phishing of TOTP | FR-IAM-003/004 |
| T02 | E/I | Cross-tenant access (IDOR, missing filter) | Membership check, RLS, composite FKs | Defect in elevated jobs | Isolation suite |
| T03 | E | Malicious repository escapes scanner | Sandbox, no credentials, no network | Sandbox zero-day | Escape tests, pentest |
| T04 | I | SSRF / DNS rebinding from scans or webhooks | Egress proxy with IP pinning | Proxy defect | SSRF corpus |
| T05 | E | Platform used to attack third parties | Ownership proof, time-boxed authorization, rate limits, abuse monitoring | Owner of domain ≠ owner of hosting | Authorization tests |
| T06 | S | Agent impersonation | Per-device certificate, revocation, one-time token | Key theft by root | Impersonation test |
| T07 | T | Replay or forged events | Event ID, sequence, mTLS | Compromised host lies | Replay test |
| T08 | T | Malicious agent update | Signed, offline root, no downgrade | Signing key compromise | Update tests |
| T09 | T/R | Audit or evidence tampering | Append-only grants, hash chain, anchored digest in write-once storage | Platform administrator collusion | Tamper test |
| T10 | I | Secrets leak via logs, evidence or AI | Redaction at source, canaries | Unknown secret formats | Canary test |
| T11 | T/I | Prompt injection | Read-only scoped tools, validation, no active content | Misleading narrative | Injection corpus |
| T12 | D | Noisy tenant or event flood | Quotas, fair scheduling, backpressure | Volumetric attack | Load test |
| T13 | T | Compromised scanner or build dependency | Digest pinning, signatures, SBOM, egress limits | Compromise before pinning | CI policy |
| T14 | S | Forged CI provenance or Git webhook | Workload identity, signature, timestamp | Compromised customer CI produces validly signed malware | Contract tests |
| T15 | I | Stored XSS from scanner or file content | Encoding, CSP | Library defect | Security E2E |
| T16 | I | Theft of stored repository or database credentials | Secrets manager, short-lived tokens, per-job issuance | Secrets manager compromise | Access audit |
| T17 | T | Insider approves own malicious change | Two-person rule (BR-08), audit | Single-member workspaces | Workflow test |
| T18 | S | Stranger registers someone's address so that the owner activates the stranger's account | Verification needs the password of the latest registration | — | `Identity.Tests` |
| T19 | S/D | Forged `X-Forwarded-For` to dodge or exhaust limits per address | Forwarded headers only from listed proxies, one hop | Wrong proxy list in deployment | `Web.Tests` |
| T20 | D | Platform used to send email: invitations from many organizations; lockout of other people's accounts | Limits per address, recipient and organization; lockout per account and address in time windows, with an unlock link to the owner (CL-20) | No limit per user on invitations yet (review R6); many addresses can still pause an account for 15 minutes | `Identity.Tests`, browser journey |
| T21 | E/I | Platform operator account misused or stolen | Granted only from the command line with the migrator login; MFA on every request; checked in the database each time; reason required and every action recorded append-only; no access to tenant data, counts only; cannot change itself or disable another operator | Operator with stolen second factor can disable users; no second approval | `Access.Tests` |

Mappings to OWASP ASVS, API Security Top 10 and NIST SSDF are in `02-security-controls.md`; the ASVS chapter checklist for Phase 1 is in `08-asvs-checklist.md`.

## Phase 1 status (P1-15 review, 28 Dec 2026)
Built and tested: T01 (MFA, limits, rotation and reuse detection; lockout per account and address with unlock link, R5 fixed), T02 (membership check, forced RLS, composite foreign keys; every endpoint tested against every role and tenant), T09 (append-only grants and hash chain; the anchored digest is not built), T12 in part (limits per address, user and organization, counted per process), T15 in part (Angular escaping, script CSP; hosting headers open, review R13), T18, T19, T20 in part and T21 (platform operators, CL-21). Not built yet, with their phases: T03–T08, T10, T11, T13, T14, T16, T17. Findings and their state are in [07-phase1-security-review.md](07-phase1-security-review.md).

## Changes on 30 Dec 2026
T06 (agent impersonation): pinned device certificate, single-use token, revocation at the next request. T07 (replay or forged events): signature over time and body, later time than the last request, sequence numbers; a compromised host can still lie. T09: checkpoints outside the database. T12: counters shared over instances with Redis. T15: hosting headers. T20: limits per user. All tested; T17 (an insider approves their own change) is not covered, because rule BR-08 is not decided. T08 waits for Phase 6: the agent never updates itself.
