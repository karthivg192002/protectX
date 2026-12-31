/** Words for the values the API sends as codes. The codes come from docs/05-api/02-api-contracts.md and spec 002. */

export interface AssetTypeInfo {
  value: string;
  label: string;
  /** An identifier the API accepts, shown as placeholder. */
  example: string;
}

export const ASSET_TYPES: AssetTypeInfo[] = [
  { value: 'domain', label: 'Domain', example: 'example.com' },
  { value: 'subdomain', label: 'Subdomain', example: 'shop.example.com' },
  { value: 'ip_address', label: 'IP address', example: '192.0.2.10' },
  { value: 'website', label: 'Website', example: 'https://example.com' },
  { value: 'web_application', label: 'Web application', example: 'https://app.example.com' },
  { value: 'api', label: 'API', example: 'https://api.example.com/v1' },
  { value: 'repository', label: 'Repository', example: 'github.com/acme/shop' },
  { value: 'server', label: 'Server', example: 'web-01' },
  { value: 'cloud_resource', label: 'Cloud resource', example: 'arn:aws:s3:::my-bucket' },
  { value: 'container', label: 'Container', example: 'registry.example.com/shop:1.4' },
  { value: 'database', label: 'Database', example: 'db-01:5432/shop' },
  { value: 'deployment_environment', label: 'Deployment environment', example: 'production' },
  { value: 'monitored_directory', label: 'Monitored directory', example: 'web-01:/var/www' },
];

export const CLASSIFICATIONS = [
  { value: 'public', label: 'Public' },
  { value: 'internal', label: 'Internal' },
  { value: 'confidential', label: 'Confidential' },
  { value: 'restricted', label: 'Restricted' },
];

export const CRITICALITIES = [
  { value: 1, label: '1 · Very low' },
  { value: 2, label: '2 · Low' },
  { value: 3, label: '3 · Medium' },
  { value: 4, label: '4 · High' },
  { value: 5, label: '5 · Very high' },
];

export const AUDIT_ACTIONS: Record<string, string> = {
  'organization.created': 'Organization created',
  'organization.updated': 'Organization changed',
  'member.roles_changed': 'Member roles changed',
  'member.removed': 'Member removed',
  'invitation.created': 'Invitation sent',
  'invitation.cancelled': 'Invitation cancelled',
  'invitation.accepted': 'Invitation accepted',
  'access.refused': 'Attempt without permission',
  'agent.token_created': 'Agent token created',
  'agent.enrolled': 'Agent connected',
  'agent.revoked': 'Agent disconnected',
  'agent.certificate_renewed': 'Agent certificate renewed',
  'agent.silent': 'Agent stopped reporting',
  'agent.returned': 'Agent reports again',
  'agent.program_changed': 'Agent program exchanged',
  'agent.sequence_gap': 'Agent reports missing',
  'agent.request_repeated': 'Agent request repeated',
  'directory.added': 'Directory monitored',
  'directory.changed': 'Directory settings changed',
  'baseline.approved': 'Baseline approved',
  'change.approved': 'File change approved',
  'change.confirmed_malicious': 'File change marked as malicious',
  'notifications.preferences_changed': 'Alert settings changed',
  'asset.registered': 'Asset registered',
  'asset.updated': 'Asset changed',
  'asset.archived': 'Asset archived',
  'asset.restored': 'Asset restored',
};

export const ASSET_ACTIONS: Record<string, string> = {
  registered: 'Registered',
  updated: 'Changed',
  archived: 'Archived',
  restored: 'Restored',
};

const FIELDS: Record<string, string> = {
  type: 'Type', identifier: 'Identifier', name: 'Name', criticality: 'Criticality', classification: 'Classification', tags: 'Tags', status: 'Status',
};

export function assetTypeLabel(value: string): string {
  return ASSET_TYPES.find((t) => t.value === value)?.label ?? value;
}

export function classificationLabel(value: string | null | undefined): string {
  return value ? (CLASSIFICATIONS.find((c) => c.value === value)?.label ?? value) : 'Not classified';
}

export function criticalityLabel(value: number | string): string {
  return CRITICALITIES.find((c) => c.value === Number(value))?.label ?? String(value);
}

export function auditActionLabel(value: string): string {
  return AUDIT_ACTIONS[value] ?? value;
}

export interface FieldChange {
  field: string;
  from: string;
  to: string;
}

/** Turns an asset history entry's `changes` ({ field: { from, to } }) into lines a person can read. */
export function describeChanges(changes: unknown): FieldChange[] {
  if (typeof changes !== 'object' || changes === null) return [];
  return Object.entries(changes as Record<string, { from?: unknown; to?: unknown }>).map(([field, change]) => ({
    field: FIELDS[field] ?? field,
    from: show(field, change?.from),
    to: show(field, change?.to),
  }));
}

function show(field: string, value: unknown): string {
  if (value === null || value === undefined) return field === 'classification' ? 'Not classified' : '—';
  if (Array.isArray(value)) return value.length ? value.join(', ') : 'none';
  if (field === 'type') return assetTypeLabel(String(value));
  if (field === 'classification') return classificationLabel(String(value));
  if (field === 'criticality') return criticalityLabel(Number(value));
  if (field === 'status') return value === 'archived' ? 'Archived' : 'Active';
  return String(value);
}

interface Tag {
  label: string;
  color?: string;
}

export const AGENT_STATUS_TAGS: Record<string, Tag> = {
  active: { label: 'Reporting', color: 'success' },
  silent: { label: 'Not reporting', color: 'error' },
  revoked: { label: 'Disconnected' },
};

export const DIRECTORY_STATUS_TAGS: Record<string, Tag> = {
  pending: { label: 'Waiting for the agent' },
  monitoring: { label: 'Monitored', color: 'success' },
  refused: { label: 'Not allowed on the server', color: 'error' },
  error: { label: 'Problem', color: 'warning' },
};

export const CLASSIFICATION_TAGS: Record<string, Tag> = {
  approved: { label: 'Approved', color: 'success' },
  unexpected: { label: 'Unexpected', color: 'warning' },
  suspicious: { label: 'Suspicious', color: 'error' },
  confirmed_malicious: { label: 'Malicious', color: 'error' },
};

export const CHANGE_TYPES: Record<string, string> = { created: 'New file', modified: 'Content changed', metadata: 'Rights or owner changed', deleted: 'Deleted' };

export const CHANGE_REASONS: Record<string, string> = {
  as_expected: 'As in the baseline or approved before',
  no_baseline: 'The directory has no baseline yet',
  not_expected: 'Differs from the baseline',
  expected_file_missing: 'A file of the baseline is gone',
  new_executable: 'New script or program',
  became_executable: 'Can be run now, which it could not before',
  hidden_script: 'Script with a harmless-looking name',
};

export const PLATFORM_ACTIONS: Record<string, string> = {
  operator_granted: 'Operator right granted',
  operator_revoked: 'Operator right revoked',
  user_disabled: 'Account disabled',
  user_enabled: 'Account enabled',
  user_unlocked: 'Sign-in unlocked',
  sessions_ended: 'Signed out everywhere',
  mfa_reset: 'Two-step sign-in reset',
};

export const platformActionLabel = (action: string): string => PLATFORM_ACTIONS[action] ?? action;
