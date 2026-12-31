# Phase 1 Security Review (P1-15)

Date: 28 Dec 2026. Scope: everything built in Phase 1: the API (`protectZ.api`, `.application`, `.domain`), the database migrations and `deployment/database/bootstrap.sql`, and the web application `frontend`. Not in scope: infrastructure that does not exist yet (gateway, CDN, hosting, Kubernetes).

## Method
- Two independent read-only code reviews: sign-in and sessions (Identity module, tokens, cookies, rate limits, start-up checks), and tenant isolation and authorization (organization session, RLS policies, grants, members, invitations, assets, audit log, idempotency, messaging).
- Own review of HTTP headers, proxy handling, logging, configuration and the web application (token storage, rendering, CSP).
- Automated checks: `npm audit` (0 findings), `dotnet list package --vulnerable --include-transitive` (none), a search for committed secrets (none). `scripts/security-scan.sh` (gitleaks, osv-scanner) needs Linux x64; the same tools were run in containers on 30 Dec 2026.
- Every finding below was confirmed in the code before it was recorded. Fixes were tested; the evidence is in the [tracker](../06-implementation/05-implementation-tracker.md).

## Findings fixed in P1-15

| ID | Severity | Finding | Fix |
|---|---|---|---|
| R1 | High | **Account takeover before verification.** A second registration of a pending address replaced the password and sent a new link to the address's owner. The owner, clicking the newest email, activated the account with the stranger's password; the stranger could then also enrol MFA. | `POST /auth/verify-email` now needs the password of the latest registration; a wrong password keeps the link usable. The owner cannot activate a stranger's registration, and registering again replaces it. Tested in `Identity.Tests` and the browser journeys. |
| R2 | Medium | **Client addresses behind a proxy.** Without forwarded headers, every request behind the gateway has the gateway's address, so the limit of 10 sign-in requests per minute and address would apply to all users together, and sessions would record the gateway. | `ForwardedHeaders:KnownProxies` / `KnownNetworks`. `X-Forwarded-For` is used only from a listed proxy and only one hop. Found while testing: with no proxy listed, ASP.NET Core believes the header from anyone, so the middleware now runs only when proxies are listed. Tested in `Web.Tests`. |
| R3 | Low | **Development settings accepted in production**: an `http` web address (tokens in email links), the mail pickup folder (live tokens on disk), SMTP without TLS, breached-password check off. | Outside Development the API refuses to start with any of these. Tested in `Identity.Tests`. |
| R4 | Low | **API responses had no CSP, framing or referrer rules, and no HSTS.** | Every response: `Content-Security-Policy: default-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'`, `Referrer-Policy: no-referrer`, `Cross-Origin-Resource-Policy: same-origin` (with the existing `nosniff` and `no-store`); HSTS outside Development. Tested in `Web.Tests`, also on error responses. |

## Fixed after the review

| ID | Severity | Finding | Fix |
|---|---|---|---|
| R5 | Medium | **Lockout could be abused.** The failure count never decayed: about 4 wrong passwords per hour kept any account locked, given only its email address. | Owner decision CL-20, 28 Dec 2026. Failures count in time windows: 5 in 15 minutes lock one client address out of the account for 15 minutes; 20 in an hour from all addresses lock the account for 15 minutes. Wrong MFA codes count the same way. Every new lock emails the owner a single-use link, valid 1 hour and at most one an hour, that ends all locks at once (`POST /auth/unlock`). Platform operators can also unlock. A stranger now locks out only their own address unless they use several, and then the owner unlocks with the link. Tested in `Identity.Tests` (13 checks) and a browser journey. Remaining: attempts from many addresses can still lock the account for 15 minutes at a time between unlock links. |

Fixed on 30 Dec 2026:

| ID | Severity | Finding | Fix |
|---|---|---|---|
| R6 | Medium | **Invitation email could be multiplied** through many organizations. | Limits per user over all organizations: 5 new organizations a day, 50 invitations an hour, counted under a lock. `Access.Tests`, also in parallel. |
| R7 | Low | Sessions from before MFA was turned on kept running. | Confirming MFA ends the user's other sessions. `Identity.Tests`. |
| R8 | Low | A failed sign-in took slightly longer for an existing account. | Every refused sign-in takes at least 600 ms (`Auth:RefusedSignInTime`). `Identity.Tests`. |
| R9 | Low | A member removed during their own request could finish it. | Requests that can change something hold a shared lock on the member's row; removal and role changes wait for them. `Access.Tests`. |
| R10 | Low | An invitation outlived the inviter's rights. | The inviter's rights are checked again on acceptance. Invitations from before 30 Dec 2026 have no inviter and work until they expire. `Access.Tests`. |
| R11 | Low | The `tenant_isolation` policies applied to every role. | `TO sm_app, sm_migrator` on every table (the migrator owns the functions that return counts and hashes). `Database.Tests`. |
| R12 | Low | Unused tags were never deleted, so tag searches grew. The audit log check reads the whole log. | A tag is deleted with its last use, and an organization can have 2,000. The check still reads the whole log; that is accepted, because it is limited per user and organization. `Assets.Tests`. |
| R13 | Info | Headers of the web application depended on hosting. | `deployment/docker/web.Dockerfile` serves it with CSP (framing, connections, forms), HSTS, `nosniff` and referrer rules; script rules with hashes stay in `index.html`. Checked in the running container on 30 Dec 2026. A CDN in front must pass the headers on. |

