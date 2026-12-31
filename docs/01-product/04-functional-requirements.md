# Functional Requirements

Source: the master prompt. Text marked *proposed* is a suggestion awaiting approval. Phase = roadmap phase. MVP = needed for the 25-step workflow.

## PRD-001 Secure accounts and workspaces

| ID | Requirement | Phase | MVP |
|---|---|---|---|
| FR-IAM-001 | Register with email and password and verify the email address | 1 | Y |
| FR-IAM-002 | Log in, log out and manage sessions | 1 | Y |
| FR-IAM-003 | Rotate refresh tokens on every use and detect reuse | 1 | Y |
| FR-IAM-004 | Enrol and challenge TOTP MFA with recovery codes | 1 | Y |
| FR-IAM-005 | Reset password and recover account without revealing whether an account exists | 1 | Y |
| FR-IAM-006 | Sign in through an external OIDC provider | 6 | N |
| FR-ORG-001 | Create a personal workspace or an organization | 1 | Y |
| FR-ORG-002 | Invite members and assign roles | 1 | Y |
| FR-ORG-003 | Enforce RBAC on every operation on the server | 1 | Y |
| FR-ORG-004 | Isolate tenants in application code and PostgreSQL RLS | 1 | Y |
| FR-ORG-005 | Manage organization profile and tenant settings | 1 | N |
| FR-ORG-006 | Associate subscriptions and track usage per organization | 6 | N |
| FR-AUD-001 | Record security-relevant actions in an append-only audit log | 1 | Y |

## PRD-002 Central digital asset inventory and trust graph

| ID | Requirement | Phase | MVP |
|---|---|---|---|
| FR-ASSET-001 | Register and classify assets with criticality and tags | 1 | Y |
| FR-ASSET-002 | Bulk import assets from CSV | 2 | N |
| FR-ASSET-003 | Verify ownership of a domain by DNS TXT or HTTPS token | 2 | Y |
| FR-ASSET-004 | Detect duplicates and keep asset history | 1 | Y |
| FR-ASSET-005 | Discover assets within verified scope only | 5 | N |
| FR-ASSET-006 | Show a dashboard built only from stored data | 1 | Y |
| FR-GRAPH-001 | Maintain typed relationships from application to repository, commit, build, artifact, deployment, server and file | 4 | Y |

## PRD-003 Authorized, evidence-backed security assessment

| ID | Requirement | Phase | MVP |
|---|---|---|---|
| FR-SCAN-001 | Register scanners with version and health | 2 | Y |
| FR-SCAN-002 | Run scans asynchronously in isolated workers with limits and retries | 2 | Y |
| FR-SCAN-003 | Normalize and deduplicate findings with evidence | 2 | Y |
| FR-SCAN-004 | Record coverage for every scan | 2 | Y |
| FR-DOM-001 | Inspect DNS, TLS, certificates and HTTP security headers | 2 | Y |
| FR-DOM-002 | Monitor DNS changes, certificate and domain expiry | 5 | N |
| FR-DOM-003 | Discover subdomains, exposed services, reputation and typosquats | 5 | N |
| FR-APP-001 | Run non-destructive DAST (passive baseline) on authorized websites | 2 | Y |
| FR-APP-002 | Run active web and API tests under separate explicit authorization | 5 | N |
| FR-SRC-001 | Connect a repository provider with least privilege (MVP: GitHub App, proposed) | 2 | Y |
| FR-SRC-002 | Run SAST, secret and dependency scans on a commit | 2 | Y |
| FR-SRC-003 | Scan pull requests, enforce licence policy and check CI configuration | 5 | N |
| FR-SRC-004 | Support GitLab, Azure DevOps and Bitbucket | 6 | N |
| FR-INF-001 | Assess Linux and Windows server configuration and packages | 5 | N |
| FR-INF-002 | Assess cloud accounts, containers and Kubernetes with read-only access | 6 | N |
| FR-INF-003 | Detect exposed ports, firewall, SSH, service, configuration drift and public storage issues | 5 | N |
| FR-DB-001 | Assess PostgreSQL, SQL Server and MySQL configuration from metadata | 5 | N |

