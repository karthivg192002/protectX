import { Component, OnInit, inject, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { NzButtonModule } from 'ng-zorro-antd/button';
import { NzFormModule } from 'ng-zorro-antd/form';
import { NzInputModule } from 'ng-zorro-antd/input';
import { NzResultModule } from 'ng-zorro-antd/result';
import { ApiProblem, fieldError, toProblem } from '../../core/api/problem';
import { AuthService } from '../../core/auth/auth.service';
import { takeFragmentToken } from '../../core/fragment-token';
import { PASSWORD_MAX, valid } from '../../shared/forms';
import { ProblemAlertComponent } from '../../shared/problem-alert.component';

/**
 * Opened from the email link /verify-email#token=... The link alone does not activate the account: the user also
 * enters the password of the registration, so that someone else who registered the same address cannot take it over.
 */
@Component({
  selector: 'pz-verify-email-page',
  imports: [ReactiveFormsModule, RouterLink, NzButtonModule, NzFormModule, NzInputModule, NzResultModule, ProblemAlertComponent],
  template: `
    <div aria-live="polite">
      @switch (state()) {
        @case ('form') {
          <h1 class="mb-2 text-2xl font-semibold">Confirm your email address</h1>
          <p class="mb-6 text-ink-muted">Enter the password you chose when you registered. This makes sure the account is yours.</p>
          <pz-problem-alert class="mb-4 block" [problem]="problem()" />
          <form nz-form nzLayout="vertical" [formGroup]="form" (ngSubmit)="submit()">
            <nz-form-item>
              <nz-form-label nzFor="password" nzRequired>Password</nz-form-label>
              <nz-form-control nzErrorTip="Enter your password.">
                <input nz-input id="password" type="password" formControlName="password" autocomplete="current-password" />
              </nz-form-control>
            </nz-form-item>
            <button nz-button nzType="primary" nzBlock type="submit" [nzLoading]="busy()">Confirm</button>
          </form>
        }
        @case ('done') {
          <nz-result nzStatus="success" nzTitle="Email address confirmed" nzSubTitle="You can sign in now.">
            <div nz-result-extra><a routerLink="/login" class="pz-link">Sign in</a></div>
          </nz-result>
        }
        @default {
          <nz-result nzStatus="warning" nzTitle="This link does not work" [nzSubTitle]="message()">
            <div nz-result-extra><a routerLink="/register" class="pz-link">Register again for a new link</a></div>
          </nz-result>
        }
      }
    </div>
  `,
})
export class VerifyEmailPage implements OnInit {
  private readonly auth = inject(AuthService);
  protected readonly state = signal<'form' | 'done' | 'failed'>('form');
  protected readonly message = signal('It may have been used already or have expired.');
  protected readonly busy = signal(false);
  protected readonly problem = signal<ApiProblem | null>(null);
  protected readonly form = inject(NonNullableFormBuilder).group({
    password: ['', [Validators.required, Validators.maxLength(PASSWORD_MAX)]],
  });
  private token: string | null = null;

  ngOnInit(): void {
    this.token = takeFragmentToken();
    if (this.token === null) this.state.set('failed');
  }

  protected async submit(): Promise<void> {
    if (!valid(this.form) || this.token === null) return;
    this.busy.set(true);
    this.problem.set(null);
    try {
      await this.auth.verifyEmail(this.token, this.form.getRawValue().password);
      this.state.set('done');
    } catch (error) {
      const problem = toProblem(error);
      if (fieldError(problem, 'token')) {
        this.state.set('failed');
      } else {
        // A wrong password keeps the link usable; transient errors can be retried.
        this.problem.set(fieldError(problem, 'password') ? { ...problem, message: fieldError(problem, 'password')!, fieldErrors: {} } : problem);
      }
    } finally {
      this.busy.set(false);
    }
  }
}
