// Names for the generated OpenAPI types. Regenerate schema.d.ts with `npm run api:types`; never edit it by hand.
import type { components } from './schema';

type Schemas = components['schemas'];

export type TokenResponse = Schemas['TokenResponse'];
export type MfaRequiredResponse = Schemas['MfaRequiredResponse'];
export type CurrentUser = Schemas['CurrentUser'];
export type MfaEnrolResponse = Schemas['MfaEnrolResponse'];
export type MfaConfirmResponse = Schemas['MfaConfirmResponse'];
export type SessionResponse = Schemas['SessionResponse'];
export type OrganizationResponse = Schemas['OrganizationResponse'];
export type OrganizationDetailsResponse = Schemas['OrganizationDetailsResponse'];
export type CreateOrganizationRequest = Schemas['CreateOrganizationRequest'];
export type ProblemDetails = Schemas['ProblemDetails'];
export type MemberResponse = Schemas['MemberResponse'];
export type RoleInfo = Schemas['RoleInfo'];
export type InvitationInfo = Schemas['InvitationInfo'];
export type InviteRequest = Schemas['InviteRequest'];
export type AuditLogResponse = Schemas['AuditLogResponse'];
export type AuditChainStatus = Schemas['AuditChainStatus'];
export type AssetResponse = Schemas['AssetResponse'];
export type AssetHistoryResponse = Schemas['AssetHistoryResponse'];
export type RegisterAssetRequest = Schemas['RegisterAssetRequest'];
export type TagUsage = Schemas['TagUsage'];
export type DashboardSummaryResponse = Schemas['DashboardSummaryResponse'];
export type RecentAssetChangeResponse = Schemas['RecentAssetChangeResponse'];
export type IntegrityOverview = Schemas['IntegrityOverview'];
export type AgentResponse = Schemas['AgentResponse'];
export type DirectoryResponse = Schemas['DirectoryResponse'];
export type BaselineResponse = Schemas['BaselineResponse'];
export type EnrollmentTokenResponse = Schemas['EnrollmentTokenResponse'];
export type FileChangeResponse = Schemas['FileChangeResponse'];
export type NotificationResponse = Schemas['NotificationResponse'];
export type AlertPreferences = Schemas['AlertPreferences'];
export type UnreadCount = Schemas['UnreadCount'];
export type PlatformUserResponse = Schemas['PlatformUserResponse'];
export type PlatformOrganizationResponse = Schemas['PlatformOrganizationResponse'];
export type PlatformActivityResponse = Schemas['PlatformActivityResponse'];

/** Changes to an asset. Left out keeps the value; classification null removes it. */
export interface UpdateAssetRequest {
  name?: string;
  criticality?: number;
  classification?: string | null;
  tags?: string[];
}

export interface ListResponse<T> {
  items: T[];
}

export interface Page<T> {
  items: T[];
  nextCursor: string | null;
}

/** Base path of the API. The dev server proxies it to the backend (proxy.conf.json); production serves both from one origin. */
export const API = '/api/v1';
