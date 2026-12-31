# API Standards

- Base `/api/v1`; breaking changes get a new major version. OpenAPI 3.1 generated from code; CI fails on unreviewed breaking changes.
- JSON camelCase; UUID IDs; ISO 8601 UTC.
- Authentication: short-lived bearer JWT for the SPA; mTLS for agents; signed requests or workload identity for CI.
- Tenant: `X-Organization-Id`, an untrusted selector validated against membership. Resources of other tenants return 404.
- Success: resource, or `{ "items": [], "nextCursor": null }`. Errors: RFC 9457 Problem Details with `code`, `correlationId`, `errors{field:[...]}`.
- Status: 201 create, 202 async, 400 validation, 401, 403 permission, 404, 409 conflict, 412 stale `If-Match`, 429.
- Pagination: `limit` (default 25, max 100) and opaque `cursor`. Filtering by allow-listed parameters; `sort=-createdAt`.
- `Idempotency-Key` required on scan creation, deployment record, incident creation and invitations; same key with different body returns 409.
- `X-Correlation-Id` accepted if well formed, else generated.
- Rate limits per IP, user and tenant; `Retry-After`.
- Every state change is audited. DTOs only, never entities.
