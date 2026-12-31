# Frontend Architecture and Design System

Angular standalone components, lazy feature routes, signals for view state, Reactive Forms (`FormGroup` for complex forms), Tailwind, ng-zorro for tables/forms/modals, Lucide icons. Version: see ADR-001.

## Structure
`core/` (authentication, authorization, interceptors, guards, tenant-context), `shared/` (components, directives, pipes), `layouts/` (dashboard, authentication), `features/<area>/` as listed in the master prompt.

- API client and types are generated from OpenAPI; no hand-written duplicates.
- Access token in memory; refresh token in a `Secure; HttpOnly; SameSite=Strict` cookie with CSRF protection.
- Permission directive hides actions; the server still enforces.
- Changing tenant clears all cached state.
- Strict CSP; no `innerHTML` for scanner, file or AI content.

## Navigation and screens
| Menu | Main screens | Phase |
|---|---|---|
| Dashboard | Attention list, coverage and freshness, open findings | 1 |
| Asset Inventory | List, detail with relationships and history, register, verify | 1–2 |
| Domain / Application / Source Code Security | Targets, authorize and run scan, progress, findings | 2 |
| File Integrity | Agents, enrol, directories, baselines, change timeline, diff metadata | 3 |
| Deployment Security | Releases, approvals, comparison result | 4 |
| Continuous Monitoring, Risk, Incidents, AI Analyst | Schedules, factors, incident workspace, investigation | 3–5 |
| Malware, Infrastructure, Database | Added when delivered; hidden until then | 5 |
| Reports, Integrations, Organization Settings | Members, roles, audit log | 1, 6 |

No menu item or button ships before it works.

## Wireframes
```text
+----------+----------------------------------------------+
| Sidebar  | Workspace ▾        Search        Alerts  User |
|          +----------------------------------------------+
| Menu     | Title                          [Primary action]|
|          | Filters                                       |
|          | Table: severity | asset | title | age | status|
|          | Pager                                         |
+----------+----------------------------------------------+

Change detail:
[path] [classification + reason]
Trusted hash | Current hash | When | Agent freshness
Deployment comparison: approved artifact / no explaining release
Timeline                      | Evidence and related findings
[Create incident] [Approve change (reason required)]
```

## Design tokens
| Token | Light | Dark |
|---|---|---|
| surface / text | #FFFFFF / #101828 | #0F1420 / #E6E9EF |
| border | #D0D5DD | #2A3242 |
| primary | #175CD3 | #6EA8FE |
| critical / high / medium / low | #B42318 / #C4320A / #93690A / #175CD3 | #FF8A80 / #FFAB70 / #E9C46A / #6EA8FE |

Spacing 4 px scale; radius 6 px; one sans-serif face and a monospace face for hashes; no gradients. Contrast is to be verified in Phase 1. Severity always shows text and icon, never colour alone.

## States
Loading: skeleton matching layout. Empty: what is missing and the one next action. Error: plain message, correlation ID, retry. Stale or partial data: banner with last assessed time. "Not assessed" is a distinct state, never zero or green.

## Responsive and accessibility
Sidebar collapses below 1024 px; tables become labelled rows below 640 px. WCAG 2.2 AA: keyboard order, visible focus, labels, live regions for scan progress, table alternative for the relationship graph.
