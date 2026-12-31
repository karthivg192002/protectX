import { Component, OnInit, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { NzButtonModule } from 'ng-zorro-antd/button';
import { NzResultModule } from 'ng-zorro-antd/result';
import { ApiProblem, toProblem } from '../../core/api/problem';
import { AuthService } from '../../core/auth/auth.service';
import { takeFragmentToken } from '../../core/fragment-token';
import { ProblemAlertComponent } from '../../shared/problem-alert.component';

/**
 * Opened from the "sign-in was paused" email link /unlock#token=... It waits for a click, so that a program that opens
 * links in emails cannot use the link.
 */
@Component({
  selector: 'pz-unlock-page',
  imports: [RouterLink, NzButtonModule, NzResultModule, ProblemAlertComponent],
  template: `
    @if (done()) {
      <nz-result nzStatus="success" nzTitle="Sign-in is open again" nzSubTitle="You can sign in now.">
        <div nz-result-extra><a routerLink="/login" class="pz-link">Sign in</a></div>
      </nz-result>
    } @else if (token === null) {
      <nz-result nzStatus="warning" nzTitle="This link does not work" nzSubTitle="Use the newest email, wait 15 minutes, or choose a new password.">
        <div nz-result-extra><a routerLink="/forgot-password" class="pz-link">Choose a new password</a></div>
      </nz-result>
    } @else {
      <h1 class="mb-2 text-xl font-semibold">Open sign-in again</h1>
      <p class="mb-6">Sign-in to your account was paused after several wrong passwords or codes. If this was you, open it again now.</p>
      <pz-problem-alert class="mb-4 block" [problem]="problem()" />
      <button nz-button nzType="primary" nzBlock type="button" [nzLoading]="busy()" (click)="unlock()">Open sign-in</button>
      <p class="mt-6 text-sm">
        Not you? Nobody has signed in. To be safe, <a routerLink="/forgot-password" class="pz-link">choose a new password</a>.
      </p>
    }
  `,
})
export class UnlockPage implements OnInit {
  private readonly auth = inject(AuthService);
  protected token: string | null = null;
  protected readonly busy = signal(false);
  protected readonly done = signal(false);
  protected readonly problem = signal<ApiProblem | null>(null);

  ngOnInit(): void {
    this.token = takeFragmentToken();
  }

  protected async unlock(): Promise<void> {
    if (this.token === null) return;
    this.busy.set(true);
    this.problem.set(null);
    try {
      await this.auth.unlock(this.token);
      this.done.set(true);
    } catch (error) {
      this.problem.set(toProblem(error));
    } finally {
      this.busy.set(false);
    }
  }
}
