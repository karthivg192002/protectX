import type { IconName } from '../shared/icon.component';

/**
 * The main menu. An item without a permission is shown to every member; one with a permission only to those who have
 * it. Add an item only when its screen works (docs/02-architecture/03-frontend-architecture.md).
 */
export interface NavItem {
  label: string;
  icon: IconName;
  /** Items with the same group stand together under it. */
  group?: string;
  path: string;
  permission?: string;
}

export const NAVIGATION: NavItem[] = [
  { label: 'Overview', icon: 'overview', path: '/' },
  { label: 'Assets', icon: 'assets', group: 'Inventory', path: '/assets', permission: 'asset.read' },
  { label: 'Servers', icon: 'servers', group: 'File integrity', path: '/servers', permission: 'asset.read' },
  { label: 'File changes', icon: 'changes', group: 'File integrity', path: '/changes', permission: 'asset.read' },
  { label: 'Alerts', icon: 'alerts', group: 'File integrity', path: '/notifications', permission: 'asset.read' },
  { label: 'Members', icon: 'members', group: 'Administration', path: '/members', permission: 'member.read' },
  { label: 'Audit log', icon: 'audit', group: 'Administration', path: '/audit-log', permission: 'audit.read' },
  { label: 'Account security', icon: 'security', group: 'Administration', path: '/account/security' },
];

/** Shown only to platform operators (CL-21), under its own heading. */
export const PLATFORM_NAVIGATION: NavItem[] = [
  { label: 'Organizations', icon: 'organizations', path: '/platform/organizations' },
  { label: 'Users', icon: 'members', path: '/platform/users' },
  { label: 'Activity', icon: 'activity', path: '/platform/activity' },
];
