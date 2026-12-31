# Spec 001: Platform Foundation
Status: Draft. Requirements: FR-IAM-001..005, FR-ORG-001..005, FR-AUD-001. (FR-IAM-006 is Phase 6.)

## Business need and user stories
- As a new user I register and verify my email so that my workspace is mine.
- As an owner I invite people with limited roles so that they see only what they need.
- As a security lead I require MFA and read an audit trail.

## Acceptance criteria
See AC entries for these IDs in [acceptance criteria](../../01-product/07-acceptance-criteria.md).

## Permission matrix (CL-03, accepted)
| Permission | Owner | Admin | Analyst | Developer | Viewer |
|---|---|---|---|---|---|
| org.read | ✓ | ✓ | ✓ | ✓ | ✓ |
| org.manage | ✓ | ✓ | | | |
| org.delete, ownership transfer | ✓ | | | | |
| member.read | ✓ | ✓ | ✓ | ✓ | ✓ |
| member.manage | ✓ | ✓ | | | |
| asset.read | ✓ | ✓ | ✓ | ✓ | ✓ |
| asset.write | ✓ | ✓ | ✓ | ✓ | |
| scan.run (passive) | ✓ | ✓ | ✓ | ✓ | |
| scan.authorize_active | ✓ | ✓ | | | |
| baseline.approve, action.approve | ✓ | ✓ | ✓ | | |
| audit.read | ✓ | ✓ | ✓ | | |

Rules: at least one Owner; Admin cannot grant or change Owner; MFA mandatory for Owner, Admin, Analyst.

## Design
Identity and Organizations modules; flow in [multi-tenancy](../../03-database/04-multi-tenancy.md). Passwords use the framework's PBKDF2-HMAC-SHA512 with 210,000 iterations (decided at P1-07: no extra dependency). From the 5th failure in a row an account locks for 1, 2, 4, 8, then 15 minutes; wrong passwords and wrong MFA codes count together. TOTP: SHA-1, 6 digits, 30 seconds, one step of tolerance, each code accepted once. TOTP secrets are encrypted with ASP.NET Core Data Protection. Access token 10 minutes; refresh 14 days sliding, 30 days absolute. Permissions are resolved server-side, not trusted from long-lived token claims.

## Database
users, user_mfa_methods, user_recovery_codes, user_sessions, refresh_tokens, user_tokens, auth_events, organizations, organization_members, invitations, roles, permissions, role_permissions, member_roles, audit_logs, outbox_messages, inbox_messages, idempotency_keys.

## API
Auth, organizations, members, invitations, roles, audit-logs in [contracts](../../05-api/02-api-contracts.md).

## UI
Register, verify, login, MFA, reset, sessions, workspace creation and switcher, members, audit log. Each with loading, empty and error states.

## Security
Enumeration resistance, lockout with backoff, CSRF protection on cookie endpoints, hashed tokens, no tokens in logs.

## Test cases
TC-IAM-001..005, TC-ORG-001..005, TC-AUD-001, plus: expired and reused links; token reuse; removed member with live token; last-owner removal; Admin escalating to Owner; pooled-connection tenant bleed.

## Tasks
P1-01 to P1-11, P1-13, P1-15 in the [roadmap](../../06-implementation/01-development-roadmap.md).
