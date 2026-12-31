# Security Controls

| Control | Implementation | ASVS area | API Top 10 2023 | SSDF |
|---|---|---|---|---|
| Authentication, MFA, sessions | Identity module | Authentication, session | API2 | — |
| Object and function authorization | Permission + resource checks, RLS | Authorization | API1, API3, API5 | — |
| Rate and resource limits | Gateway, per-tenant quotas | — | API4, API6 | — |
| SSRF and egress control | Egress proxy | Communication | API7 | — |
| Hardened configuration | IaC policy tests | Configuration | API8 | PO.5 |
| API inventory | OpenAPI checked in CI | — | API9 | — |
| Validate third-party data | Schema validation of scanner, Git, CI, LLM data | Validation | API10 | — |
| Encryption, secrets, key rotation | TLS, KMS, secrets manager | Cryptography, data protection | — | PS.1 |
| Secure file handling | Size and type limits, no execution, isolated storage | Files | — | — |
| Audit logging | Append-only, hash chain | Logging | — | — |
| Supply chain | SBOM, signing, pinned versions | — | — | PS.2, PS.3, PW.4 |
| Vulnerability management | Proposed SLAs: critical 7 days, high 30 | — | — | RV.1–RV.3 |
| Disclosure | security.txt and reporting channel before launch | — | — | RV.1 |
