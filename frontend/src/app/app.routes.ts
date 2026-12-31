import { Routes } from '@angular/router';
import { authGuard, guestGuard } from './core/guards';

// Paths of email links are fixed by the API: /verify-email, /reset-password and /invitations/accept, each with #token=...
export const routes: Routes = [
  // The signed-in area comes first: "/" must not match the sign-in layout, whose children all have their own path.
  {
    path: '',
    loadComponent: () => import('./layouts/shell-layout.component').then((m) => m.ShellLayoutComponent),
    canActivate: [authGuard],
    children: [
      { path: '', pathMatch: 'full', title: 'Overview · protectZ', loadComponent: () => import('./features/organizations/overview.page').then((m) => m.OverviewPage) },
      { path: 'assets', title: 'Assets · protectZ', loadComponent: () => import('./features/assets/assets.page').then((m) => m.AssetsPage) },
      { path: 'assets/new', title: 'Register an asset · protectZ', loadComponent: () => import('./features/assets/new-asset.page').then((m) => m.NewAssetPage) },
      { path: 'assets/:id', title: 'Asset · protectZ', loadComponent: () => import('./features/assets/asset.page').then((m) => m.AssetPage) },
      { path: 'servers', title: 'Monitored servers · protectZ', loadComponent: () => import('./features/integrity/servers.page').then((m) => m.ServersPage) },
      { path: 'changes', title: 'File changes · protectZ', loadComponent: () => import('./features/integrity/changes.page').then((m) => m.ChangesPage) },
      { path: 'notifications', title: 'Alerts · protectZ', loadComponent: () => import('./features/notifications/notifications.page').then((m) => m.NotificationsPage) },
      { path: 'members', title: 'Members · protectZ', loadComponent: () => import('./features/members/members.page').then((m) => m.MembersPage) },
      { path: 'audit-log', title: 'Audit log · protectZ', loadComponent: () => import('./features/audit/audit-log.page').then((m) => m.AuditLogPage) },
      { path: 'organizations/new', title: 'New organization · protectZ', loadComponent: () => import('./features/organizations/new-organization.page').then((m) => m.NewOrganizationPage) },
      { path: 'platform', pathMatch: 'full', redirectTo: 'platform/organizations' },
      { path: 'platform/organizations', title: 'Organizations · Platform · protectZ', loadComponent: () => import('./features/platform/platform-organizations.page').then((m) => m.PlatformOrganizationsPage) },
      { path: 'platform/users', title: 'Users · Platform · protectZ', loadComponent: () => import('./features/platform/platform-users.page').then((m) => m.PlatformUsersPage) },
      { path: 'platform/activity', title: 'Activity · Platform · protectZ', loadComponent: () => import('./features/platform/platform-activity.page').then((m) => m.PlatformActivityPage) },
      { path: 'account/security', title: 'Account security · protectZ', loadComponent: () => import('./features/account/security.page').then((m) => m.SecurityPage) },
    ],
  },
  {
    path: '',
    loadComponent: () => import('./layouts/auth-layout.component').then((m) => m.AuthLayoutComponent),
    children: [
      { path: 'login', canActivate: [guestGuard], title: 'Sign in · protectZ', loadComponent: () => import('./features/auth/login.page').then((m) => m.LoginPage) },
      { path: 'register', canActivate: [guestGuard], title: 'Create an account · protectZ', loadComponent: () => import('./features/auth/register.page').then((m) => m.RegisterPage) },
      { path: 'verify-email', title: 'Confirm email · protectZ', loadComponent: () => import('./features/auth/verify-email.page').then((m) => m.VerifyEmailPage) },
      { path: 'forgot-password', canActivate: [guestGuard], title: 'Forgot password · protectZ', loadComponent: () => import('./features/auth/forgot-password.page').then((m) => m.ForgotPasswordPage) },
      { path: 'reset-password', title: 'New password · protectZ', loadComponent: () => import('./features/auth/reset-password.page').then((m) => m.ResetPasswordPage) },
      { path: 'unlock', title: 'Open sign-in · protectZ', loadComponent: () => import('./features/auth/unlock.page').then((m) => m.UnlockPage) },
      { path: 'invitations/accept', title: 'Invitation · protectZ', loadComponent: () => import('./features/organizations/accept-invitation.page').then((m) => m.AcceptInvitationPage) },
    ],
  },
  { path: '**', redirectTo: '' },
];