## Open findings

| ID | Severity | Finding | Proposal |
|---|---|---|---|
| R14 | Info | Whoever can publish to RabbitMQ can run message handlers inside any tenant, because the tenant comes from the message. | Broker credentials per service, TLS (P1-06 gap), no publishing rights for anything but the relay. |
| R15 | Info | By design and accepted for now: a flood of password-reset requests can drop requests from the bounded background queue; the breached-password check lets passwords through while the service is down (logged); the invitation token waits in `sessionStorage` until it is used, for at most 7 days. | Review again before launch. |
| R16 | Info | An Admin can demote or remove another Admin and grant Admin. | Confirm against spec 001; change only if the spec says otherwise. |

## Verified as correct
- **Tokens:** access tokens are HS256 with a key of at least 32 bytes, checked issuer, audience and lifetime, 10 minutes, and the session is checked against the database on every request, so a revoked session stops at once. Refresh, verification, reset, invitation and MFA challenge tokens are 32 random bytes, stored only as SHA-256 hashes and used once with one atomic update. Reuse of a refresh token ends the session.
- **Cookie and CSRF:** `__Secure-` cookie, HttpOnly, Secure, SameSite=Strict, path `/api/v1/auth`; refresh and logout need `X-CSRF-Protection: 1`; no CORS policy.
- **Passwords and MFA:** PBKDF2-SHA512 with 210,000 iterations, 12–128 characters, breached-password check with k-anonymity. TOTP secret encrypted, replay blocked, attempts serialised and counted; recovery codes hashed and single use. A reset ends all sessions.
- **No account discovery** in responses: one message for every login failure, a dummy hash for unknown accounts, 202 for registration and forgotten password, 5 emails per hour and address.
- **Tenant isolation:** `app.tenant_id` is set per transaction (`set_config(..., true)`); forced RLS with `USING` and `WITH CHECK` on every tenant table; composite foreign keys keep rows inside a tenant; IDs from other tenants give 404; no `SECURITY DEFINER` functions; roles without `BYPASSRLS`.
- **Authorization:** every endpoint needs a signed-in user unless marked anonymous, and every endpoint is tested against every role. Only an Owner can grant or remove Owner; the last Owner cannot be removed.
- **Audit log:** `sm_app` can only insert (not the hash columns) and read; the hash chain is computed by a trigger under a lock and tampering is detected.
- **Input and output:** unknown JSON fields refused, raw SQL always parameterised, `LIKE` patterns escaped, cursors carry only a position, page sizes 1–100, generic 500 answers, correlation IDs restricted to safe characters, no token or password in logs.
- **Web application:** access token only in memory, no `innerHTML` or sanitizer bypass, return addresses after sign-in limited to this site, every screen checked against WCAG 2.2 AA.

## Result
All findings that needed a change of the code are fixed (R1 to R13). Open: broker credentials for each service and TLS (R14) and the accepted points R15 and R16. The secret scan (gitleaks) and the dependency scan (osv-scanner) found nothing on 30 Dec 2026, and neither did the image scan (trivy, high and critical with a fix). The ASVS chapter checklist is in [08-asvs-checklist.md](08-asvs-checklist.md).

## Added after the review: platform operators (CL-21, 28 Dec 2026)
A platform-wide operator, separate from organization roles. Controls, each tested in `Access.Tests`:
- Granted and revoked only with `platform-operator grant|revoke <email>` and the migrator's database login. The API's login (`sm_auth`) can read `platform_operators` but not write it, so no request can make an operator.
- Every platform request checks the operator right in the database (revoking works at once) and needs a session that passed MFA.
- Operators see organizations with member and asset counts only. The counts come from the function `platform_organization_usage`, which `sm_ops` may call; `sm_ops` still cannot read tenant rows and `sm_app` cannot call the function.
- Actions (disable, enable, unlock, sign out everywhere) need a reason and are recorded, append-only, in `platform_audit_events`. Operators cannot change their own account, nor disable another operator. A disabled user is out at once.
- Residual risk: a stolen operator account with its second factor can disable users and see who uses the platform (T21).

## Added on 30 Dec 2026
- **Refused attempts:** when a member tries something their role does not permit, the audit log gets `access.refused`, once an hour for each member and permission.
- **Audit checkpoints (T09):** with `Audit:CheckpointDirectory` the last hash of every log is written to files each hour and compared the next time. Entries cut off at the end, or a chain written anew, are logged as critical with the event name `AuditLogTruncated`. Put the folder on storage that the database administrators cannot change.
- **Turning MFA off** needs the password, a code and a session that passed MFA. **Lost device and codes:** a platform operator can remove MFA with a reason; the user is told by email and signed out. The operator must check who is asking. There is still no second approval for operator actions.
- **File integrity (Phase 3)** has not had an independent review. That is required before customers install the agent.
