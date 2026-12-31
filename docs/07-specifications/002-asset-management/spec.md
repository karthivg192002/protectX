# Spec 002: Asset Management
Status: Draft. Phase 1: FR-ASSET-001, 004, 006. Phase 2: FR-ASSET-002, 003. Later: FR-ASSET-005, FR-GRAPH-001.

## User stories
- I register what I own, mark its criticality, and find it quickly.
- I see how an asset changed and who changed it.
- I am stopped from creating the same asset twice.

## Types
domain, subdomain, ip_address, website, web_application, api, repository, server, cloud_resource, container, database, deployment_environment, monitored_directory.

## Canonical identifier (duplicate key)
One per organization, type and identifier. The text is only read, never looked up.

| Type | Canonical form | Refused |
|---|---|---|
| domain, subdomain | Lower-case punycode without the final dot. At least 2 labels, subdomain 3 | URLs, wildcards, IP addresses |
| ip_address | One address in its usual short form; IPv4 inside IPv6 becomes IPv4 | Ranges, zones, octal or hex forms |
| website, web_application, api | http or https, host, port unless it is the default, path without final slash | User name, password, `?` and `#` parts |
| repository | `host/owner/name` in lower case, from a web, ssh or `git@host:` address, without `.git` | User name or token in the address |
| server | Host name or IP address, until an agent binds | |
| all others | The text as entered, without outer spaces. Case is kept | Invisible characters |

At most 500 characters. The same name as `domain` and as `subdomain` counts as two assets; so does one address as `website` and as `web_application`.

## Rules
Criticality 1–5, default 3. Classification is optional: public, internal, confidential, restricted (CL-19). Up to 20 tags of 50 characters; case is ignored. Type and identifier never change. Archive, never hard delete; an archived asset keeps its identifier and can be restored. Registering does **not** permit scanning.

## Database
assets, asset_tags, asset_tag_mappings, asset_history. `asset_domains` comes with ownership verification and `asset_servers` with the agent, because until then they would only repeat the identifier (CL-19).

## API and UI
/assets endpoints in contracts; list with filters (type, criticality, status, tag), detail with history, create and edit form, archive confirmation built into the page.

## Security
Permission and tenant checks; identifiers validated and never fetched in Phase 1 (no SSRF surface yet).

## Test cases
TC-ASSET-001, 004, 006, plus: unicode look-alike domains, concurrent duplicate creation, stale If-Match, cross-tenant ID, Viewer write attempt.

## Tasks
P1-12, P1-14.
