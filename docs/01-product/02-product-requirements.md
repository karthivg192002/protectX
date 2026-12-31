# Product Requirements Document (PRD)

Status: Draft for review. Related: personas (03), functional (04), non-functional (05), MVP (06), acceptance (07), [clarification register](../06-implementation/07-assumptions-and-clarifications.md).

## Problem
Scanners report isolated findings. Teams cannot easily answer "is what runs in production what we approved, and if not, what happened?"

## Customers
Individual professionals, small and medium businesses, and enterprises including MSSPs. Cloud-only at first; the design must not preclude isolated enterprise deployments later.

## Capabilities
| ID | Capability |
|---|---|
| PRD-001 | Secure accounts and workspaces |
| PRD-002 | Central digital asset inventory and trust graph |
| PRD-003 | Authorized, evidence-backed security assessment |
| PRD-004 | File and folder integrity monitoring |
| PRD-005 | Source-to-production verification |
| PRD-006 | Continuous monitoring and notification |
| PRD-007 | Transparent risk, coverage and freshness |
| PRD-008 | Evidence-backed AI investigation and incidents |
| PRD-009 | Reporting, integrations and commercial operation |

## Business rules
| ID | Rule | Origin |
|---|---|---|
| BR-01 | No scan without verified ownership and explicit authorization | Prompt |
| BR-02 | A changed hash is not proof of malware or compromise | Prompt |
| BR-03 | Destructive or production-affecting actions need explicit approval | Prompt |
| BR-04 | No autonomous production remediation in the first release | Prompt |
| BR-05 | Unassessed assets never receive a good score | Prompt |
| BR-06 | AI claims must reference evidence | Prompt |
| BR-07 | Active tests are off by default and separately authorized | Prompt |
| BR-08 | The person who requests a baseline approval may not be its only approver in organizations with two or more eligible members | Proposed |
| BR-09 | Ownership verification expires and is re-checked (90 days) | Proposed |

## Constraints
Fixed stack (with the Angular conflict in CL-01); modular monolith plus workers; established scanning engines only, subject to their licences; no self-hosted product initially.

## Success measures
Not defined in the master prompt. See CL-13.
