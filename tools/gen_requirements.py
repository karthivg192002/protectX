#!/usr/bin/env python3
"""Single source of truth for FR/NFR. Edit here, then run: python3 tools/gen_requirements.py"""
import pathlib
ROOT = pathlib.Path(__file__).resolve().parent.parent / "docs"

# PRD capability -> (title, module codes)
PRD = {
 "PRD-001":("Secure accounts and workspaces",["IAM","ORG","AUD"]),
 "PRD-002":("Central digital asset inventory and trust graph",["ASSET","GRAPH"]),
 "PRD-003":("Authorized, evidence-backed security assessment",["SCAN","DOM","APP","SRC","INF","DB"]),
 "PRD-004":("File and folder integrity monitoring",["FILE","MAL"]),
 "PRD-005":("Source-to-production verification",["DEP"]),
 "PRD-006":("Continuous monitoring and notification",["MON","NOTIF"]),
 "PRD-007":("Transparent risk, coverage and freshness",["RISK"]),
 "PRD-008":("Evidence-backed AI investigation and incidents",["AI","INC"]),
 "PRD-009":("Reporting, integrations and commercial operation",["CMP","INT","BILL"]),
}

# code|phase|mvp(Y/N)|requirement|acceptance criterion|test strategy
RAW = """
IAM|1|Y|Register with email and password and verify the email address|Unverified accounts cannot create workspaces; verification links are single-use and expire|Integration, API, E2E
IAM|1|Y|Log in, log out and manage sessions|A revoked session is rejected on its next request|Integration, security
IAM|1|Y|Rotate refresh tokens on every use and detect reuse|Reuse of a rotated token revokes the whole token family and writes an audit event|Integration, security
IAM|1|Y|Enrol and challenge TOTP MFA with recovery codes|Privileged roles cannot act without MFA; each recovery code works once|Unit, integration, E2E
IAM|1|Y|Reset password and recover account without revealing whether an account exists|Responses are identical for known and unknown addresses; reset revokes sessions|API, security
IAM|6|N|Sign in through an external OIDC provider|A valid assertion signs in a linked member; issuer and audience mismatches are rejected|Integration, security
ORG|1|Y|Create a personal workspace or an organization|Creator becomes Owner; both kinds are tenants with identical isolation|Integration, E2E
ORG|1|Y|Invite members and assign roles|Invitation is single-use, expiring and bound to the invited email|Integration, API
ORG|1|Y|Enforce RBAC on every operation on the server|Each role/permission pair in the matrix is allowed or denied exactly as listed|Authorization matrix test
ORG|1|Y|Isolate tenants in application code and PostgreSQL RLS|Tenant B receives 404 for every tenant A resource; SQL without tenant context returns zero rows|Tenant isolation suite
ORG|1|N|Manage organization profile and tenant settings|Changes are permission checked and audited|API
ORG|6|N|Associate subscriptions and track usage per organization|Usage totals reconcile with source records|Integration
AUD|1|Y|Record security-relevant actions in an append-only audit log|Application database role cannot update or delete audit rows; hash chain verifies|Integration, security
ASSET|1|Y|Register and classify assets with criticality and tags|All asset types in the inventory can be created, filtered and archived|API, component, E2E
ASSET|2|N|Bulk import assets from CSV|Invalid rows are reported per line and no partial duplicate is created|Integration
ASSET|2|Y|Verify ownership of a domain by DNS TXT or HTTPS token|No scan can be queued against an unverified or expired target|Integration, security
ASSET|1|Y|Detect duplicates and keep asset history|A second asset with the same canonical identifier is rejected; changes are listed in history|Unit, integration
ASSET|5|N|Discover assets within verified scope only|Discovery never emits probes outside the authorized scope|Integration, security
ASSET|1|Y|Show a dashboard built only from stored data|Every figure matches a query of tenant data; empty tenants show empty states|Integration, component
GRAPH|4|Y|Maintain typed relationships from application to repository, commit, build, artifact, deployment, server and file|A changed file can be traced to its deployment and commit, or the missing link is named|Integration, E2E
SCAN|2|Y|Register scanners with version and health|Unhealthy scanners receive no jobs; every execution records scanner version and digest|Integration
SCAN|2|Y|Run scans asynchronously in isolated workers with limits and retries|Timeout or resource breach ends the job as failed with no success claim; duplicate messages create one execution|Integration, fault injection
SCAN|2|Y|Normalize and deduplicate findings with evidence|Rescanning an unchanged target creates no duplicate finding and updates last-seen|Golden-file unit tests
SCAN|2|Y|Record coverage for every scan|Skipped, failed and unsupported checks are visible and never counted as passed|Unit, integration
DOM|2|Y|Inspect DNS, TLS, certificates and HTTP security headers|Seeded misconfigurations on a test domain are reported with evidence|Scanner integration
DOM|5|N|Monitor DNS changes, certificate and domain expiry|A changed record or threshold breach raises one notification|Integration
DOM|5|N|Discover subdomains, exposed services, reputation and typosquats|Results state their source and confidence; active probes stay within authorization|Integration
APP|2|Y|Run non-destructive DAST (passive baseline) on authorized websites|Seeded passive issues on a vulnerable test app are found; no active attack requests are sent|Scanner integration, traffic capture
APP|5|N|Run active web and API tests under separate explicit authorization|Active profile cannot start without a time-boxed authorization record|Security, integration
SRC|2|Y|Connect a repository provider with least privilege (MVP: GitHub App, proposed)|Only selected repositories are readable; tokens are short-lived and never logged|Integration, secret-leak test
SRC|2|Y|Run SAST, secret and dependency scans on a commit|Seeded flaw, fake secret and vulnerable package are reported; secret value is masked|Scanner integration
SRC|5|N|Scan pull requests, enforce licence policy and check CI configuration|A new finding on a PR is reported once on that PR|Integration
SRC|6|N|Support GitLab, Azure DevOps and Bitbucket|Each provider passes the same connector contract tests|Contract tests
FILE|3|Y|Enrol an agent with a one-time token and a device certificate|Token cannot be reused; a revoked certificate is rejected at the next request|Agent, security
FILE|3|Y|Monitor configured directories and record SHA-256, size, mode and owner|Create, modify, delete and permission changes appear as events|Agent tests on Windows and Linux
FILE|3|Y|Buffer events offline and deliver them exactly once in effect|After disconnection all events arrive; replays are ignored; gaps are flagged|Agent, fault injection
FILE|3|Y|Reconcile periodically and after watcher overflow|A change missed by the watcher is found by the next reconciliation|Agent
FILE|3|Y|Report heartbeat and detect agent silence or tampering signals|Missed heartbeats mark coverage stale and alert|Integration
FILE|3|Y|Version trusted baselines from a verified deployment or explicit approval|A baseline cannot become trusted without an approver or verified artifact; history is immutable|Unit, integration
FILE|3|Y|Classify changes as approved, unexpected, suspicious or confirmed malicious|Hash difference alone never yields suspicious or malicious|Unit (decision table)
FILE|6|N|Update agents with signed packages|An unsigned, downgraded or wrong-key package is refused|Agent security
MAL|5|N|Analyse submitted files with ClamAV and YARA in isolation|EICAR is detected; no analysed file is executed on the API host|Scanner integration, security
MAL|5|N|Flag suspicious scripts, web shells and encoded payloads with stated confidence|Test corpus results include rule ID and matched evidence|Corpus tests
MAL|5|N|Check file reputation and support isolated sandbox analysis where available|Source and time of each verdict are recorded; unsupported types are stated|Integration
INF|5|N|Assess Linux and Windows server configuration and packages|Seeded weaknesses are reported; collection is read-only|Integration
INF|6|N|Assess cloud accounts, containers and Kubernetes with read-only access|Write calls are denied by the granted policy|Integration, IAM policy test
INF|5|N|Detect exposed ports, firewall, SSH, service, configuration drift and public storage issues|Seeded changes are reported against the previous snapshot|Integration
DB|5|N|Assess PostgreSQL, SQL Server and MySQL configuration from metadata|No user table rows are read|Integration with query log check
DEP|4|Y|Receive build provenance and artifact manifest from CI (MVP: GitHub Actions, proposed)|Unsigned or wrong-identity provenance is rejected|Contract, security
DEP|4|Y|Record deployments and approvals|A deployment links one artifact digest, one environment and an approver|API, integration
DEP|4|Y|Compare production files with the approved artifact manifest|Matching, modified, missing and extra files are each reported; declared mutable paths are listed separately|Unit, E2E
DEP|4|Y|Flag deployments with no approval or unknown artifact|Unknown digest raises a finding|Integration
DEP|6|N|Support GitLab CI, Jenkins and Azure DevOps provenance|Each passes the same provenance contract tests|Contract tests
DEP|6|N|Verify container image digests and signatures against releases|A running digest absent from releases raises a finding|Integration
MON|5|N|Run scheduled scans|A schedule creates exactly one job per occurrence|Integration
MON|3|Y|Process events with retry, idempotency and dead-lettering|A poison message reaches the DLQ with alert; redelivery has no duplicate effect|Fault injection
MON|5|N|Notify on newly published vulnerabilities affecting known components|A new advisory matching an inventoried package creates one finding|Integration
MON|5|N|Ingest security events from approved sources|Events are authenticated, tenant-bound and deduplicated|Contract, security
NOTIF|3|Y|Alert members in-app and by email|An unexpected change produces one alert to subscribed members|Integration, E2E
RISK|2|Y|Score findings and assets with a versioned, explainable model|Every score lists its factors, weights and model version|Unit
RISK|2|Y|Show coverage and freshness separately from risk|Unassessed or stale assets show Not assessed or Stale, never a good score|Unit, component
RISK|2|N|Refresh vulnerability intelligence (CVSS, EPSS, known exploitation)|Scores record the data date; stale data is flagged|Integration
AI|5|Y|Investigate a change using authorized read-only tools|The AI can retrieve only data the requesting user may read, in that tenant|Authorization, prompt injection
AI|5|Y|Cite evidence and separate facts, hypotheses, recommendations and unknowns|Claims with non-resolving references are rejected before display|Unit, evaluation set
AI|5|Y|Redact secrets and enforce token and request budgets|Seeded secrets never reach the provider; over-budget runs stop cleanly|Security, unit
AI|5|N|Answer natural-language security queries and draft executive and technical reports|Every figure and claim resolves to evidence or is listed as unknown|Evaluation set
INC|5|Y|Create incidents with severity, findings, evidence, assignee and timeline|The integrity test scenario produces one incident with ordered timeline|E2E
INC|5|Y|Require approval for response actions and verify the outcome|No action is marked resolved until a new observation confirms the state (MVP: a person performs the fix)|Integration, E2E
INC|5|N|Classify incidents and produce post-incident reports|Report includes timeline, evidence, actions and open unknowns|Snapshot test
CMP|6|N|Export posture, finding, integrity, incident, coverage and audit reports|Report states scope, time, coverage and makes no certification claim|Snapshot tests
INT|6|N|Send signed outbound webhooks with retry|Receiver can verify signature and timestamp; replay window is enforced|Contract, security
BILL|6|N|Meter usage and enforce plan limits (plans and prices undecided)|Limits block new work without deleting data|Integration
"""

