# Spec 005: File Integrity
Status: Draft for the owner's review. Phase 3: FR-FILE-001 to 007, FR-MON-002, FR-NOTIF-001. Later: FR-FILE-008 (signed updates, Phase 6), baselines from deployments (Phase 4).

## User stories
- I install a small agent on a server, name directories, and see every change to their files.
- I approve the current state as the baseline. From then on, a change that nobody approved raises one alert.
- I notice when a server stops reporting.

## Agent identity (P3-01)
1. A member with `baseline.approve` creates a token for an asset of type server. It is valid 15 minutes, works once, and is shown once.
2. The agent creates an ECDSA P-256 key and a self-signed device certificate (90 days) on the server, and enrols with the token. The API stores ("pins") the certificate. The private key never leaves the server.
3. Every request is signed with that key over method, path, time and the SHA-256 of the body. The API accepts it if the certificate is not revoked or expired, the time is within 5 minutes, and it is later than the time of the agent's previous request. A copied request is therefore refused, and so is one of two agents that use the same key; both are recorded.
4. The certificate is renewed 30 days before it ends. Revoking works at the next request. Enrolling again for the same server keeps its directories and history and revokes the earlier certificates.

This replaces mutual TLS (ADR-017, proposed): the identity check is the same behind any proxy, and no certificate authority key has to be guarded.

## Monitoring (P3-02, 03, 05)
- Per directory: absolute path, patterns to leave out, and patterns of **changing paths** (logs, uploads).
- The server's own configuration file lists the folders that may be monitored. A directory outside them is refused by the agent and shown as refused, so nobody with access to protectZ can point the agent at the whole disk.
- Recorded per file: path, SHA-256, size, mode, owner. Never contents. Symbolic links are recorded with their target and not followed.
- A watcher reports changes; a comparison of the whole directory runs at the start, every 60 minutes, after a watcher overflow, and when the API asks for it.
- Events get a sequence number and wait in an encrypted file until the API has confirmed them. The API ignores numbers it has seen. A gap is recorded and starts a full comparison. A full queue does the same; nothing is dropped silently.
- A heartbeat every minute. No heartbeat for 5 minutes: the agent is **silent**, its data is stale, and an alert is sent.

## Baselines and classification (P3-06, 07)
A baseline is a numbered copy of the state of a directory, with who approved it and why. It never changes; a new one replaces it. Approving one also settles the open changes of the directory, except confirmed malicious ones, and is refused while a file that was confirmed as malicious is still there.

A change is compared with what is expected: the latest approval of that file since the baseline, otherwise the baseline.

| Condition, in this order | Classification |
|---|---|
| The new state is the expected one | approved |
| Not expected, and a named rule fires | suspicious |
| Not expected | unexpected |
| A person with `baseline.approve` confirms it | confirmed_malicious |

Rules, each shown with the change: `new_executable` (new file with a script or program extension), `became_executable` (execute or set-user-ID right added), `hidden_script` (script behind a harmless extension, such as `photo.jpg.php`). A difference of the hash alone is never suspicious (AC-040). Rules also apply to changing paths; other changes there are listed as `changing path` and raise no alert. Before the first baseline, only suspicious changes raise an alert.

Approving a single change makes its state the expected one. Only the newest change of a file can be approved.

## Processing (P3-04, FR-MON-002)
The API checks and stores a batch, then sends `agent.events.received.v1`. The consumer handles stored batches of an agent in order, under a lock, once. Failures are retried and end in the dead letter queue like every message.

## Alerts (P3-08)
One alert per processed batch and directory, not one per file. It goes to members who can approve baselines, unless they switched it off, and to others who switched it on, in the application and by email. Emails give numbers and a link, no paths, and at most 10 per hour for each person; the rest stays in the application.

## Permissions
Reading: `asset.read`. Tokens, directories, revoking, baselines and decisions: `baseline.approve` (Owner, Admin, Analyst, all with MFA). Every change is in the audit log; signals of an agent are recorded there as system entries.

## Database
agents, agent_enrollment_tokens, agent_certificates, agent_event_batches, monitored_directories, monitored_files, integrity_baselines, integrity_baseline_files, file_change_events, file_approvals, notifications, notification_preferences.

## Limits
Up to 500 events or 1 MB per request, 20 directories per agent, paths of 2,000 bytes, files of any size (read in parts). Longer paths are counted and reported, not sent.

## Known limits
Whoever is administrator on the server can deceive the agent (R-02). Signals are hints, not proof. The configuration is protected by HTTPS and the local list of folders, not by its own signature. Installers are not signed: that needs a code signing certificate from the owner. An independent review of the agent is required before customers install it.

## Test cases
TC-FILE-001 to 007, TC-MON-002, TC-NOTIF-001: token reuse, expiry and race; revoked, expired, unknown and stolen keys; replayed request; create, change, delete and mode events; offline queue and restart; sequence gap; change missed by the watcher; silence and return; approval rules; other tenants; roles; one alert per batch; storm of changes.
