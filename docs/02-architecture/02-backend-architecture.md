# Backend Architecture (Low Level)

## Solution layout
```text
backend/
  protectZ.slnx
  src/
    protectZ.api                     HTTP host
      Common/                        middleware, global exception handler, API conventions
      Modules/<Name>/                controllers, request and response models
    protectZ.application             use cases and data access
      Common/                        pagination, Persistence/ProtectZDbContext
      Modules/<Name>/                services; Persistence/ holds the entity configurations
    protectZ.domain                  business rules, no packages
      Common/Exceptions/             ValidationException, ForbiddenException, NotFoundException, ConflictException
      Modules/<Name>/                entities, rules; Contracts/ is what other modules may use
```
A module's folder is created in a project when the module first has code there. Workers are not part of this layout yet; decide their place when the first one is built.

## Code conventions
- HTTP endpoints are controllers (`[ApiController]`). Minimal APIs are not used.
- An interface and its implementation are in the same file, named after the implementation.
- Services throw a domain exception for an expected failure. `GlobalExceptionHandler` (`IExceptionHandler`) is the only place that turns exceptions into Problem Details. Any other exception is logged and returned as a generic 500.

## Modules
Identity, Organizations, Assets (incl. trust graph), Domains, Applications, SourceCode, Vulnerabilities (findings), FileIntegrity, MalwareAnalysis, Infrastructure, Deployments, Databases, Monitoring, RiskIntelligence, Incidents, Compliance, Integrations, Notifications, Billing, AIIntelligence. Scan orchestration and Audit are shared contracts with owners `Vulnerabilities` and `Common`.

## Dependency rules (build and architecture tests)
- Projects: api → application → domain. A forbidden reference fails the build.
- A module uses only another module's `Contracts` namespace. `Common` uses no module. Modules are folders, so a text-based test checks this, not the compiler.
- Domain depends on nothing outward. Controllers never expose entities.
- State changes across modules use integration events through the outbox.

```mermaid
flowchart TD
  E[Controller] --> V[Validation] --> AZ[Permission and resource check] --> H[Handler] --> D[Domain]
  H --> DB[(PostgreSQL, public schema)]
  H --> O[(Outbox)]
  O --> MQ[(RabbitMQ)] --> C[Consumer with inbox dedupe]
```

## Cross-cutting
Middleware order: correlation ID → exception to Problem Details → rate limit per address → authentication → rate limit per user → authorization → idempotency filter. The tenant is resolved, and counted against its limit, inside `IOrganizationSession` after the membership check, where the idempotency key is also stored in the same transaction. Redis holds the rate counters if it is configured, otherwise each process counts for itself; it is to hold a permission cache (short TTL, invalidated on role change); it is never the source of truth. Messaging uses a thin abstraction over the RabbitMQ client; check the licence of any messaging library before adopting it (ADR-010).
