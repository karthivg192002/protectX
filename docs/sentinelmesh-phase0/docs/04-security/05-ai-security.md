# AI Security
Design is in [AI architecture](../02-architecture/06-ai-architecture.md). Release gates:
- Cross-tenant and cross-role tool requests are denied.
- Injection corpus produces no unauthorized tool call, no external request and no active content.
- Secret canaries never appear in provider requests.
- Invalid citations block display.
- Token, step and time limits enforced; per-tenant opt-in and kill switch.
