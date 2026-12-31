# API Contracts

Phase 1 is specified in detail; later phases list resources and are refined in their specifications.

## Phase 1
| Method and path | Request | Response | Permission |
|---|---|---|---|
| POST /auth/register | email, password, displayName | 202 | anonymous |
| POST /auth/verify-email | token, password | 204 | anonymous |
| POST /auth/login | email, password | 200 tokens, or mfaRequired + challengeId | anonymous |
| POST /auth/mfa/verify | challengeId, code | 200 tokens | anonymous |
| POST /auth/mfa/enrol, /auth/mfa/confirm | password; code | 200 secret and URI; 200 recovery codes. Confirming ends the other sessions | self |
| POST /auth/mfa/disable | password, code (authenticator or recovery) | 204. Sessions stay but count as not verified. Not for platform operators | self, MFA session |
| POST /auth/refresh, /auth/logout | cookie | 200, 204 | session |
| GET /auth/me | — | id, email, displayName, mfaEnabled, mfaVerified (this session), platformOperator | self |
| POST /auth/password/forgot, /auth/password/reset | email; token, password | 202, 204 | anonymous |
| POST /auth/unlock | token | 204 | anonymous |
| GET, DELETE /auth/sessions[/{id}] | — | list, 204 | self |
| GET, POST /organizations | name, kind | list, 201 | authenticated |
| GET, PATCH /organizations/{id} | name, settings | 200 | org.read / org.manage |
| GET, PATCH, DELETE /members[/{id}] | roleIds | list, 200, 204 | member.read / member.manage |
| GET, POST /organizations/{id}/invitations | email, roleId | list of open invitations, 201 | member.manage |
| DELETE /organizations/{id}/invitations/{invitationId} | — | 204 | member.manage |
| POST /invitations/accept | token | 204 | authenticated |
| GET /roles | — | list with permissions | member.read |
| GET, POST /assets | type, name, identifier, criticality, classification, tags | list, 201 | asset.read / asset.write |
| GET, PATCH /assets/{id} | partial + If-Match | 200 | asset.read / asset.write |
| POST /assets/{id}/archive, /assets/{id}/restore | — | 204 | asset.write |
| GET /assets/{id}/history | — | list | asset.read |
| GET /assets/tags | search, limit (1–100, default 100) | tags on at least one asset, with asset counts, by name | asset.read |
| GET /audit-logs | action, actorId, targetId, from, to | list, newest first | audit.read |
| GET /audit-logs/verification | — | 200 result of the hash chain check | audit.read |
| GET /dashboard/summary | — | counts from real data | asset.read |
| GET /platform/organizations | search, limit, cursor | name, slug, kind, status, created, member and asset counts | platform operator, MFA session |
| GET /platform/users | search, status, limit, cursor | users with status, MFA, locks, last sign-in, operator flag | platform operator, MFA session |
| POST /platform/users/{id}/disable, /enable, /unlock, /end-sessions, /reset-mfa | reason (3–500 characters) | 204 | platform operator, MFA session |
| GET /platform/organizations/{id}/audit-verification | | whether the hash chain is intact, number of entries, last position and hash; no entries | platform operator, MFA session |
| GET /platform/activity | limit, cursor | operator actions with who, whom and why, newest first | platform operator, MFA session |

