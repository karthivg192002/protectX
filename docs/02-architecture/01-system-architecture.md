# System Architecture (High Level)

Modular monolith (ASP.NET Core .NET 10) plus independent scan workers. PostgreSQL, Redis, RabbitMQ, object storage.

```mermaid
flowchart LR
  U[Browser: Angular SPA] --> W[CDN and WAF] --> GW[API gateway] --> API[API host: modules]
  AG[Customer agent] -- mTLS, outbound only --> AGW[Agent ingress] --> API
  CI[CI pipeline] -- signed provenance --> GW
  GIT[Git provider] -- signed webhooks --> GW
  API --> PG[(PostgreSQL)]
  API --> RD[(Redis)]
  API --> OB[(Object storage)]
  API --> SM[Secrets manager]
  API -- outbox --> MQ[(RabbitMQ)]
  MQ --> ORC[Scan orchestrator]
  ORC --> SBX
  subgraph SBX[Isolated scan sandboxes, separate network]
    S[Scanner adapters]
  end
  SBX --> EG[Egress proxy] --> T[Authorized targets]
  MQ --> BG[Integrity, risk, notification workers] --> PG
  API --> AIS[AI orchestration] --> LLM[LLM provider]
```

## Trust boundaries
1. Internet to platform. 2. Customer host (agent) to platform. 3. Platform to sandbox (sandbox is treated as hostile after it touches customer content). 4. Platform to external LLM and other providers.

## Key flows
- **Scan:** authorize → job + outbox in one transaction → orchestrator → sandbox → result to object storage → normalize → findings → risk.
- **Integrity:** agent event → ingest (dedupe) → compare with baseline → classify → alert → incident.
- **Delivery verification:** CI signs manifest → platform verifies → deployment approved → agent reports hashes → comparison.

```mermaid
sequenceDiagram
  participant CI
  participant P as Platform
  participant A as Agent
  participant U as User
  CI->>P: artifact digest, manifest, signed provenance
  P->>P: verify signature and builder identity
  U->>P: approve deployment
  A->>P: file hashes after deployment
  P->>P: compare with manifest, create baseline
  A->>P: later change event
  P->>P: no approved deployment explains it
  P->>U: unexpected change alert
```

## What this cannot prove
An attacker with root on a monitored host can make the agent report false hashes or stop it. Silence is detectable; lying is not reliably detectable from that host alone. Reports must say so.
