# Non-Functional Requirements

Numeric thresholds marked *proposed* are not in the master prompt. Approve or change them (CL-12).

| ID | Requirement |
|---|---|
| NFR-SEC-001 | TLS 1.2+ in transit and encryption at rest for database, objects and backups |
| NFR-SEC-002 | Secrets live only in a secrets manager; none in code, logs, messages or AI prompts |
| NFR-SEC-003 | Scanner egress cannot reach private, link-local or metadata addresses, including after DNS rebinding |
| NFR-ISO-001 | One tenant cannot exhaust shared scan capacity |
| NFR-PERF-001 | API reads p95 under 500 ms at 100 concurrent users (proposed) |
| NFR-PERF-002 | Agent event visible in UI within 60 s p95 when connected (proposed) |
| NFR-PERF-003 | Agent idle CPU under 2 percent and memory under 150 MB on 50,000 files (proposed) |
| NFR-SCALE-001 | 10,000 assets per tenant and 200 file events per second platform-wide (proposed) |
| NFR-AVAIL-001 | 99.5 percent monthly API availability at MVP (proposed) |
| NFR-DR-001 | RPO 15 minutes and RTO 4 hours (proposed) |
| NFR-OBS-001 | Logs, metrics and traces share a correlation ID across API, queue and worker |
| NFR-A11Y-001 | WCAG 2.2 AA for primary journeys |
| NFR-MAINT-001 | Module boundaries are enforced automatically |
