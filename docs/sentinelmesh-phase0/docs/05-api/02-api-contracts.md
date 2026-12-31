# API Contracts

Phase 1 is specified in detail; later phases list resources and are refined in their specifications.

## Phase 1
| Method and path | Request | Response | Permission |
|---|---|---|---|
| POST /auth/register | email, password, displayName | 202 | anonymous |
| POST /auth/verify-email | token | 204 | anonymous |
| POST /auth/login | email, password | 200 tokens, or mfaRequired + challengeId | anonymous |
| POST /auth/mfa/verify | challengeId, code | 200 tokens | anonymous |
| POST /auth/mfa/enrol, /auth/mfa/confirm | —, code | secret URI, recovery codes | self |
| POST /auth/refresh, /auth/logout | cookie | 200, 204 | session |
| POST /auth/password/forgot, /auth/password/reset | email; token, password | 202, 204 | anonymous |
| GET, DELETE /auth/sessions[/{id}] | — | list, 204 | self |
| GET, POST /organizations | name, kind | list, 201 | authenticated |
| GET, PATCH /organizations/{id} | name, settings | 200 | org.read / org.manage |
| GET, PATCH, DELETE /members[/{id}] | roleIds | list, 200, 204 | member.read / member.manage |
| POST /organizations/{id}/invitations | email, roleId | 201 | member.manage |
| POST /invitations/accept | token | 204 | authenticated |
| GET /roles | — | list with permissions | member.read |
| GET, POST /assets | type, name, identifier, criticality, classification, tags | list, 201 | asset.read / asset.write |
| GET, PATCH /assets/{id} | partial + If-Match | 200 | asset.read / asset.write |
| POST /assets/{id}/archive | — | 204 | asset.write |
| GET /assets/{id}/history | — | list | asset.read |
| GET /audit-logs | filters | list | audit.read |
| GET /dashboard/summary | — | counts from real data | asset.read |

Validation: email ≤254; password 12–128, breached-password check; names 1–200; identifier canonicalised per asset type; unknown fields rejected.

## Later phases
| Area | Endpoints |
|---|---|
| Verification and scans | POST /assets/{id}/verifications, /scan-authorizations, /scans (202), GET /scans/{id}, /findings, PATCH /findings/{id} |
| Repositories | /integrations, /repositories, /repositories/{id}/scans, POST /webhooks/git/{provider} |
| Integrity and agents | POST /agents/enrollment-tokens; agent ingress: /agent/v1/enrol, /heartbeat, /events:batch, /config; /integrity/directories, /baselines, /changes, /approvals |
| Deployments | POST /deployments/builds (CI provenance), /deployments, /deployments/{id}/approvals, /deployments/{id}/integrity-check |
| Risk, incidents, AI | /risk, /incidents, /incidents/{id}/actions, /ai/investigations (202) |
| Reports, billing, webhooks | /reports (202), /billing, /integrations/webhooks |

## Outbound webhooks
Headers `SM-Event-Id`, `SM-Timestamp`, `SM-Signature = HMAC-SHA256(secret, timestamp + "." + body)`; 5-minute tolerance; at-least-once, exponential retry, then disabled with notice; destination passes the SSRF proxy.
