# Cloud Deployment

Provider and region are undecided (CL-02). The design uses portable services.

```mermaid
flowchart TB
  I[Internet] --> CDN[CDN + WAF] --> LB[Load balancer / gateway]
  subgraph APP[Application network]
    API[API containers x2+]
    WK[Background workers]
  end
  subgraph DATA[Private data network]
    PG[(Managed PostgreSQL HA)]
    RD[(Redis)]
    MQ[(Managed RabbitMQ)]
  end
  subgraph SCAN[Scan network: separate account or project]
    SB[Ephemeral sandboxes] --> PX[Egress proxy]
  end
  LB --> API --> DATA
  MQ --> WK
  MQ --> SB
  PX --> NET[Authorized targets]
```

## Environments
Development (Docker Compose with synthetic data), QA, Production: separate accounts, credentials and keys. No production data or credentials elsewhere.

## Delivery
CI: build → unit/architecture → integration (PostgreSQL, RabbitMQ containers) → SAST, secret, dependency, image scans → SBOM → sign → deploy to QA → E2E → manual approval → migrate → progressive production deploy. Actions pinned by commit SHA. SentinelMesh should verify its own releases with its own provenance feature.

## Infrastructure as code and observability
Terraform or OpenTofu (proposed). OpenTelemetry to Prometheus and Grafana; structured logs; alerts on error rate, latency, queue depth, DLQ, agent ingest lag, failed backups, RLS or authorization anomalies. Kubernetes only when scaling evidence justifies it.
