# Scanner Isolation
Design is in [scanner architecture](../02-architecture/04-scanner-architecture.md). Release gates:
- Sandbox cannot reach the database, queue, secrets manager, metadata endpoint or other sandboxes.
- Job input and output only through short-lived, job-scoped URLs.
- Repository token is used by a separate fetch step and is absent from the scan sandbox.
- Arguments passed as arrays; no user text reaches a shell.
- Dependency analysis parses manifests; it does not run package install scripts.
- Limits are enforced by the runtime and verified by tests.
