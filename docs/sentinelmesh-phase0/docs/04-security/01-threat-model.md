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

Mappings to OWASP ASVS, API Security Top 10 and NIST SSDF are in `02-security-controls.md`; a requirement-level ASVS checklist is a Phase 1 task.
