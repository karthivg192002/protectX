# Security Testing
| Area | Method | When |
|---|---|---|
| Tenant isolation, authorization matrix | Automated integration | Every PR |
| SAST, secrets, dependencies, images | CI scanners | Every PR |
| Authentication bypass, IDOR | Automated negative tests, DAST on QA | Every PR / nightly |
| SSRF, rebinding, sandbox escape | Corpus and runtime tests | Phase 2 gate, then nightly |
| Agent impersonation, replay, update | Agent security suite | Phase 3 gate |
| Prompt injection, leakage | Evaluation corpus | Phase 5 gate |
| Audit tampering | Grant and hash-chain tests | Every PR |
| Independent penetration test | External firm | Before public launch |