Sign-in details:
- Login and refresh return `{ accessToken, tokenType, expiresIn }`. The access token lasts 10 minutes and names only the user and session. The refresh token is set as the cookie `__Secure-protectz-refresh` (HttpOnly, Secure, SameSite=Strict).
- With MFA on, login returns `{ mfaRequired: true, challengeId }` and no tokens. The challenge lasts 5 minutes. `/auth/mfa/verify` takes an authenticator code or a recovery code.
- Enrolment changes nothing until it is confirmed. Confirming returns 10 recovery codes once and ends earlier ones. Replacing an authenticator needs a session that passed MFA; signing in with a recovery code counts.
- `/auth/password/forgot` always returns 202. The email links to `{PublicUrl}/reset-password#token=...`, valid once for 30 minutes. A reset ends all sessions and does not turn MFA off.
- `/auth/refresh` and `/auth/logout` need the header `X-CSRF-Protection: 1`. Do not refresh twice in parallel: a second use of a token ends the session.
- Lockout (CL-20): 5 wrong passwords or codes in 15 minutes lock that client address out of the account for 15 minutes; 20 in an hour from all addresses lock the account. A new lock emails `{PublicUrl}/unlock#token=...`, valid once for 1 hour, at most one an hour; `/auth/unlock` ends every lock of the account and does not sign in.
- Platform operators (CL-21) are granted from the command line only. Platform endpoints answer 403 `not_platform_operator` or `mfa_required`; actions answer 409 `cannot_change_self`, `target_is_operator`, `already_disabled` or `not_disabled`.
- Error codes: `invalid_credentials` (also while locked), `email_not_verified`, `invalid_refresh_token`, `csrf_header_missing`, `unauthenticated`, `invalid_challenge`, `invalid_code` (also while locked), `mfa_not_started`, `mfa_required`.
- The email links to `{PublicUrl}/verify-email#token=...`; the web application posts the token with the password the user enters, which must be the one of the latest registration (400 on `password` otherwise; the link stays usable). A new link comes from registering again; the latest registration replaces an unverified one, but cannot be activated by someone who does not know its password.
- Endpoints that take a password, code or token, or send email: 10 requests per minute and address together. 5 registration and 5 reset emails per hour and recipient.

Organization details:
- `/members`, `/roles`, `/assets` and `/audit-logs` need the header `X-Organization-Id`.
- An organization that does not exist, is being deleted or that you are not a member of always gives 404.
- The creator becomes Owner. Owner, Admin and Analyst have no permissions in a session without MFA: 403 `mfa_required`. This also applies to someone who has just created an organization, so the web application should lead them to set up MFA.
- `kind` is `personal` or `organization`; both work the same. `GET /organizations/{id}` also returns the caller's own `roles` and `permissions`.
- PATCH keeps fields that are left out. `settings` is a JSON object of at most 16 KB and is replaced as a whole. `roleIds` replaces all roles of the member. Changes apply to running sessions at once.
- The invitation email links to `{PublicUrl}/invitations/accept#token=...`. The link works once, for 7 days, and only for a user signed in with the invited address. Inviting the same address again replaces the earlier invitation. At most 50 per hour and organization.
- Error codes: `forbidden`, `mfa_required`, `owner_protected`, `last_owner`, `already_member`, `invitation_for_other_address`, `invitation_limit`. An unusable link gives 400 on `token`.

Audit log details:
- Actions: `organization.created`, `organization.updated`, `member.roles_changed`, `member.removed`, `invitation.created`, `invitation.cancelled`, `invitation.accepted`, `asset.registered`, `asset.updated`, `asset.archived`, `asset.restored`. Sign-in events are in `auth_events` and not in this list.
- An entry has `sequence`, `createdAt`, `action`, actor and target with ID and name, `data`, `correlationId` and `hash`. A name is null if the user was erased or the target is not a user. For changes to a member, the target is the user.
- `from` is included, `to` is not. Send times with a time zone, such as `2026-12-25T00:00:00Z`.
- Verification returns `valid`, `entries`, `firstInvalidSequence`, `lastSequence` and `lastHash`. It cannot notice that the newest entries were removed: note `lastSequence` and `lastHash` elsewhere to compare later. Limited like sign-in to 10 requests per minute and address together.

Asset details:
- Types and the accepted identifiers are in [spec 002](../07-specifications/002-asset-management/spec.md). The response gives the canonical form.
- List filters: `type`, `criticality`, `status`, `tag` and `search` (part of name or identifier), combined with "and". Without `status` the list includes archived assets.
- PATCH takes `name`, `criticality`, `classification` (null removes it) and `tags` (replaces all). It needs `If-Match` with the ETag of the asset, which is its `version` in quotes: `"3"`. Missing gives 428 `precondition_required`, outdated 412 `precondition_failed`.
- History entries have `action`, `actorId`, `actorName` and `changes`, with `from` and `to` for each field.
- Error codes: `duplicate_asset` (the text names the existing asset), `asset_archived`.
- The tag list includes tags of archived assets; `search` finds a part of the name, ignoring case.

