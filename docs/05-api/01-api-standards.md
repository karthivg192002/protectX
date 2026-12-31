# API Standards

- Base `/api/v1`; breaking changes get a new major version. OpenAPI 3.1 generated from code; CI fails on unreviewed breaking changes.
- JSON camelCase; UUID IDs; ISO 8601 UTC.
- Authentication: short-lived bearer JWT for the SPA; mTLS for agents; signed requests or workload identity for CI.
- Tenant: `X-Organization-Id`, an untrusted selector validated against membership. Resources of other tenants return 404.
- Success: resource, or `{ "items": [], "nextCursor": null }`. Errors: RFC 9457 Problem Details with `code`, `correlationId`, `errors{field:[...]}`.
- Status: 201 create, 202 async, 400 validation, 401, 403 permission, 404, 409 conflict, 412 stale `If-Match`, 428 missing `If-Match`, 429.
- Pagination: `limit` (default 25, max 100) and opaque `cursor`. Filtering by allow-listed parameters; `sort=-createdAt`.
- `Idempotency-Key` required on scan creation, deployment record, incident creation and invitations (`[IdempotencyKey]` on the action). Up to 255 visible ASCII characters; missing or malformed is 400. A repeat with the same key, path and body within 24 hours returns the first result with `Idempotent-Replayed: true` and changes nothing; the same key with another body is 409 `idempotency_key_reused`. Keys belong to one user in one organization. Failed requests store nothing, so they can be retried with the same key. The key and result are saved in the transaction of the change, so the action must do its work through `IOrganizationSession`.
- `X-Correlation-Id` accepted if well formed, else generated.
- Rate limits per IP (300 per minute), user (`RateLimits:PerUserPerMinute`, 240) and organization (`RateLimits:PerOrganizationPerMinute`, 1200), all answered with 429 `rate_limited` and `Retry-After`. The organization is counted only after the membership check, so nobody can use up another tenant's quota by naming it. Counters live in each API process until they move to Redis. Behind a proxy, list it in `ForwardedHeaders:KnownProxies` or `KnownNetworks` so that the client's address is used; with none listed, `X-Forwarded-For` is ignored. With `ConnectionStrings:Redis` all API instances share the counters; without it, or while Redis is away, each counts for itself.
- OpenAPI 3.1 at `/openapi/v1.json` in Development (elsewhere only with `OpenApi:Enabled`). The reviewed copy is [openapi-v1.json](openapi-v1.json); Access.Tests fails when they differ. After reviewing a change, accept it with `PROTECTZ_UPDATE_OPENAPI=1 scripts/test-database.sh Access.Tests`.
- Every state change is audited. DTOs only, never entities.