NFR = """
SEC|TLS 1.2+ in transit and encryption at rest for database, objects and backups|Configuration scan shows no plaintext endpoint or unencrypted store|IaC policy test
SEC|Secrets live only in a secrets manager; none in code, logs, messages or AI prompts|Secret scan and log canary tests are clean|CI, security
SEC|Scanner egress cannot reach private, link-local or metadata addresses, including after DNS rebinding|All SSRF corpus targets are blocked|Security
ISO|One tenant cannot exhaust shared scan capacity|With one tenant flooding, another tenant's job starts within the queue target|Load
PERF|API reads p95 under 500 ms at 100 concurrent users (proposed)|Load test meets threshold|Performance
PERF|Agent event visible in UI within 60 s p95 when connected (proposed)|Timed E2E under load meets threshold|Performance
PERF|Agent idle CPU under 2 percent and memory under 150 MB on 50,000 files (proposed)|Soak test meets threshold|Agent performance
SCALE|10,000 assets per tenant and 200 file events per second platform-wide (proposed)|Load test without loss or DLQ growth|Performance
AVAIL|99.5 percent monthly API availability at MVP (proposed)|SLI dashboard and alert exist|Operational review
DR|RPO 15 minutes and RTO 4 hours (proposed)|Timed restore drill meets both|Restore test
OBS|Logs, metrics and traces share a correlation ID across API, queue and worker|One scan can be followed end to end|Integration
A11Y|WCAG 2.2 AA for primary journeys|No serious automated violations; keyboard walkthrough passes|Automated and manual
MAINT|Module boundaries are enforced automatically|A forbidden reference fails the build|Architecture tests
"""

