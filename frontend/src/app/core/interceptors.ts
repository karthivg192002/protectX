import { HttpErrorResponse, HttpInterceptorFn, HttpRequest } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, from, switchMap, throwError } from 'rxjs';
import { API } from './api/types';
import { AuthService, NO_REFRESH } from './auth/auth.service';
import { TenantService } from './tenant/tenant.service';

/** Resources that need X-Organization-Id (docs/05-api/02-api-contracts.md). */
const TENANT_PATHS = ['/members', '/roles', '/assets', '/audit-logs', '/dashboard', '/agents', '/integrity', '/notifications'];

/**
 * Adds the access token to API requests. On 401 it refreshes once and repeats the request; if that fails, the
 * session has ended and the user goes back to sign-in.
 */
export const authInterceptor: HttpInterceptorFn = (request, next) => {
  if (!request.url.startsWith(API)) return next(request);
  const auth = inject(AuthService);
  const signed = (r: HttpRequest<unknown>) => {
    const token = auth.accessToken();
    return token ? r.clone({ setHeaders: { Authorization: `Bearer ${token}` } }) : r;
  };
  return next(signed(request)).pipe(
    catchError((error: unknown) => {
      if (!(error instanceof HttpErrorResponse) || error.status !== 401 || request.context.get(NO_REFRESH)) return throwError(() => error);
      return from(auth.refresh()).pipe(
        switchMap((renewed) => {
          if (renewed) return next(signed(request));
          void auth.expired();
          return throwError(() => error);
        }),
      );
    }),
  );
};

export const tenantInterceptor: HttpInterceptorFn = (request, next) => {
  const organization = inject(TenantService).currentId();
  const path = request.url.startsWith(API) ? request.url.slice(API.length) : null;
  if (path === null || organization === null || request.headers.has('X-Organization-Id')) return next(request);
  if (!TENANT_PATHS.some((p) => path === p || path.startsWith(`${p}/`) || path.startsWith(`${p}?`))) return next(request);
  return next(request.clone({ setHeaders: { 'X-Organization-Id': organization } }));
};
