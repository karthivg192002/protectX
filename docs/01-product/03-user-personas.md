# User Personas and Journeys

| Persona | Segment | Goal | Proposed default role |
|---|---|---|---|
| Solo developer / freelancer | Individual | Know whether a site and repo are safe; spot tampering | Owner of personal workspace |
| Startup lead | SMB | Prioritised fixes without a security team | Owner / Admin |
| DevOps engineer | SMB, Enterprise | Prove production matches releases | Developer |
| Security analyst | Enterprise | Investigate and close incidents | Security Analyst |
| MSSP operator | Enterprise | Work across client organizations | Member of many tenants (no cross-tenant view in MVP) |
| Auditor / executive | Enterprise | Read evidence and reports | Viewer |

## Journeys
1. **Onboard:** register → verify email → enrol MFA → create workspace → add domain → prove ownership.
2. **Assess:** add application → connect repository → scan code → authorize website scan → review findings and coverage.
3. **Protect:** create agent token → install agent → choose directories → approve baseline from a deployment.
4. **Investigate:** alert → change detail → deployment comparison → AI investigation → incident → fix performed by a person → platform re-verifies.
