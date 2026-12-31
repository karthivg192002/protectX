#!/usr/bin/env python3
"""Source of truth for the logical model. Run: python3 tools/gen_database.py
Table line: name|G or T|columns|unique|extra index|phase
Column: name or name:type ; 'x>table' = FK (uuid) ; trailing ? = nullable."""
import pathlib,re
ROOT=pathlib.Path(__file__).resolve().parent.parent/"docs/03-database"
DOMAINS={}
def d(name,raw): DOMAINS[name]=[l.split("|") for l in raw.strip().splitlines()]

d("Identity",r"""
users|G|email:citext,display_name,password_hash?,email_verified_at:timestamptz?,status,security_stamp,failed_login_count:int,locked_until:timestamptz?|email||1
user_mfa_methods|G|user_id>users,type,secret_enc:bytea?,pending_secret_enc:bytea?,confirmed_at:timestamptz?,last_used_step:bigint?|user_id,type||1
user_recovery_codes|G|user_id>users,code_hash:bytea,used_at:timestamptz?|user_id,code_hash||1
user_sessions|G|user_id>users,device,ip:inet,expires_at:timestamptz,revoked_at:timestamptz?,mfa_verified_at:timestamptz?||user_id|1
user_tokens|G|user_id>users,purpose,token_hash:bytea,expires_at:timestamptz,used_at:timestamptz?|token_hash|user_id,purpose|1
auth_events|G|user_id>users?,email_hash:bytea?,event,ip:inet?,correlation_id,occurred_at:timestamptz||user_id,occurred_at; email_hash,occurred_at|1
sign_in_failures|G|user_id>users,client,failures:int,window_started_at:timestamptz,locked_until:timestamptz?|user_id,client||1
platform_operators|G|user_id>users|user_id||1
platform_audit_events|G|actor_id>users?,action,target_user_id>users?,reason,ip:inet?,correlation_id,occurred_at:timestamptz||target_user_id; actor_id|1
refresh_tokens|G|session_id>user_sessions,token_hash:bytea,replaced_by_id>refresh_tokens?,expires_at:timestamptz,used_at:timestamptz?|token_hash|session_id|1
organizations|G|name,slug,kind,status,settings:jsonb|slug||1
organization_members|T|user_id>users,status|user_id|user_id|1
invitations|T|email:citext,role_id>roles,invited_by:uuid?,token_hash:bytea,expires_at:timestamptz,accepted_at:timestamptz?|token_hash|email|1
roles|G|key,name,organization_id>organizations?|organization_id,key||1
permissions|G|key,description|key||1
role_permissions|G|role_id>roles,permission_id>permissions|role_id,permission_id||1
member_roles|T|member_id>organization_members,role_id>roles|member_id,role_id||1
plans|G|key,name,limits:jsonb|key||6
subscriptions|T|plan_id>plans,status,period_start:timestamptz,period_end:timestamptz?|||6
usage_records|T|metric,quantity:bigint,period_start:date,source_key|source_key|metric,period_start|6
""")
d("Assets",r"""
assets|T|type,name,canonical_key,criticality:smallint,classification?,status,archived_at:timestamptz?,version:int|type,canonical_key|type,status; created_at,id|1
asset_domains|T|asset_id>assets,fqdn,parent_asset_id>assets?|asset_id|fqdn|2
asset_websites|T|asset_id>assets,base_url,domain_asset_id>assets?|asset_id||2
asset_repositories|T|asset_id>assets,provider,external_id|asset_id||2
asset_servers|T|asset_id>assets,hostname,os_family,os_version?|asset_id||3
asset_databases|T|asset_id>assets,engine,host,port:int|asset_id||5
asset_cloud_resources|T|asset_id>assets,provider,resource_urn|asset_id|resource_urn|6
asset_relationships|T|from_asset_id>assets,to_asset_id>assets,type,source,first_seen:timestamptz,last_seen:timestamptz|from_asset_id,to_asset_id,type|to_asset_id,type|4
asset_ownership_verifications|T|asset_id>assets,method,challenge,status,verified_at:timestamptz?,expires_at:timestamptz?||asset_id,status|2
asset_tags|T|name|name||1
asset_tag_mappings|T|asset_id>assets,tag_id>asset_tags|asset_id,tag_id|tag_id|1
asset_history|T|asset_id>assets,actor_id>users?,action,change:jsonb||asset_id,created_at,id|1
""")
d("Scanning",r"""
scanner_registry|G|key,version,image_digest,capabilities:jsonb,status,health_checked_at:timestamptz?|key,version||2
scan_profiles|T|name,mode,settings:jsonb|name||2
scan_policies|T|profile_id>scan_profiles,rules:jsonb,max_duration_s:int|||2
scan_authorizations|T|asset_id>assets,profile_id>scan_profiles,granted_by>users,valid_from:timestamptz,valid_to:timestamptz,revoked_at:timestamptz?||asset_id,valid_to|2
scan_jobs|T|asset_id>assets,profile_id>scan_profiles,authorization_id>scan_authorizations?,status,idempotency_key,requested_by>users?|idempotency_key|status,created_at|2
scan_executions|T|job_id>scan_jobs,scanner_id>scanner_registry,attempt:int,status,started_at:timestamptz?,completed_at:timestamptz?,warnings:jsonb,errors:jsonb|job_id,scanner_id,attempt||2
scan_execution_events|T|execution_id>scan_executions,kind,payload:jsonb,occurred_at:timestamptz||execution_id,occurred_at|2
scan_schedules|T|asset_id>assets,profile_id>scan_profiles,cron,enabled:bool,next_run_at:timestamptz?|asset_id,profile_id|next_run_at|5
scan_coverage_records|T|execution_id>scan_executions,asset_id>assets,check_key,outcome,reason?,assessed_at:timestamptz|execution_id,check_key|asset_id,assessed_at|2
""")
d("Findings",r"""
vulnerability_catalog|G|external_id,source,cvss:numeric?,cvss_vector?,epss:numeric?,known_exploited:bool,published_at:timestamptz?,refreshed_at:timestamptz|source,external_id||2
security_findings|T|asset_id>assets,category,title,severity,confidence,status,vulnerability_id>vulnerability_catalog?,first_seen:timestamptz,last_seen:timestamptz||asset_id,status,severity|2
finding_fingerprints|T|finding_id>security_findings,algorithm_version:smallint,fingerprint:bytea|algorithm_version,fingerprint|finding_id|2
finding_evidence|T|finding_id>security_findings,execution_id>scan_executions?,object_key,sha256:bytea,content_type,redacted:bool||finding_id|2
finding_history|T|finding_id>security_findings,from_status?,to_status,actor_id>users?,note?,occurred_at:timestamptz||finding_id,occurred_at|2
finding_remediations|T|finding_id>security_findings,recommendation,status,verified_by_execution_id>scan_executions?||finding_id|2
finding_relationships|T|from_finding_id>security_findings,to_finding_id>security_findings,type,basis|from_finding_id,to_finding_id,type||5
""")
d("Integrity",r"""
agent_enrollment_tokens|T|asset_id>assets,token_hash:bytea,created_by>users,expires_at:timestamptz,used_at:timestamptz?|token_hash||3
agents|T|asset_id>assets,host_name,platform,version,binary_sha256:bytea?,status,last_heartbeat_at:timestamptz?,last_sequence:bigint,last_request_time:bigint,config_version:int,resync_id:uuid?,queued_events:int,skipped_files:int|asset_id|status,last_heartbeat_at|3
agent_certificates|T|agent_id>agents,thumbprint:bytea,public_key:bytea,not_after:timestamptz,revoked_at:timestamptz?|thumbprint|agent_id|3
agent_event_batches|T|agent_id>agents,first_sequence:bigint,last_sequence:bigint,events:jsonb,processed_at:timestamptz?||agent_id,created_at where processed_at is null; processed_at|3
monitored_directories|T|agent_id>agents,path,exclude:text[],changing:text[],enabled:bool,status,status_detail?,first_scan_at:timestamptz?,last_scan_at:timestamptz?|agent_id,path||3
monitored_files|T|directory_id>monitored_directories,path,sha256:bytea,size:bigint,mode?,owner?,last_scan_id:uuid?|directory_id,path||3
integrity_baselines|T|directory_id>monitored_directories,version:int,status,approved_by>users,approved_at:timestamptz,reason,files:int|directory_id,version|directory_id where status is trusted (unique)|3
integrity_baseline_files|T|baseline_id>integrity_baselines,path,sha256:bytea,size:bigint,mode?,owner?|baseline_id,path||3
file_change_events|T|agent_id>agents,directory_id>monitored_directories,sequence:bigint,path,change_type,classification,reason,changing_path:bool,occurred_at:timestamptz,old_sha256:bytea?,new_sha256:bytea?,old_size:bigint?,new_size:bigint?,old_mode?,new_mode?,old_owner?,new_owner?,decided_by>users?,decided_at:timestamptz?,decision_note?||created_at,id; directory_id,path,created_at; directory_id,created_at,id where not approved|3
file_approvals|T|change_id>file_change_events,directory_id>monitored_directories,path,sha256:bytea?,mode?,owner?,approved_by>users||directory_id,path,created_at|3
malware_signatures|G|engine,ruleset,version,sha256:bytea|engine,ruleset,version||5
malware_scan_results|T|event_ref:uuid?,sha256:bytea,signature_set_id>malware_signatures,verdict,rule_id?,object_key?||sha256|5
""")
d("Source and deployments",r"""
git_connections|T|provider,installation_ref,secret_ref?,status|provider,installation_ref||2
repositories|T|connection_id>git_connections,asset_id>assets,external_id,default_branch|connection_id,external_id||2
repository_commits|T|repository_id>repositories,sha,parent_shas:jsonb,author,committed_at:timestamptz,signature_status|repository_id,sha||4
builds|T|repository_id>repositories,commit_id>repository_commits,provider,run_id,builder_identity,status,provenance_key?,provenance_verified:bool|provider,run_id||4
build_artifacts|T|build_id>builds,name,digest:bytea,signature_status,manifest_key,manifest_sha256:bytea|build_id,name|digest|4
deployment_environments|T|application_asset_id>assets,name,kind|application_asset_id,name||4
deployments|T|environment_id>deployment_environments,artifact_id>build_artifacts?,server_asset_id>assets?,status,deployed_at:timestamptz,external_ref|environment_id,external_ref|environment_id,deployed_at|4
deployment_approvals|T|deployment_id>deployments,approver_id>users,decision,decided_at:timestamptz|deployment_id,approver_id||4
deployment_files|T|artifact_id>build_artifacts,path,sha256:bytea,mutability|artifact_id,path||4
deployment_integrity_checks|T|deployment_id>deployments,directory_id>monitored_directories,matched:int,modified:int,missing:int,extra:int,status,checked_at:timestamptz||deployment_id,checked_at|4
""")
d("Infrastructure",r"""
cloud_connections|T|provider,account_ref,secret_ref,status|provider,account_ref||6
cloud_resources|T|connection_id>cloud_connections,asset_id>assets?,urn,type|connection_id,urn||6
infrastructure_scans|T|execution_id>scan_executions,target_asset_id>assets|execution_id||5
infrastructure_findings|T|finding_id>security_findings,scan_id>infrastructure_scans,resource_ref,benchmark_ref?|finding_id||5
database_connections|T|asset_id>assets,secret_ref,tls_mode|asset_id||5
database_assessments|T|connection_id>database_connections,execution_id>scan_executions|execution_id||5
configuration_snapshots|T|asset_id>assets,sha256:bytea,object_key,captured_at:timestamptz||asset_id,captured_at|5
""")
d("Intelligence and incidents",r"""
risk_assessments|T|subject_type,subject_id:uuid,model_version,score:smallint?,state,assessed_at:timestamptz||subject_type,subject_id,assessed_at|2
risk_factors|T|assessment_id>risk_assessments,key,value,weight:numeric,contribution:numeric|assessment_id,key||2
risk_score_history|T|subject_type,subject_id:uuid,score:smallint?,state,recorded_at:timestamptz||subject_type,subject_id,recorded_at|2
incidents|T|title,severity,category,status,assignee_id>users?,resolved_at:timestamptz?||status,severity|5
incident_findings|T|incident_id>incidents,finding_id>security_findings|incident_id,finding_id||5
incident_events|T|incident_id>incidents,kind,ref_type?,ref_id:uuid?,note?,occurred_at:timestamptz||incident_id,occurred_at|5
incident_actions|T|incident_id>incidents,type,status,requested_by>users,approved_by>users?,verification_ref?||incident_id,status|5
ai_investigations|T|incident_id>incidents?,requested_by>users,question,status,result:jsonb?||created_at|5
ai_investigation_steps|T|investigation_id>ai_investigations,seq:int,tool,arguments:jsonb,evidence_refs:jsonb,output_sha256:bytea|investigation_id,seq||5
ai_model_usage|T|investigation_id>ai_investigations,provider,model,prompt_version,input_tokens:int,output_tokens:int||created_at|5
""")
d("Integrations, audit and messaging",r"""
integrations|T|type,name,config:jsonb,status|type,name||6
integration_credentials|T|integration_id>integrations,secret_ref,rotated_at:timestamptz?|integration_id||6
notifications|T|user_id>users,alert_id:uuid,kind,severity,data:jsonb,emailed:bool,read_at:timestamptz?|user_id,alert_id|user_id,created_at,id|3
notification_preferences|T|user_id>users,in_app:bool,email:bool|user_id||3
webhook_endpoints|T|url,secret_ref,event_types:jsonb,enabled:bool|url||6
webhook_deliveries|T|endpoint_id>webhook_endpoints,event_id:uuid,attempt:int,status,response_code:int?|endpoint_id,event_id,attempt|status|6
audit_logs|T|actor_type,actor_id:uuid?,action,target_type,target_id:uuid?,correlation_id,data:jsonb,chain_seq:bigint,prev_hash:bytea?,hash:bytea|chain_seq|created_at,id|1
outbox_messages|T|message_type,payload:jsonb,occurred_at:timestamptz,published_at:timestamptz?||published_at; id where published_at is null|1
inbox_messages|T|consumer,message_id:uuid,processed_at:timestamptz|consumer,message_id||1
idempotency_keys|T|key,route,request_sha256:bytea,response:jsonb?,expires_at:timestamptz|key,route|expires_at|1
""")

