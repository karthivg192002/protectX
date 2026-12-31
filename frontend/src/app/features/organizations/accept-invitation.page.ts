import { HttpClient } from '@angular/common/http';
import { Component, OnInit, inject, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { NzButtonModule } from 'ng-zorro-antd/button';
import { NzResultModule } from 'ng-zorro-antd/result';
import { firstValueFrom } from 'rxjs';
import { ApiProblem, toProblem } from '../../core/api/problem';
import { API } from '../../core/api/types';
import { AuthService } from '../../core/auth/auth.service';
import { takeFragmentToken } from '../../core/fragment-token';
import { TenantService } from '../../core/tenant/tenant.service';
import { ProblemAlertComponent } from '../../shared/problem-alert.component';

const STORAGE_KEY = 'protectz.invitation';

/**
 * Opened from the email link /invitations/accept#token=... The link works only for a user signed in with the invited
 * address, so the token waits in this tab's session storage while the user signs in or registers.
 */
@Component({
  selector: 'pz-accept-invitation-page',
  imports: [RouterLink, NzButtonModule, NzResultModule, ProblemAlertComponent],
  template: `
    @if (token() === null) {
      <nz-result nzStatus="warning" nzTitle="This invitation link does not work" nzSubTitle="Ask the person who invited you to send a new one.">
        <div nz-result-extra><a routerLink="/" class="pz-link">Go to protectZ</a></div>
      </nz-result>
    } @else {
      <h1 class="mb-2 text-xl font-semibold">Join an organization</h1>
      <p class="mb-6 text-ink-muted">You were invited to an organization on protectZ as {{ auth.user()?.email }}.</p>
      <pz-problem-alert class="mb-4 block" [problem]="problem()" />
      @if (problem()?.code === 'invitation_for_other_address') {
        <p class="mb-4">Sign out, then sign in or register with the address the invitation was sent to.</p>
        <button nz-button type="button" (click)="signOut()">Sign out</button>
      } @else {
        <button nz-button nzType="primary" type="button" [nzLoading]="busy()" (click)="accept()">Accept invitation</button>
      }
    }
  `,
})
export class AcceptInvitationPage implements OnInit {
  protected readonly auth = inject(AuthService);
  private readonly tenant = inject(TenantService);
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  protected readonly token = signal<string | null>(null);
  protected readonly busy = signal(false);
  protected readonly problem = signal<ApiProblem | null>(null);

  async ngOnInit(): Promise<void> {
    const fromLink = takeFragmentToken();
    if (fromLink) sessionStorage.setItem(STORAGE_KEY, fromLink);
    this.token.set(sessionStorage.getItem(STORAGE_KEY));
    if (this.token() !== null && !(await this.auth.restore()))
      await this.router.navigate(['/login'], { queryParams: { returnUrl: '/invitations/accept' } });
  }

  protected async accept(): Promise<void> {
    this.busy.set(true);
    this.problem.set(null);
    try {
      await firstValueFrom(this.http.post(`${API}/invitations/accept`, { token: this.token() }));
      sessionStorage.removeItem(STORAGE_KEY);
      // The new organization is the newest membership; select it so the user lands in it.
      const before = new Set((this.tenant.organizations() ?? []).map((o) => o.id));
      await this.tenant.load();
      const joined = this.tenant.organizations()?.find((o) => !before.has(o.id));
      if (joined) await this.tenant.select(joined.id);
      await this.router.navigateByUrl('/');
    } catch (error) {
      const problem = toProblem(error);
      if (problem.fieldErrors['token']) sessionStorage.removeItem(STORAGE_KEY);
      this.problem.set(problem);
    } finally {
      this.busy.set(false);
    }
  }

  protected signOut(): void {
    void this.auth.logout('/invitations/accept');
  }
}
