import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthService } from './auth/auth.service';
import { TenantService } from './tenant/tenant.service';

/** Signed-in area. Restores the session after a reload and loads the organizations once. */
export const authGuard: CanActivateFn = async (_route, state) => {
  const auth = inject(AuthService);
  const tenant = inject(TenantService);
  const router = inject(Router);
  if (!(await auth.restore())) return router.createUrlTree(['/login'], { queryParams: { returnUrl: state.url } });
  if (tenant.organizations() === null) await tenant.load();
  return true;
};

/** Sign-in and registration screens: a signed-in user goes to the application instead. */
export const guestGuard: CanActivateFn = async () => {
  // Everything injected before the first await: the injection context ends there.
  const auth = inject(AuthService);
  const router = inject(Router);
  return (await auth.restore()) ? router.createUrlTree(['/']) : true;
};

/** Only paths inside the application, so a crafted link cannot send the user to another site after sign-in. */
export function safeReturnUrl(value: string | null | undefined): string {
  return value && value.startsWith('/') && !value.startsWith('//') && !value.startsWith('/\\') ? value : '/';
}