def rows(raw): return [l.split("|") for l in raw.strip().splitlines()]
n={}; frs=[]
for c,ph,m,t,ac,ts in rows(RAW):
    n[c]=n.get(c,0)+1
    frs.append((f"FR-{c}-{n[c]:03}",c,ph,m,t,ac,ts))
n={}; nfrs=[]
for c,t,ac,ts in rows(NFR):
    n[c]=n.get(c,0)+1
    nfrs.append((f"NFR-{c}-{n[c]:03}",t,ac,ts))
prd_of={c:p for p,(_,cs) in PRD.items() for c in cs}
assert all(f[1] in prd_of for f in frs)
acid={f[0]:f"AC-{i:03}" for i,f in enumerate(frs+[(x[0],) for x in nfrs],1)}
def write(rel,lines): (ROOT/rel).write_text("\n".join(lines)+"\n",encoding="utf-8",newline="\n")

out=["# Functional Requirements","","Source: the master prompt. Text marked *proposed* is a suggestion awaiting approval. Phase = roadmap phase. MVP = needed for the 25-step workflow."]
for p,(title,cs) in PRD.items():
    out+=["",f"## {p} {title}","","| ID | Requirement | Phase | MVP |","|---|---|---|---|"]
    out+=[f"| {f[0]} | {f[4]} | {f[2]} | {f[3]} |" for f in frs if f[1] in cs]
