# Acceptance Criteria

| AC | Requirement | Criterion |
|---|---|---|
| AC-001 | FR-IAM-001 | Unverified accounts cannot create workspaces; verification links are single-use and expire |
| AC-002 | FR-IAM-002 | A revoked session is rejected on its next request |
| AC-003 | FR-IAM-003 | Reuse of a rotated token revokes the whole token family and writes an audit event |
| AC-004 | FR-IAM-004 | Privileged roles cannot act without MFA; each recovery code works once |
| AC-005 | FR-IAM-005 | Responses are identical for known and unknown addresses; reset revokes sessions |
| AC-006 | FR-IAM-006 | A valid assertion signs in a linked member; issuer and audience mismatches are rejected |
| AC-007 | FR-ORG-001 | Creator becomes Owner; both kinds are tenants with identical isolation |
| AC-008 | FR-ORG-002 | Invitation is single-use, expiring and bound to the invited email |
| AC-009 | FR-ORG-003 | Each role/permission pair in the matrix is allowed or denied exactly as listed |
| AC-010 | FR-ORG-004 | Tenant B receives 404 for every tenant A resource; SQL without tenant context returns zero rows |
| AC-011 | FR-ORG-005 | Changes are permission checked and audited |
| AC-012 | FR-ORG-006 | Usage totals reconcile with source records |
| AC-013 | FR-AUD-001 | Application database role cannot update or delete audit rows; hash chain verifies |
| AC-014 | FR-ASSET-001 | All asset types in the inventory can be created, filtered and archived |
| AC-015 | FR-ASSET-002 | Invalid rows are reported per line and no partial duplicate is created |
| AC-016 | FR-ASSET-003 | No scan can be queued against an unverified or expired target |
| AC-017 | FR-ASSET-004 | A second asset with the same canonical identifier is rejected; changes are listed in history |
| AC-018 | FR-ASSET-005 | Discovery never emits probes outside the authorized scope |
| AC-019 | FR-ASSET-006 | Every figure matches a query of tenant data; empty tenants show empty states |
| AC-020 | FR-GRAPH-001 | A changed file can be traced to its deployment and commit, or the missing link is named |
| AC-021 | FR-SCAN-001 | Unhealthy scanners receive no jobs; every execution records scanner version and digest |
| AC-022 | FR-SCAN-002 | Timeout or resource breach ends the job as failed with no success claim; duplicate messages create one execution |
| AC-023 | FR-SCAN-003 | Rescanning an unchanged target creates no duplicate finding and updates last-seen |
| AC-024 | FR-SCAN-004 | Skipped, failed and unsupported checks are visible and never counted as passed |
| AC-025 | FR-DOM-001 | Seeded misconfigurations on a test domain are reported with evidence |
| AC-026 | FR-DOM-002 | A changed record or threshold breach raises one notification |
| AC-027 | FR-DOM-003 | Results state their source and confidence; active probes stay within authorization |
| AC-028 | FR-APP-001 | Seeded passive issues on a vulnerable test app are found; no active attack requests are sent |
| AC-029 | FR-APP-002 | Active profile cannot start without a time-boxed authorization record |
| AC-030 | FR-SRC-001 | Only selected repositories are readable; tokens are short-lived and never logged |
| AC-031 | FR-SRC-002 | Seeded flaw, fake secret and vulnerable package are reported; secret value is masked |
| AC-032 | FR-SRC-003 | A new finding on a PR is reported once on that PR |
| AC-033 | FR-SRC-004 | Each provider passes the same connector contract tests |
| AC-034 | FR-FILE-001 | Token cannot be reused; a revoked certificate is rejected at the next request |
| AC-035 | FR-FILE-002 | Create, modify, delete and permission changes appear as events |
| AC-036 | FR-FILE-003 | After disconnection all events arrive; replays are ignored; gaps are flagged |
| AC-037 | FR-FILE-004 | A change missed by the watcher is found by the next reconciliation |
| AC-038 | FR-FILE-005 | Missed heartbeats mark coverage stale and alert |
| AC-039 | FR-FILE-006 | A baseline cannot become trusted without an approver or verified artifact; history is immutable |
| AC-040 | FR-FILE-007 | Hash difference alone never yields suspicious or malicious |
| AC-041 | FR-FILE-008 | An unsigned, downgraded or wrong-key package is refused |
| AC-042 | FR-MAL-001 | EICAR is detected; no analysed file is executed on the API host |
| AC-043 | FR-MAL-002 | Test corpus results include rule ID and matched evidence |
| AC-044 | FR-MAL-003 | Source and time of each verdict are recorded; unsupported types are stated |
| AC-045 | FR-INF-001 | Seeded weaknesses are reported; collection is read-only |
| AC-046 | FR-INF-002 | Write calls are denied by the granted policy |
| AC-047 | FR-INF-003 | Seeded changes are reported against the previous snapshot |
| AC-048 | FR-DB-001 | No user table rows are read |
| AC-049 | FR-DEP-001 | Unsigned or wrong-identity provenance is rejected |
| AC-050 | FR-DEP-002 | A deployment links one artifact digest, one environment and an approver |
| AC-051 | FR-DEP-003 | Matching, modified, missing and extra files are each reported; declared mutable paths are listed separately |
| AC-052 | FR-DEP-004 | Unknown digest raises a finding |
| AC-053 | FR-DEP-005 | Each passes the same provenance contract tests |
| AC-054 | FR-DEP-006 | A running digest absent from releases raises a finding |
| AC-055 | FR-MON-001 | A schedule creates exactly one job per occurrence |
| AC-056 | FR-MON-002 | A poison message reaches the DLQ with alert; redelivery has no duplicate effect |
| AC-057 | FR-MON-003 | A new advisory matching an inventoried package creates one finding |
| AC-058 | FR-MON-004 | Events are authenticated, tenant-bound and deduplicated |
| AC-059 | FR-NOTIF-001 | An unexpected change produces one alert to subscribed members |
| AC-060 | FR-RISK-001 | Every score lists its factors, weights and model version |
| AC-061 | FR-RISK-002 | Unassessed or stale assets show Not assessed or Stale, never a good score |
| AC-062 | FR-RISK-003 | Scores record the data date; stale data is flagged |
| AC-063 | FR-AI-001 | The AI can retrieve only data the requesting user may read, in that tenant |
| AC-064 | FR-AI-002 | Claims with non-resolving references are rejected before display |
| AC-065 | FR-AI-003 | Seeded secrets never reach the provider; over-budget runs stop cleanly |
| AC-066 | FR-AI-004 | Every figure and claim resolves to evidence or is listed as unknown |
| AC-067 | FR-INC-001 | The integrity test scenario produces one incident with ordered timeline |
| AC-068 | FR-INC-002 | No action is marked resolved until a new observation confirms the state (MVP: a person performs the fix) |
| AC-069 | FR-INC-003 | Report includes timeline, evidence, actions and open unknowns |
| AC-070 | FR-CMP-001 | Report states scope, time, coverage and makes no certification claim |
| AC-071 | FR-INT-001 | Receiver can verify signature and timestamp; replay window is enforced |
| AC-072 | FR-BILL-001 | Limits block new work without deleting data |
| AC-073 | NFR-SEC-001 | Configuration scan shows no plaintext endpoint or unencrypted store |
| AC-074 | NFR-SEC-002 | Secret scan and log canary tests are clean |
| AC-075 | NFR-SEC-003 | All SSRF corpus targets are blocked |
| AC-076 | NFR-ISO-001 | With one tenant flooding, another tenant's job starts within the queue target |
| AC-077 | NFR-PERF-001 | Load test meets threshold |
| AC-078 | NFR-PERF-002 | Timed E2E under load meets threshold |
| AC-079 | NFR-PERF-003 | Soak test meets threshold |
| AC-080 | NFR-SCALE-001 | Load test without loss or DLQ growth |
| AC-081 | NFR-AVAIL-001 | SLI dashboard and alert exist |
| AC-082 | NFR-DR-001 | Timed restore drill meets both |
| AC-083 | NFR-OBS-001 | One scan can be followed end to end |
| AC-084 | NFR-A11Y-001 | No serious automated violations; keyboard walkthrough passes |
| AC-085 | NFR-MAINT-001 | A forbidden reference fails the build |