tables={t[0]:t for ts in DOMAINS.values() for t in ts}
def parse(c):
    null=c.endswith("?"); c=c.rstrip("?")
    if ">" in c:
        n,t=c.split(">"); assert t in tables,f"bad FK {c}"; return n,"uuid",t,null
    n,_,ty=c.partition(":"); return n,ty or "text",None,null

dd=["# Data Dictionary (logical model)","","Generated by `tools/gen_database.py`. Common columns: `id uuid` primary key (UUIDv7), `created_at`, `updated_at` (omitted on append-only tables). **T** tables also have `organization_id uuid NOT NULL` (the tenant key), `UNIQUE (organization_id, id)`, and RLS. FKs between T tables are composite `(organization_id, fk)` so a row cannot point across tenants. Unique and index lists on T tables are implicitly prefixed with `organization_id`; exceptions are token hashes and certificate thumbprints, which are globally unique. `outbox_messages` and `inbox_messages` allow a null `organization_id` for platform messages and have no `created_at` or `updated_at`; the key of `inbox_messages` is its unique pair. `?` = nullable."]
er=["# ER Diagrams","","Each T entity belongs to `organizations`; those edges are omitted for readability."]
for dom,ts in DOMAINS.items():
    dd+=["",f"## {dom}"]; edges=[]; 
    for name,scope,cols,uq,ix,ph in ts:
        P=[parse(c) for c in cols.split(",")]
        dd+=["",f"### {name} ({scope}, phase {ph})",""]
        dd+=["Columns: "+", ".join(f"`{n}` {ty}{'?' if nu else ''}"+(f" → {fk}" if fk else "") for n,ty,fk,nu in P)+"  "]
        if uq: dd+=[f"Unique: ({uq})  "]
        if ix: dd+=[f"Index: {ix}"]
        for n,ty,fk,nu in P:
            if fk and fk!="organizations": edges.append(f"  {fk} {'|o' if nu else '||'}--o{{ {name} : {n}")
    er+=["",f"## {dom}","","```mermaid","erDiagram"]+edges
    er+=[f"  {t[0]}" for t in ts if not any(re.search(rf"(^|\s){t[0]}(\s)",e) for e in edges)]
    er+=["```"]
(ROOT/"06-data-dictionary.md").write_text("\n".join(dd)+"\n",encoding="utf-8",newline="\n")
(ROOT/"02-er-diagram.md").write_text("\n".join(er)+"\n",encoding="utf-8",newline="\n")
print(len(tables),"tables")
