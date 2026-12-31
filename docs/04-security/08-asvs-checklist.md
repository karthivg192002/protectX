# ASVS Checklist (Phase 1)

Against OWASP ASVS 5.0, level 2, by chapter, for what Phase 1 built. Recorded in the P1-15 review (28 Dec 2026). The mapping of each ASVS requirement number is still to be done before launch; this list says per chapter what is in place, what is open and where it is tested. Finding IDs refer to the [review](07-phase1-security-review.md).

| Chapter | State | In place | Open | Evidence |
|---|---|---|---|---|
| V1 Encoding and sanitization | Met for Phase 1 | Angular escapes all output; no `innerHTML`; SQL parameterised; `LIKE` escaped | Scanner, file and AI content come in later phases | Code review; `Assets.Tests` search cases |
| V2 Validation and business logic | Mostly met | Unknown fields refused; lengths and formats validated; identifiers canonicalised; limits per address, user and organization | Abuse limits per user (R6), lockout abuse (R5) | `Web.Tests`, `Assets.Tests`, `Access.Tests` |
| V3 Web frontend security | Partly met | Script CSP from the build; token only in memory; safe return addresses; API responses refuse framing | Hosting headers (R13) | Browser journeys; `Web.Tests` |
| V4 API and web service | Met for Phase 1 | OpenAPI checked against a reviewed copy; content type JSON only; idempotency keys; Problem Details without internals | — | `Access.Tests` OpenAPI check, `Web.Tests` |
| V5 File handling | Not applicable yet | No uploads in Phase 1 | CSV import (Phase 2) | — |
| V6 Authentication | Mostly met | Password rules and breached check, PBKDF2, TOTP with recovery codes, no account discovery, verification needs the password (R1) | Lockout abuse (R5), timing (R8), external sign-in (Phase 6) | `Identity.Tests` |
| V7 Session management | Mostly met | Server-side sessions checked per request, rotation with reuse detection, absolute expiry, revocation, reset ends sessions | End other sessions when MFA starts (R7) | `Identity.Tests` |
| V8 Authorization | Mostly met | Deny by default; every endpoint against every role; RLS; MFA for privileged roles | Row locks during work (R9), invitation rights (R10), RLS per role (R11) | `Access.Tests`, `Database.Tests` |
| V9 Self-contained tokens | Met | Access token: one algorithm, checked issuer, audience, lifetime, key size; contents only user and session | — | `Identity.Tests` |
| V10 OAuth and OIDC | Not applicable yet | — | Phase 6 | — |
| V11 Cryptography | Met for Phase 1 | Secure random tokens, hashes only at rest, MFA secrets and waiting emails encrypted with Data Protection | Key storage in a KMS when deployed | Code review |
| V12 Secure communication | Partly met | TLS required for SMTP outside development; HSTS outside development | TLS to the broker (P1-06), TLS at the gateway (not built) | `Identity.Tests` start-up checks |
| V13 Configuration | Mostly met | Production refuses development settings (R3), secrets outside the repository, pinned package versions, no known vulnerable packages | Secret and dependency scan not run on this machine; images not pinned by digest (P1-02) | `Identity.Tests`; `npm audit`; `dotnet list package --vulnerable` |
| V14 Data protection | Partly met | `no-store` on every API response; tokens in URL fragments; personal names kept out of the audit log | Retention and erasure (later phases) | `Web.Tests` |
| V15 Secure coding and architecture | Met for Phase 1 | Module boundaries tested; tenant data only through the organization session | — | `Architecture.Tests`, `boundaries.sh` |
| V16 Security logging and error handling | Mostly met | Audit log with hash chain, sign-in events, correlation IDs, no secrets in logs, generic errors | Refused attempts not audited; last hash not stored elsewhere (T09) | `Access.Tests`, `Identity.Tests`, `Web.Tests` |
| V17 WebRTC | Not applicable | — | — | — |

Update 30 Dec 2026: the gaps R6 to R13 named above are closed; see the [review](07-phase1-security-review.md). The checklist has not been repeated for Phase 3.
