# Agent Architecture (Windows and Linux)

Built in Phase 3 as `agent/protectZ.agent`; what was built is in [spec 005](../07-specifications/005-file-integrity/spec.md). Differences from this design: signed requests instead of mTLS (ADR-017), keys in files that only the agent can read (Windows: also encrypted with the computer's key) instead of a TPM, and settings protected by HTTPS and a list of allowed folders on the server instead of a signature of their own. Installers: `agent/install`, built with `scripts/agent-publish.sh`.

.NET 10 self-contained service (Windows Service / systemd). Read-only. **No remote command execution in the MVP.**

```mermaid
flowchart LR
  W[Watcher: inotify / ReadDirectoryChangesW] --> D[Debounce] --> H[Stable-read SHA-256]
  R[Periodic reconciliation] --> H
  H --> Q[(Encrypted local queue)] --> S[Sender: batch over mTLS]
  S --> P[Agent ingress]
  C[Signed configuration pull] --> W
```

## Enrolment
User creates a single-use token (15 minutes) bound to a server asset → agent generates a key locally (TPM or OS key store where available) → sends CSR with token → receives a short-lived certificate → renews automatically. Revocation is checked on every request.

## Permissions
Dedicated low-privilege account with read ACLs on configured directories. Linux: add only `CAP_DAC_READ_SEARCH` if the operator chooses it. Windows: virtual service account; avoid LocalSystem.

## Correctness
- Events: `eventId`, monotonic `sequence`, path, type, old/new hash, metadata, agent time. Server records receive time; agent clock is not trusted.
- Delivery is at-least-once with server de-duplication. Sequence gaps are flagged.
- Watcher overflow or restart triggers full reconciliation.
- Symlinks are recorded, not followed outside the root; path, size and rate limits apply.
- Full queue: drop to "resync required" state and report it; never drop silently.
- Contents are never uploaded by default. Content upload needs explicit per-directory opt-in (CL-09).

## Tamper signals
Missed heartbeat, sequence gap or reset, certificate reuse from two sources, binary digest mismatch, configuration change. These are signals, not proof; a root attacker can forge them.

## Updates
Signed packages with offline-held root key, version monotonicity, staged rollout, rollback to previous signed version. Until FR-FILE-008 is delivered, updates are manual and documented.

## Baselines and classification
| Condition | Result |
|---|---|
| Matches approved deployment manifest or active file approval | Approved |
| Differs, nothing explains it | Unexpected |
| Unexpected **and** a named rule fires (e.g. new executable script in web root) | Suspicious |
| Malware engine or analyst confirms | Confirmed malicious |

Declared mutable paths (logs, uploads, configuration generated at deploy) are still reported, as a separate group, so exclusions cannot quietly hide changes. New executable files inside mutable paths are still evaluated.
