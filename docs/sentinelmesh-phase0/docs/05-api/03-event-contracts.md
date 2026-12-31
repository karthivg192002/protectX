# Event Contracts

## Envelope
```json
{"messageId":"uuid","type":"scan.requested","version":1,"organizationId":"uuid",
 "occurredAt":"2026-12-25T00:00:00Z","correlationId":"string","causationId":"uuid|null","data":{}}
```
Topic exchange `sm.events`; durable quorum queues per consumer; publisher confirms; outbox to publish, inbox to dedupe. Retry with delays (10 s, 1 min, 10 min), then `<queue>.dlq` with alert and controlled replay. Ordering is not assumed. No secrets or file contents in messages. Additive changes keep the version.

| Type | Producer | Consumers | data |
|---|---|---|---|
| organization.created.v1 | Organizations | Assets, Audit | organizationId, kind |
| asset.registered.v1 | Assets | Risk | assetId, type |
| asset.verified.v1 | Assets | Domains | assetId, expiresAt |
| scan.requested.v1 | Scan API | Orchestrator | jobId, assetId, profileId, authorizationId |
| scan.completed.v1 | Orchestrator | Findings, Risk | jobId, executionId, status, resultKey, sha256 |
| finding.changed.v1 | Findings | Risk, Notifications | findingId, assetId, status, severity |
| agent.events.received.v1 | Agent ingress | Integrity | agentId, batchKey, firstSeq, lastSeq |
| integrity.change.classified.v1 | Integrity | Notifications, Incidents, Risk | eventRef, directoryId, classification |
| agent.silent.v1 | Monitoring | Notifications, Risk | agentId, lastHeartbeatAt |
| deployment.recorded.v1 | Deployments | Integrity | deploymentId, artifactDigest, environmentId |
| incident.opened.v1 | Incidents | Notifications | incidentId, severity |
| investigation.requested.v1 | AI | AI worker | investigationId |
