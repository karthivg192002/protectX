# Event Contracts

## Envelope
```json
{"messageId":"uuid","type":"scan.requested","version":1,"organizationId":"uuid",
 "occurredAt":"2026-12-25T00:00:00Z","correlationId":"string","causationId":"uuid|null","data":{}}
```
Topic exchange `sm.events`; durable quorum queues per consumer; publisher confirms; outbox to publish, inbox to dedupe. Retry with delays (10 s, 1 min, 10 min), then `<queue>.dlq` with alert and controlled replay. Ordering is not assumed. No secrets or file contents in messages. Additive changes keep the version.

## How it works
- **Sending:** `scope.Publish(...)` in an organization session, otherwise `db.AddMessage(...)`. The message is saved in the transaction of the change. The relay reads the outbox every second and marks a message after the broker has confirmed it.
- **Receiving:** derive from `MessageHandler` and register it with `AddMessageHandler<T>(consumer, types)`. The consumer name is the queue name. The inbox entry is saved with the handler's changes, so these happen once. Effects outside the database, such as an email, can happen twice after a crash.
- **Queues per consumer:** `<consumer>`, `<consumer>.retry.<milliseconds>` and `<consumer>.dlq`. After 4 attempts, or at once if it cannot be read, a message goes to the last one. A message that stops the process 20 times goes there too.
- **Tenant:** a handler's database session is limited to the message's organization. A message without an organization belongs to the platform.
- **Alert:** every dead letter is logged as critical with the event name `MessageDeadLettered`. Connect the alert to it.
- **Replay**, after the cause is fixed, with the settings of the API: `dotnet protectZ.api.dll replay-dead-letters email.send`.
- **Development without RabbitMQ:** handlers are called directly, without retries. Outside development the API does not start without an `amqps://` address in `ConnectionStrings:RabbitMq`.

## Messages
Built: `organization.created`, `asset.registered` (both without a consumer yet) and `email.requested`.

| Type | Producer | Consumers | data |
|---|---|---|---|
| organization.created.v1 | Organizations | Assets, Audit | organizationId, kind |
| email.requested.v1 | Identity, Organizations | email.send | content (address, subject, text and expiry, encrypted) |
| asset.registered.v1 | Assets | Risk | assetId, type |
| asset.verified.v1 | Assets | Domains | assetId, expiresAt |
| scan.requested.v1 | Scan API | Orchestrator | jobId, assetId, profileId, authorizationId |
| scan.completed.v1 | Orchestrator | Findings, Risk | jobId, executionId, status, resultKey, sha256 |
| finding.changed.v1 | Findings | Risk, Notifications | findingId, assetId, status, severity |
| agent.events.received.v1 | FileIntegrity (agent ingress) | integrity.changes | agentId, firstSequence, lastSequence |
| integrity.changes.detected.v1 | FileIntegrity | notifications.alerts; later Incidents, Risk | alertId, agentId, directoryId, unexpected, suspicious (numbers) |
| agent.signalled.v1 | FileIntegrity | notifications.alerts | agentId, signal (program_changed, sequence_gap, request_repeated) |
| agent.silent.v1 | FileIntegrity | notifications.alerts; later Risk | agentId, lastHeartbeatAt |
| deployment.recorded.v1 | Deployments | Integrity | deploymentId, artifactDigest, environmentId |
| incident.opened.v1 | Incidents | Notifications | incidentId, severity |
| investigation.requested.v1 | AI | AI worker | investigationId |