write("01-product/04-functional-requirements.md",out)

write("01-product/05-non-functional-requirements.md",["# Non-Functional Requirements","","Numeric thresholds marked *proposed* are not in the master prompt. Approve or change them (CL-12).","","| ID | Requirement |","|---|---|"]+[f"| {x[0]} | {x[1]} |" for x in nfrs])

write("01-product/07-acceptance-criteria.md",["# Acceptance Criteria","","| AC | Requirement | Criterion |","|---|---|---|"]+[f"| {acid[f[0]]} | {f[0]} | {f[5]} |" for f in frs]+[f"| {acid[x[0]]} | {x[0]} | {x[2]} |" for x in nfrs])

T="IAM-001:07 IAM-002:07 IAM-003:07 IAM-004:08 IAM-005:08 ORG-001:09 ORG-002:09 ORG-003:10 ORG-004:04 ORG-005:09 AUD-001:11 ASSET-001:12,P1-14 ASSET-004:12 ASSET-006:14"
TASK={"FR-"+a:"P1-"+b for a,b in (p.split(":") for p in T.split())}
TASK.update({"FR-FILE-001":"P3-01","FR-FILE-002":"P3-02","FR-FILE-003":"P3-03","FR-FILE-004":"P3-05","FR-FILE-005":"P3-05","FR-FILE-006":"P3-06","FR-FILE-007":"P3-07","FR-MON-002":"P3-04","FR-NOTIF-001":"P3-08"})
# Only for tests that were run. Update the date when the suites are run again; the counts are in the tracker.
RUN="30 Dec 2026"
RESULT={"FR-"+a:f"Passed locally {RUN} ({b})" for a,b in (p.split(":") for p in ("IAM-001:Identity.Tests IAM-002:Identity.Tests IAM-003:Identity.Tests IAM-004:Identity.Tests IAM-005:Identity.Tests "
  "ORG-001:Access.Tests ORG-002:Access.Tests ORG-003:Access.Tests ORG-004:Database.Tests ORG-005:Access.Tests AUD-001:Access.Tests ASSET-001:Assets.Tests ASSET-004:Assets.Tests ASSET-006:Assets.Tests "
  "FILE-001:FileIntegrity.Tests FILE-002:FileIntegrity.Tests FILE-003:FileIntegrity.Tests FILE-004:FileIntegrity.Tests FILE-005:FileIntegrity.Tests FILE-006:FileIntegrity.Tests FILE-007:FileIntegrity.Tests "
  "MON-002:FileIntegrity.Tests,Messaging.Tests NOTIF-001:FileIntegrity.Tests").split())}
RESULT.update({"NFR-MAINT-001":f"Passed locally {RUN} (Architecture.Tests)","NFR-A11Y-001":f"Automated part passed locally {RUN} (Browser.Tests); no manual screen reader check"})
TASK.update({"NFR-MAINT-001":"P1-01","NFR-SEC-002":"P1-03","NFR-OBS-001":"P1-05","NFR-A11Y-001":"P1-13"})
def spec(code,ph):
    if ph=="1": return "002" if code=="ASSET" else "001"
    return {"ASSET":"002","DOM":"003","APP":"004","SCAN":"004","RISK":"004","FILE":"005","MON":"005","NOTIF":"005","MAL":"005","SRC":"006","DEP":"007","GRAPH":"007","AI":"008","INF":"009","DB":"010","INC":"011"}.get(code,"012")
out=["# Requirement-to-Test Traceability Matrix","","Chain: PRD → requirement → specification → task → test case → result. Task IDs exist for Phases 1 and 3 (specs 001, 002 and 005); rows marked later get tasks when their specification is written. Results are recorded only for tests that were actually run.","","| PRD | Requirement | AC | Spec | Task | Test case | Test strategy | Result |","|---|---|---|---|---|---|---|---|"]
out+=[f"| {prd_of[f[1]]} | {f[0]} | {acid[f[0]]} | {spec(f[1],f[2])} | {TASK.get(f[0],'later')} | TC-{f[0][3:]} | {f[6]} | {RESULT.get(f[0],'Not run')} |" for f in frs]
out+=[f"| all | {x[0]} | {acid[x[0]]} | cross-cutting | {TASK.get(x[0],'later')} | TC-{x[0][4:]} | {x[3]} | {RESULT.get(x[0],'Not run')} |" for x in nfrs]
write("06-implementation/06-traceability-matrix.md",out)
print(len(frs),"FR",len(nfrs),"NFR",sum(f[3]=="Y" for f in frs),"MVP")
