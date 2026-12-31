# Multi-Tenancy

Shared database, shared schema, `organization_id` discriminator, two independent enforcement layers.

## Request flow
1. Authenticate the user.
2. Read the requested organization (route `/organizations/{orgId}` or `X-Organization-Id`) as an **untrusted selector**.
3. Verify active membership server-side and load permissions.
4. Open a transaction and `SET LOCAL app.tenant_id = ...`.
5. EF Core global filters add the same predicate. Dapper queries rely on RLS and also filter explicitly.

`IOrganizationSession.RunAsync` (Organizations module, `Contracts`) does steps 3 to 5 in one transaction: it sets the tenant first, then reads the membership and roles and checks the permission before the work runs. Every module uses it for a user's request. `RunExclusiveAsync` also locks the organization row, for changes to members and roles.

It is built on `ITenantSession`, the only way to reach tenant data. Use that directly only where there is no member yet (creating an organization, accepting an invitation) or no user (background jobs). `IAuthLookup` reads across organizations before one is chosen. `SET LOCAL` is transaction scoped, so pooled connections cannot keep another tenant's context.

## Policy pattern
```sql
ALTER TABLE public.assets ENABLE ROW LEVEL SECURITY;
ALTER TABLE public.assets FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON public.assets
  USING (organization_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
  WITH CHECK (organization_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
```
Missing context yields NULL, so no rows match (fail closed).

Exceptions to the pattern, all in the `TenantIsolation` migration:
- `organizations` compares its own `id`. To create one, open the session with the new organization's ID.
- `roles`: system roles (no organization) are readable by every tenant; only `sm_migrator` may write them. `role_permissions` follows the visibility of its role.
- `member_roles` and `invitations` accept only a role the tenant can see, because foreign keys ignore RLS.
- `sm_auth` sees the memberships and organizations of the user in `app.user_id`, and the invitation whose hash is in `app.invitation_token_hash` (hex). `sm_ops` may list organizations.

`outbox_messages` and `inbox_messages` (migration `Messaging`) can have rows without an organization, which belong to the platform. `sm_app` adds rows of its tenant only, `sm_auth` only platform messages; neither can read them. `sm_ops` reads, marks and deletes the messages of all tenants, through `OpsDbContext`, but cannot create or change one.

Identity tables (`users`, `user_mfa_methods`, `user_recovery_codes`, `user_sessions`, `refresh_tokens`, `user_tokens`, `auth_events`) have no tenant and no RLS; only `sm_auth` has access, through `AuthDbContext`.

A new tenant table needs, in its migration: enable and force RLS, a `tenant_isolation` policy, and grants. The entity derives from `TenantEntity`, or implements `ITenantOwned` if it is append-only.

## Roles
`deployment/database/bootstrap.sql` creates the roles. `sm_migrator` owns objects; `sm_app` is not owner, has no `BYPASSRLS`; `sm_auth` reaches only global identity tables membership lookup by user, and invitation lookup by token hash; `sm_ops` for platform jobs that iterate tenants one context at a time, and for the outbox relay.

## Outside the database
Queue messages carry `organizationId`, and consumers re-verify that the referenced resource belongs to it. Cache keys and object keys are tenant-prefixed. Workers receive short-lived URLs scoped to one job. Agents' tenant comes from their certificate, never from the payload.

## Tests
`scripts/test-database.sh` fails if a table with `organization_id` lacks forced RLS or the policy. Also: API cross-tenant matrix; direct SQL without context; pooled-connection reuse test.
