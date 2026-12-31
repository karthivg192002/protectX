# AI Security Intelligence

```mermaid
flowchart LR
  U[User question] --> O[Orchestrator] --> P[Policy: budget, permissions]
  O --> T[Typed read-only tools] --> A[Application services as the user]
  T --> RED[Redaction] --> L[IAiProvider]
  L --> O --> V[Schema and citation validator] --> R[Result]
  O --> LOG[(Steps, usage, audit)]
```

## Rules
- Provider behind `IAiProvider` (chat with tools, structured output, token usage). No provider types outside the adapter.
- No database, shell, network or write tools. Tools: `get_change`, `get_baseline`, `list_deployments`, `get_commit`, `list_findings`, `get_timeline`, `list_relationships`.
- Tool results carry tenant from the server context, never from model arguments.
- Prompts are versioned files; each result records model and prompt version.

## Output schema
`verifiedFacts[] {text, evidenceRefs[]}`, `hypotheses[] {text, confidence, supportingRefs[], contradictingRefs[]}`, `recommendations[]`, `unknowns[]`.

The validator checks every reference resolves and belongs to the tenant and was retrieved in this investigation. A resolving reference does not prove the sentence is true, so facts that are comparisons (hashes, times, approvals) are rendered from data by code, and the model only narrates around them.

## Prompt injection
File names, commit messages, logs and scanner text are delimited as untrusted data. Because tools are read-only and tenant-bound and output is rendered as plain text without auto-loaded links or images, a successful injection is limited to misleading prose, which labels and citations help a person catch.

## Data handling
Off by default until the tenant enables it. No source code or file contents are sent without a separate opt-in. Provider must contractually exclude training on the data and meet residency requirements (CL-05).

## Without AI
The deterministic timeline and comparison work if the provider is down or AI is disabled.
