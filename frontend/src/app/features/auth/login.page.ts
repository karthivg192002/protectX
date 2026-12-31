import { Component, inject, input, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { NzAlertModule } from 'ng-zorro-antd/alert';
import { NzButtonModule } from 'ng-zorro-antd/button';
import { NzFormModule } from 'ng-zorro-antd/form';
import { NzInputModule } from 'ng-zorro-antd/input';
import { ApiProblem, toProblem } from '../../core/api/problem';
import { AuthService } from '../../core/auth/auth.service';
import { safeReturnUrl } from '../../core/guards';
import { valid } from '../../shared/forms';
import { ProblemAlertComponent } from '../../shared/problem-alert.component';

@Component({
  selector: 'pz-login-page',
  imports: [ReactiveFormsModule, RouterLink, NzFormModule, NzInputModule, NzButtonModule, NzAlertModule, ProblemAlertComponent],
  template: `
    @if (challenge() === null) {
      <h1 class="mb-6 text-xl font-semibold">Sign in</h1>
      @if (ended()) {
        <nz-alert class="mb-4 block" nzType="info" nzMessage="Your session ended. Sign in again to continue." />
      }
      <pz-problem-alert class="mb-4 block" [problem]="problem()" />
      <form nz-form nzLayout="vertical" [formGroup]="credentials" (ngSubmit)="signIn()">
        <nz-form-item>
          <nz-form-label nzFor="email" nzRequired>Email</nz-form-label>
          <nz-form-control nzErrorTip="Enter your email address.">
            <input nz-input id="email" type="email" formControlName="email" autocomplete="username" />
          </nz-form-control>
        </nz-form-item>
        <nz-form-item>
          <nz-form-label nzFor="password" nzRequired>Password</nz-form-label>
          <nz-form-control nzErrorTip="Enter your password.">
            <input nz-input id="password" type="password" formControlName="password" autocomplete="current-password" />
          </nz-form-control>
        </nz-form-item>
        <button nz-button nzType="primary" nzBlock type="submit" [nzLoading]="busy()">Sign in</button>
      </form>
      <p class="mt-6 flex justify-between text-sm">
        <a routerLink="/forgot-password" class="pz-link">Forgot password?</a>
        <a routerLink="/register" class="pz-link">Create an account</a>
      </p>
    } @else {
      <h1 class="mb-2 text-xl font-semibold">Two-step sign-in</h1>
      <p class="mb-6 text-ink-muted">Enter the 6-digit code from your authenticator app, or one of your recovery codes.</p>
      <pz-problem-alert class="mb-4 block" [problem]="problem()" />
      <form nz-form nzLayout="vertical" [formGroup]="second" (ngSubmit)="verify()">
        <nz-form-item>
          <nz-form-label nzFor="code" nzRequired>Code</nz-form-label>
          <nz-form-control nzErrorTip="Enter the code.">
            <input nz-input id="code" formControlName="code" autocomplete="one-time-code" inputmode="numeric" class="font-mono" />
          </nz-form-control>
        </nz-form-item>
        <button nz-button nzType="primary" nzBlock type="submit" [nzLoading]="busy()">Verify</button>
      </form>
      <p class="mt-6 text-sm"><button nz-button nzType="link" type="button" class="p-0" (click)="restart()">Use another account</button></p>
    }
  `,
})
export class LoginPage {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly forms = inject(NonNullableFormBuilder);

  /** From the query string (withComponentInputBinding). */
  readonly returnUrl = input<string>();
  readonly ended = input<string>();

  protected readonly credentials = this.forms.group({
    email: ['', [Validators.required, Validators.maxLength(254)]],
    password: ['', [Validators.required, Validators.maxLength(128)]],
  });
  protected readonly second = this.forms.group({ code: ['', [Validators.required, Validators.maxLength(50)]] });
  protected readonly challenge = signal<string | null>(null);
  protected readonly busy = signal(false);
  protected readonly problem = signal<ApiProblem | null>(null);

  protected async signIn(): Promise<void> {
    if (!valid(this.credentials)) return;
    const { email, password } = this.credentials.getRawValue();
    await this.run(async () => {
      const mfa = await this.auth.login(email.trim(), password);
      if (mfa) {
        this.challenge.set(mfa.challengeId);
        this.credentials.controls.password.reset();
        queueMicrotask(() => document.getElementById('code')?.focus());
      } else await this.done();
    });
  }

  protected async verify(): Promise<void> {
    const challengeId = this.challenge();
    if (!valid(this.second) || challengeId === null) return;
    await this.run(async () => {
      await this.auth.verifyMfa(challengeId, this.second.getRawValue().code);
      await this.done();
    });
  }

  protected restart(): void {
    this.challenge.set(null);
    this.second.reset();
    this.problem.set(null);
  }

  private async done(): Promise<void> {
    await this.router.navigateByUrl(safeReturnUrl(this.returnUrl()));
  }

  private async run(work: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    this.problem.set(null);
    try {
      await work();
    } catch (error) {
      const problem = toProblem(error);
      // An expired challenge cannot be retried with another code.
      if (problem.code === 'invalid_challenge') this.restart();
      this.problem.set(problem);
    } finally {
      this.busy.set(false);
    }
  }
}

