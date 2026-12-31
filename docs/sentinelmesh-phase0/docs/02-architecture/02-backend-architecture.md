# Backend Architecture (Low Level)

## Solution layout
```text
backend/src/
  Host/SentinelMesh.Api            composition root, middleware, endpoints wiring
  Host/SentinelMesh.Migrator
  Modules/<Name>/
    <Name>.Contracts               public interfaces, DTOs, integration events
    <Name>.Domain                  entities, rules
    <Name>.Application             commands, queries, handlers, validators
    <Name>.Infrastructure          DbContext, Dapper reads, adapters
    <Name>.Endpoints
  BuildingBlocks/{Persistence,Messaging,Security,Tenancy,Observability,Contracts}
  Workers/{ScanOrchestrator,IntegrityWorker,MalwareWorker,RiskWorker,NotificationWorker}
```
`DomainWorker` and `ApplicationWorker` from the prompt become scanner adapters run by one orchestrator, which avoids duplicated lifecycle code.

## Modules
Identity, Organizations, Assets (incl. trust graph), Domains, Applications, SourceCode, Vulnerabilities (findings), FileIntegrity, MalwareAnalysis, Infrastructure, Deployments, Databases, Monitoring, RiskIntelligence, Incidents, Compliance, Integrations, Notifications, Billing, AIIntelligence. Scan orchestration and Audit are shared contracts with owners `Vulnerabilities` and `BuildingBlocks`.

## Dependency rules (architecture tests)
- A module references only another module's `.Contracts`.
- Domain depends on nothing outward. Endpoints never expose entities.
- State changes across modules use integration events through the outbox.

```mermaid
flowchart TD
  E[Endpoint] --> V[Validation] --> AZ[Permission and resource check] --> H[Handler] --> D[Domain]
  H --> DB[(Module schema)]
  H --> O[(Outbox)]
  O --> MQ[(RabbitMQ)] --> C[Consumer with inbox dedupe]
```

## Cross-cutting
Middleware order: correlation ID → exception to Problem Details → authentication → tenant resolution → rate limit → authorization → idempotency. Redis holds rate counters and permission cache (short TTL, invalidated on role change); it is never the source of truth. Messaging uses a thin abstraction over the RabbitMQ client; check the licence of any messaging library before adopting it (ADR-010).
