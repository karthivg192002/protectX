# Agent Security Requirements
Design is in [agent architecture](../02-architecture/05-agent-architecture.md). Release gates:
- No inbound listener; no command execution; server certificate validated.
- Private key never leaves the host; enrolment token single use; revocation immediate.
- Low-privilege account; queue and configuration readable only by it.
- Configuration is signed and versioned; the server cannot point the agent at the whole filesystem without local allow-list consent (proposed).
- Robust against symlink loops, huge files, path tricks and event storms.
- Signed installers; signed updates with downgrade protection.
- Independent review of the agent before customer use.

State on 30 Dec 2026: met and tested are no listener and no commands, key on the host, single-use token, immediate revocation, own account with a locked-down service (Linux), encrypted queue, local list of allowed folders, links not followed, large files and storms. Open: signed installers, a signature on the settings, signed updates (Phase 6), the independent review, and a run of the Windows installer.