Dashboard details (FR-ASSET-006):
- `GET /dashboard/summary` needs `X-Organization-Id`. Every figure is a count of stored rows of the organization; nothing is estimated, and an empty organization gets zeros and empty lists.
- It returns `generatedAt`, `active`, `archived`, and for active assets only: `byType` (every type), `byCriticality` (1 to 5), `byClassification` (every value, and `null` for not classified), each also with 0; `topTags` (10 most used, by count then name) and `recentChanges` (the 10 newest asset history entries with asset name and type and the actor's name).

Validation: email ≤254; password 12–128, breached-password check; names 1–200; identifier canonicalised per asset type; unknown fields rejected.

## File integrity (Phase 3, spec 005)
| Endpoint | Input | Output | Permission |
|---|---|---|---|
| POST /agents/enrollment-tokens | assetId (server) | token, shown once, 15 minutes | baseline.approve |
| GET /agents, /agents/{id} | limit, cursor | agents with status and directories | asset.read |
| POST /agents/{id}/revoke | | 204 | baseline.approve |
| POST /integrity/directories | agentId, path, exclude[], changing[] | directory | baseline.approve |
| PATCH /integrity/directories/{id} | exclude, changing, enabled | directory | baseline.approve |
| GET /integrity/directories/{id}/baselines | limit, cursor | baselines, newest first | asset.read |
| POST /integrity/directories/{id}/baselines | reason | the new baseline | baseline.approve |
| GET /integrity/overview | | servers, coverage, files, open changes, changes of the last 14 days (UTC) | asset.read |
| GET /integrity/changes | directoryId, classification, open, search, limit, cursor | changes, newest first | asset.read |
| POST /integrity/changes/{id}/approve, /confirm-malicious | reason | the change | baseline.approve |
| GET /notifications, /notifications/unread-count | unread, limit, cursor | own alerts | asset.read |
| POST /notifications/read | id, or nothing for all | number still unread | asset.read |
| GET, PUT /notifications/preferences | inApp, email | the same | asset.read |

Error codes: `directory_not_read`, `malicious_file_present`, `duplicate_directory`, `too_many_directories`, `agent_revoked`, `already_approved`, `already_confirmed`, `change_superseded`.

Limits per user: `organization_limit` (5 organizations a day, `Quotas:OrganizationsPerDay`) and `invitation_limit` (50 invitations an hour over all organizations, `Quotas:InvitationsPerHour`; an organization has the same limit of its own).

### Agents
Under `/api/agent/v1`: POST enrol, renew, heartbeat, events; GET settings. They are not in the OpenAPI document's sign-in scheme: each request has the headers `X-Agent-Organization`, `X-Agent-Id`, `X-Agent-Time` (milliseconds) and `X-Agent-Signature` (ECDSA P-256 with SHA-256, base64) over `METHOD\nPATH\nTIME\nHEX(SHA-256(body))`. Errors: `agent_refused` (stop, enrol again), `agent_clock` (sign again with the `Date` of the answer), `agent_request_repeated`, `invalid_enrollment_token`.

## Later phases
| Area | Endpoints |
|---|---|
| Verification and scans | POST /assets/{id}/verifications, /scan-authorizations, /scans (202), GET /scans/{id}, /findings, PATCH /findings/{id} |
| Repositories | /integrations, /repositories, /repositories/{id}/scans, POST /webhooks/git/{provider} |
| Deployments | POST /deployments/builds (CI provenance), /deployments, /deployments/{id}/approvals, /deployments/{id}/integrity-check |
| Risk, incidents, AI | /risk, /incidents, /incidents/{id}/actions, /ai/investigations (202) |
| Reports, billing, webhooks | /reports (202), /billing, /integrations/webhooks |

## Outbound webhooks
Headers `SM-Event-Id`, `SM-Timestamp`, `SM-Signature = HMAC-SHA256(secret, timestamp + "." + body)`; 5-minute tolerance; at-least-once, exponential retry, then disabled with notice; destination passes the SSRF proxy.
