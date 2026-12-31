# Agent Security Requirements
Design is in [agent architecture](../02-architecture/05-agent-architecture.md). Release gates:
- No inbound listener; no command execution; server certificate validated.
- Private key never leaves the host; enrolment token single use; revocation immediate.
- Low-privilege account; queue and configuration readable only by it.
- Configuration is signed and versioned; the server cannot point the agent at the whole filesystem without local allow-list consent (proposed).
- Robust against symlink loops, huge files, path tricks and event storms.
- Signed installers; signed updates with downgrade protection.
- Independent review of the agent before customer use.
