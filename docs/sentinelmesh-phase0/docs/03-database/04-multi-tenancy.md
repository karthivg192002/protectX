# Multi-Tenancy

Shared database, shared schema, `organization_id` discriminator, two independent enforcement layers.

## Request flow
1. Authenticate the user.
2. Read the requested organization (route `/organizations/{orgId}` or `X-Organization-Id`) as an **untrusted selector**.
3. Verify active membership server-side and load permissions.
4. Open a transaction and `SET LOCAL app.tenant_id = ...`.
5. EF Core global filters add the same predicate. Dapper queries rely on RLS and also filter explicitly.

`SET LOCAL` is transaction scoped, so pooled connections cannot keep another tenant's context.

## Policy pattern
```sql
ALTER TABLE assets.assets ENABLE ROW LEVEL SECURITY;
ALTER TABLE assets.assets FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON assets.assets
  USING (organization_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
  WITH CHECK (organization_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
```
Missing context yields NULL, so no rows match (fail closed).

## Roles
`sm_migrator` owns objects; `sm_app` is not owner, has no `BYPASSRLS`; `sm_auth` reaches only global identity tables membership lookup by user, and invitation lookup by token hash; `sm_ops` for platform jobs that iterate tenants one context at a time.

## Outside the database
Queue messages carry `organizationId`, and consumers re-verify that the referenced resource belongs to it. Cache keys and object keys are tenant-prefixed. Workers receive short-lived URLs scoped to one job. Agents' tenant comes from their certificate, never from the payload.

## Tests
CI fails if a T table lacks forced RLS; API cross-tenant matrix; direct SQL without context; pooled-connection reuse test.
