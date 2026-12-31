# Scanner Orchestration

## Adapter contract
```csharp
public interface IScannerAdapter
{
    ScannerDescriptor Descriptor { get; }          // key, version, image digest, target kinds
    Task<HealthResult> CheckHealthAsync(CancellationToken ct);
    ExecutionSpec Plan(ScanContext context);        // image, args (array, never a shell string), limits, egress allow-list
    Task<NormalizedResult> ParseAsync(RawOutput output, CancellationToken ct);
}
```
`ScanContext`: tenant, asset, scan, authorization, canonical target, profile. `NormalizedResult`: tenant, asset, scan ID, scanner name and version, status, start, end, findings, evidence references, coverage, warnings, errors.

## Lifecycle
```mermaid
stateDiagram-v2
  [*] --> Requested
  Requested --> Rejected: no valid authorization
  Requested --> Queued
  Queued --> Running: re-check authorization
  Running --> Parsing
  Running --> Failed: timeout, limit, error
  Parsing --> Completed
  Parsing --> Partial: some checks skipped
  Parsing --> Failed
  Queued --> Cancelled
  Failed --> Queued: retryable, max 3
```

## Isolation (ADR-006)
One disposable sandbox per execution with a microVM or gVisor-class boundary; non-root; read-only root; no service account or instance role; CPU, memory, disk, process and time limits. Workers never mount the host container socket. All egress goes through a proxy that resolves the name, rejects private, loopback, link-local, metadata and platform ranges (IPv4 and IPv6), and connects to the validated IP; redirects are re-validated. Source scans have no network after checkout. Raw output is untrusted and size-capped.

## Fairness
Per-tenant concurrency limits and weighted round-robin dispatch; queues per workload class.

## Tools and licence constraints
| Tool | Use | Phase | Note |
|---|---|---|---|
| OWASP ZAP | DAST baseline | 2 | Apache-2.0 |
| Semgrep CE or Opengrep | SAST engine | 2 | Engine LGPL-2.1. Semgrep-maintained rules may not be used in a SaaS; use own or suitably licensed rules (CL-06) |
| Gitleaks | Secrets | 2 | Verify licence of pinned version |
| OSV-Scanner | Dependencies | 2 | Verify licence of pinned version |
| Trivy | Images, IaC | 5–6 | Compromised releases in March 2026 (CVE-2026-33634); pin by digest and verify signatures |
| ClamAV, YARA | Malware | 5 | ClamAV is GPL-2.0: keep server-side as a separate process, do not bundle in the agent; legal review |
| Prowler, Checkov | Cloud, IaC | 6 | Verify at adoption |
| CodeQL | Excluded | — | Free terms do not cover private customer code in a service like this (ADR-005) |

This is not legal advice; counsel should confirm every row, including rule and vulnerability-data licences.

## Supply chain for scanners
Images mirrored to a private registry, referenced by digest, signature verified, upgraded only after golden-file tests, never `latest`.
