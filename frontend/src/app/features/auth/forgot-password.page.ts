import { Component, inject, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { NzButtonModule } from 'ng-zorro-antd/button';
import { NzFormModule } from 'ng-zorro-antd/form';
import { NzInputModule } from 'ng-zorro-antd/input';
import { NzResultModule } from 'ng-zorro-antd/result';
import { ApiProblem, toProblem } from '../../core/api/problem';
import { AuthService } from '../../core/auth/auth.service';
import { valid } from '../../shared/forms';
import { ProblemAlertComponent } from '../../shared/problem-alert.component';

@Component({
  selector: 'pz-forgot-password-page',
  imports: [ReactiveFormsModule, RouterLink, NzFormModule, NzInputModule, NzButtonModule, NzResultModule, ProblemAlertComponent],
  template: `
    @if (sent()) {
      <nz-result
        nzStatus="info"
        nzTitle="Check your email"
        nzSubTitle="If an account uses this address, we sent a link to choose a new password. It works once, for 30 minutes."
      >
        <div nz-result-extra><a routerLink="/login" class="pz-link">Back to sign in</a></div>
      </nz-result>
    } @else {
      <h1 class="mb-2 text-xl font-semibold">Forgot your password?</h1>
      <p class="mb-6 text-ink-muted">Enter your email address and we will send you a link to choose a new one.</p>
      <pz-problem-alert class="mb-4 block" [problem]="problem()" />
      <form nz-form nzLayout="vertical" [formGroup]="form" (ngSubmit)="submit()">
        <nz-form-item>
          <nz-form-label nzFor="email" nzRequired>Email</nz-form-label>
          <nz-form-control nzErrorTip="Enter a valid email address.">
            <input nz-input id="email" type="email" formControlName="email" autocomplete="email" />
          </nz-form-control>
        </nz-form-item>
        <button nz-button nzType="primary" nzBlock type="submit" [nzLoading]="busy()">Send link</button>
      </form>
      <p class="mt-6 text-sm"><a routerLink="/login" class="pz-link">Back to sign in</a></p>
    }
  `,
})
export class ForgotPasswordPage {
  private readonly auth = inject(AuthService);
  protected readonly form = inject(NonNullableFormBuilder).group({
    email: ['', [Validators.required, Validators.email, Validators.maxLength(254)]],
  });
  protected readonly busy = signal(false);
  protected readonly sent = signal(false);
  protected readonly problem = signal<ApiProblem | null>(null);

  protected async submit(): Promise<void> {
    if (!valid(this.form)) return;
    this.busy.set(true);
    this.problem.set(null);
    try {
      await this.auth.forgotPassword(this.form.getRawValue().email.trim());
      this.sent.set(true);
    } catch (error) {
      this.problem.set(toProblem(error));
    } finally {
      this.busy.set(false);
    }
  }
}