## PRD-004 File and folder integrity monitoring

| ID | Requirement | Phase | MVP |
|---|---|---|---|
| FR-FILE-001 | Enrol an agent with a one-time token and a device certificate | 3 | Y |
| FR-FILE-002 | Monitor configured directories and record SHA-256, size, mode and owner | 3 | Y |
| FR-FILE-003 | Buffer events offline and deliver them exactly once in effect | 3 | Y |
| FR-FILE-004 | Reconcile periodically and after watcher overflow | 3 | Y |
| FR-FILE-005 | Report heartbeat and detect agent silence or tampering signals | 3 | Y |
| FR-FILE-006 | Version trusted baselines from a verified deployment or explicit approval | 3 | Y |
| FR-FILE-007 | Classify changes as approved, unexpected, suspicious or confirmed malicious | 3 | Y |
| FR-FILE-008 | Update agents with signed packages | 6 | N |
| FR-MAL-001 | Analyse submitted files with ClamAV and YARA in isolation | 5 | N |
| FR-MAL-002 | Flag suspicious scripts, web shells and encoded payloads with stated confidence | 5 | N |
| FR-MAL-003 | Check file reputation and support isolated sandbox analysis where available | 5 | N |

## PRD-005 Source-to-production verification

| ID | Requirement | Phase | MVP |
|---|---|---|---|
| FR-DEP-001 | Receive build provenance and artifact manifest from CI (MVP: GitHub Actions, proposed) | 4 | Y |
| FR-DEP-002 | Record deployments and approvals | 4 | Y |
| FR-DEP-003 | Compare production files with the approved artifact manifest | 4 | Y |
| FR-DEP-004 | Flag deployments with no approval or unknown artifact | 4 | Y |
| FR-DEP-005 | Support GitLab CI, Jenkins and Azure DevOps provenance | 6 | N |
| FR-DEP-006 | Verify container image digests and signatures against releases | 6 | N |

## PRD-006 Continuous monitoring and notification

| ID | Requirement | Phase | MVP |
|---|---|---|---|
| FR-MON-001 | Run scheduled scans | 5 | N |
| FR-MON-002 | Process events with retry, idempotency and dead-lettering | 3 | Y |
| FR-MON-003 | Notify on newly published vulnerabilities affecting known components | 5 | N |
| FR-MON-004 | Ingest security events from approved sources | 5 | N |
| FR-NOTIF-001 | Alert members in-app and by email | 3 | Y |

## PRD-007 Transparent risk, coverage and freshness

| ID | Requirement | Phase | MVP |
|---|---|---|---|
| FR-RISK-001 | Score findings and assets with a versioned, explainable model | 2 | Y |
| FR-RISK-002 | Show coverage and freshness separately from risk | 2 | Y |
| FR-RISK-003 | Refresh vulnerability intelligence (CVSS, EPSS, known exploitation) | 2 | N |

## PRD-008 Evidence-backed AI investigation and incidents

| ID | Requirement | Phase | MVP |
|---|---|---|---|
| FR-AI-001 | Investigate a change using authorized read-only tools | 5 | Y |
| FR-AI-002 | Cite evidence and separate facts, hypotheses, recommendations and unknowns | 5 | Y |
| FR-AI-003 | Redact secrets and enforce token and request budgets | 5 | Y |
| FR-AI-004 | Answer natural-language security queries and draft executive and technical reports | 5 | N |
| FR-INC-001 | Create incidents with severity, findings, evidence, assignee and timeline | 5 | Y |
| FR-INC-002 | Require approval for response actions and verify the outcome | 5 | Y |
| FR-INC-003 | Classify incidents and produce post-incident reports | 5 | N |

## PRD-009 Reporting, integrations and commercial operation

| ID | Requirement | Phase | MVP |
|---|---|---|---|
| FR-CMP-001 | Export posture, finding, integrity, incident, coverage and audit reports | 6 | N |
| FR-INT-001 | Send signed outbound webhooks with retry | 6 | N |
| FR-BILL-001 | Meter usage and enforce plan limits (plans and prices undecided) | 6 | N |
