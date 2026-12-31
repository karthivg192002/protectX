# ER Diagrams

Each T entity belongs to `organizations`; those edges are omitted for readability.

## Identity

```mermaid
erDiagram
  users ||--o{ user_mfa_methods : user_id
  users ||--o{ user_recovery_codes : user_id
  users ||--o{ user_sessions : user_id
  users ||--o{ user_tokens : user_id
  users |o--o{ auth_events : user_id
  users ||--o{ sign_in_failures : user_id
  users ||--o{ platform_operators : user_id
  users |o--o{ platform_audit_events : actor_id
  users |o--o{ platform_audit_events : target_user_id
  user_sessions ||--o{ refresh_tokens : session_id
  refresh_tokens |o--o{ refresh_tokens : replaced_by_id
  users ||--o{ organization_members : user_id
  roles ||--o{ invitations : role_id
  roles ||--o{ role_permissions : role_id
  permissions ||--o{ role_permissions : permission_id
  organization_members ||--o{ member_roles : member_id
  roles ||--o{ member_roles : role_id
  plans ||--o{ subscriptions : plan_id
  organizations
  usage_records
```

## Assets

```mermaid
erDiagram
  assets ||--o{ asset_domains : asset_id
  assets |o--o{ asset_domains : parent_asset_id
  assets ||--o{ asset_websites : asset_id
  assets |o--o{ asset_websites : domain_asset_id
  assets ||--o{ asset_repositories : asset_id
  assets ||--o{ asset_servers : asset_id
  assets ||--o{ asset_databases : asset_id
  assets ||--o{ asset_cloud_resources : asset_id
  assets ||--o{ asset_relationships : from_asset_id
  assets ||--o{ asset_relationships : to_asset_id
  assets ||--o{ asset_ownership_verifications : asset_id
  assets ||--o{ asset_tag_mappings : asset_id
  asset_tags ||--o{ asset_tag_mappings : tag_id
  assets ||--o{ asset_history : asset_id
  users |o--o{ asset_history : actor_id
```

## Scanning

```mermaid
erDiagram
  scan_profiles ||--o{ scan_policies : profile_id
  assets ||--o{ scan_authorizations : asset_id
  scan_profiles ||--o{ scan_authorizations : profile_id
  users ||--o{ scan_authorizations : granted_by
  assets ||--o{ scan_jobs : asset_id
  scan_profiles ||--o{ scan_jobs : profile_id
  scan_authorizations |o--o{ scan_jobs : authorization_id
  users |o--o{ scan_jobs : requested_by
  scan_jobs ||--o{ scan_executions : job_id
  scanner_registry ||--o{ scan_executions : scanner_id
  scan_executions ||--o{ scan_execution_events : execution_id
  assets ||--o{ scan_schedules : asset_id
  scan_profiles ||--o{ scan_schedules : profile_id
  scan_executions ||--o{ scan_coverage_records : execution_id
  assets ||--o{ scan_coverage_records : asset_id
```

## Findings

```mermaid
erDiagram
  assets ||--o{ security_findings : asset_id
  vulnerability_catalog |o--o{ security_findings : vulnerability_id
  security_findings ||--o{ finding_fingerprints : finding_id
  security_findings ||--o{ finding_evidence : finding_id
  scan_executions |o--o{ finding_evidence : execution_id
  security_findings ||--o{ finding_history : finding_id
  users |o--o{ finding_history : actor_id
  security_findings ||--o{ finding_remediations : finding_id
  scan_executions |o--o{ finding_remediations : verified_by_execution_id
  security_findings ||--o{ finding_relationships : from_finding_id
  security_findings ||--o{ finding_relationships : to_finding_id
```

## Integrity

```mermaid
erDiagram
  assets ||--o{ agent_enrollment_tokens : asset_id
  users ||--o{ agent_enrollment_tokens : created_by
  assets ||--o{ agents : asset_id
  agents ||--o{ agent_certificates : agent_id
  agents ||--o{ agent_event_batches : agent_id
  agents ||--o{ monitored_directories : agent_id
  monitored_directories ||--o{ monitored_files : directory_id
  monitored_directories ||--o{ integrity_baselines : directory_id
  users ||--o{ integrity_baselines : approved_by
  integrity_baselines ||--o{ integrity_baseline_files : baseline_id
  agents ||--o{ file_change_events : agent_id
  monitored_directories ||--o{ file_change_events : directory_id
  users |o--o{ file_change_events : decided_by
  file_change_events ||--o{ file_approvals : change_id
  monitored_directories ||--o{ file_approvals : directory_id
  users ||--o{ file_approvals : approved_by
  malware_signatures ||--o{ malware_scan_results : signature_set_id
```

## Source and deployments

```mermaid
erDiagram
  git_connections ||--o{ repositories : connection_id
  assets ||--o{ repositories : asset_id
  repositories ||--o{ repository_commits : repository_id
  repositories ||--o{ builds : repository_id
  repository_commits ||--o{ builds : commit_id
  builds ||--o{ build_artifacts : build_id
  assets ||--o{ deployment_environments : application_asset_id
  deployment_environments ||--o{ deployments : environment_id
  build_artifacts |o--o{ deployments : artifact_id
  assets |o--o{ deployments : server_asset_id
  deployments ||--o{ deployment_approvals : deployment_id
  users ||--o{ deployment_approvals : approver_id
  build_artifacts ||--o{ deployment_files : artifact_id
  deployments ||--o{ deployment_integrity_checks : deployment_id
  monitored_directories ||--o{ deployment_integrity_checks : directory_id
```

## Infrastructure

```mermaid
erDiagram
  cloud_connections ||--o{ cloud_resources : connection_id
  assets |o--o{ cloud_resources : asset_id
  scan_executions ||--o{ infrastructure_scans : execution_id
  assets ||--o{ infrastructure_scans : target_asset_id
  security_findings ||--o{ infrastructure_findings : finding_id
  infrastructure_scans ||--o{ infrastructure_findings : scan_id
  assets ||--o{ database_connections : asset_id
  database_connections ||--o{ database_assessments : connection_id
  scan_executions ||--o{ database_assessments : execution_id
  assets ||--o{ configuration_snapshots : asset_id
```

## Intelligence and incidents

```mermaid
erDiagram
  risk_assessments ||--o{ risk_factors : assessment_id
  users |o--o{ incidents : assignee_id
  incidents ||--o{ incident_findings : incident_id
  security_findings ||--o{ incident_findings : finding_id
  incidents ||--o{ incident_events : incident_id
  incidents ||--o{ incident_actions : incident_id
  users ||--o{ incident_actions : requested_by
  users |o--o{ incident_actions : approved_by
  incidents |o--o{ ai_investigations : incident_id
  users ||--o{ ai_investigations : requested_by
  ai_investigations ||--o{ ai_investigation_steps : investigation_id
  ai_investigations ||--o{ ai_model_usage : investigation_id
  risk_score_history
```

## Integrations, audit and messaging

```mermaid
erDiagram
  integrations ||--o{ integration_credentials : integration_id
  users ||--o{ notifications : user_id
  users ||--o{ notification_preferences : user_id
  webhook_endpoints ||--o{ webhook_deliveries : endpoint_id
  audit_logs
  outbox_messages
  inbox_messages
  idempotency_keys
```
