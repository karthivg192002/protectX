import { HttpClient, HttpContext, HttpContextToken, HttpHeaders } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { TenantService } from '../tenant/tenant.service';
import { API, CurrentUser, MfaConfirmResponse, MfaEnrolResponse, MfaRequiredResponse, TokenResponse } from '../api/types';

/** Requests that must not trigger a refresh when they get 401: sign-in itself and the refresh. */
export const NO_REFRESH = new HttpContextToken<boolean>(() => false);

const quiet = () => ({ context: new HttpContext().set(NO_REFRESH, true) });
const csrf = new HttpHeaders({ 'X-CSRF-Protection': '1' });

/**
 * Sign-in state. The access token lives only in memory; the refresh token is an HttpOnly cookie the script never sees
 * (docs/05-api/02-api-contracts.md). After a reload the session is restored with one refresh.
 */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly tenant = inject(TenantService);

  private token: string | null = null;
  private renewal: ReturnType<typeof setTimeout> | undefined;
  private refreshing: Promise<boolean> | null = null;
  private restoring: Promise<boolean> | null = null;

  readonly user = signal<CurrentUser | null>(null);
  readonly signedIn = computed(() => this.user() !== null);

  accessToken(): string | null {
    return this.token;
  }

  /** Returns the MFA challenge when the account uses MFA; then call {@link verifyMfa}. */
  async login(email: string, password: string): Promise<{ challengeId: string } | null> {
    const answer = await firstValueFrom(
      this.http.post<TokenResponse | MfaRequiredResponse>(`${API}/auth/login`, { email, password }, { ...quiet(), withCredentials: true }),
    );
    if ('challengeId' in answer) return { challengeId: answer.challengeId };
    await this.start(answer);
    return null;
  }

  /** Accepts an authenticator code or a recovery code. */
  async verifyMfa(challengeId: string, code: string): Promise<void> {
    await this.start(
      await firstValueFrom(this.http.post<TokenResponse>(`${API}/auth/mfa/verify`, { challengeId, code: code.trim() }, { ...quiet(), withCredentials: true })),
    );
  }

  /** Once per page load: restores a session from the refresh cookie, if there is one. */
  restore(): Promise<boolean> {
    this.restoring ??= this.signedIn() ? Promise.resolve(true) : this.refresh();
    return this.restoring;
  }

  /**
   * Gets a new access token. Only one refresh runs at a time, also across tabs: the API ends the session when the
   * same refresh token is used twice.
   */
  refresh(): Promise<boolean> {
    this.refreshing ??= this.exclusive(async () => {
      try {
        const answer = await firstValueFrom(
          this.http.post<TokenResponse>(`${API}/auth/refresh`, null, { ...quiet(), headers: csrf, withCredentials: true }),
        );
        await this.start(answer);
        return true;
      } catch {
        this.clear();
        return false;
      }
    }).finally(() => (this.refreshing = null));
    return this.refreshing;
  }

  /** @param returnUrl Where to go after the next sign-in. */
  async logout(returnUrl?: string): Promise<void> {
    try {
      await firstValueFrom(this.http.post(`${API}/auth/logout`, null, { ...quiet(), headers: csrf, withCredentials: true }));
    } catch {
      // The session may have ended already; signing out locally is what matters.
    } finally {
      this.clear();
      await this.router.navigate(['/login'], returnUrl ? { queryParams: { returnUrl } } : {});
    }
  }

  /** The session ended while the user was working: back to sign-in, then to where they were. */
  async expired(): Promise<void> {
    this.clear();
    await this.router.navigate(['/login'], { queryParams: { returnUrl: this.router.url, ended: 1 } });
  }

  /** Quiet: it also runs inside a refresh, which a nested refresh would wait for forever. */
  async reloadUser(): Promise<void> {
    this.user.set(await firstValueFrom(this.http.get<CurrentUser>(`${API}/auth/me`, quiet())));
  }

  register(email: string, password: string, displayName: string): Promise<unknown> {
    return firstValueFrom(this.http.post(`${API}/auth/register`, { email, password, displayName }, quiet()));
  }

  /** The password must be the one of the latest registration, so that a stranger's registration cannot be activated. */
  verifyEmail(token: string, password: string): Promise<unknown> {
    return firstValueFrom(this.http.post(`${API}/auth/verify-email`, { token, password }, quiet()));
  }

  forgotPassword(email: string): Promise<unknown> {
    return firstValueFrom(this.http.post(`${API}/auth/password/forgot`, { email }, quiet()));
  }

  unlock(token: string): Promise<unknown> {
    return firstValueFrom(this.http.post(`${API}/auth/unlock`, { token }, quiet()));
  }

  resetPassword(token: string, password: string): Promise<unknown> {
    return firstValueFrom(this.http.post(`${API}/auth/password/reset`, { token, password }, quiet()));
  }

  enrolMfa(password: string): Promise<MfaEnrolResponse> {
    return firstValueFrom(this.http.post<MfaEnrolResponse>(`${API}/auth/mfa/enrol`, { password }));
  }

  /** Returns the recovery codes, which the API shows only once. The session counts as MFA-verified afterwards. */
  async confirmMfa(code: string): Promise<string[]> {
    const answer = await firstValueFrom(this.http.post<MfaConfirmResponse>(`${API}/auth/mfa/confirm`, { code: code.trim() }));
    await this.reloadUser();
    return [...answer.recoveryCodes];
  }

  /** The session stays, but no longer counts as verified. */
  async disableMfa(password: string, code: string): Promise<void> {
    await firstValueFrom(this.http.post(`${API}/auth/mfa/disable`, { password, code: code.trim() }));
    await this.reloadUser();
  }

  private async start(answer: TokenResponse): Promise<void> {
    this.token = answer.accessToken;
    clearTimeout(this.renewal);
    // A minute before the token ends, so requests do not fail first. The token lasts 10 minutes.
    const seconds = Number(answer.expiresIn);
    if (seconds > 90) this.renewal = setTimeout(() => void this.refresh(), (seconds - 60) * 1000);
    await this.reloadUser();
  }

  private clear(): void {
    clearTimeout(this.renewal);
    this.token = null;
    this.user.set(null);
    this.restoring = null;
    // Nothing of the previous user's organizations may stay on screen.
    this.tenant.reset();
  }

  private exclusive<T>(work: () => Promise<T>): Promise<T> {
    const locks = typeof navigator !== 'undefined' ? navigator.locks : undefined;
    return locks ? locks.request('protectz-refresh', work) : work();
  }
}
