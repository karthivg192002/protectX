import { Component, OnInit, inject, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { NzButtonModule } from 'ng-zorro-antd/button';
import { NzFormModule } from 'ng-zorro-antd/form';
import { NzInputModule } from 'ng-zorro-antd/input';
import { NzResultModule } from 'ng-zorro-antd/result';
import { ApiProblem, toProblem } from '../../core/api/problem';
import { AuthService } from '../../core/auth/auth.service';
import { takeFragmentToken } from '../../core/fragment-token';
import { PASSWORD_MAX, PASSWORD_MIN, valid } from '../../shared/forms';
import { ProblemAlertComponent } from '../../shared/problem-alert.component';

/** Opened from the email link /reset-password#token=... */
@Component({
  selector: 'pz-reset-password-page',
  imports: [ReactiveFormsModule, RouterLink, NzFormModule, NzInputModule, NzButtonModule, NzResultModule, ProblemAlertComponent],
  template: `
    @if (done()) {
      <nz-result nzStatus="success" nzTitle="Password changed" nzSubTitle="All your sessions were signed out. Sign in with the new password.">
        <div nz-result-extra><a routerLink="/login" class="pz-link">Sign in</a></div>
      </nz-result>
    } @else if (token === null) {
      <nz-result nzStatus="warning" nzTitle="This link does not work" nzSubTitle="Ask for a new link to choose a password.">
        <div nz-result-extra><a routerLink="/forgot-password" class="pz-link">Ask for a new link</a></div>
      </nz-result>
    } @else {
      <h1 class="mb-6 text-xl font-semibold">Choose a new password</h1>
      <pz-problem-alert class="mb-4 block" [problem]="problem()" />
      <form nz-form nzLayout="vertical" [formGroup]="form" (ngSubmit)="submit()">
        <nz-form-item>
          <nz-form-label nzFor="password" nzRequired>New password</nz-form-label>
          <nz-form-control [nzErrorTip]="tip" [nzExtra]="tip">
            <input nz-input id="password" type="password" formControlName="password" autocomplete="new-password" />
          </nz-form-control>
        </nz-form-item>
        <button nz-button nzType="primary" nzBlock type="submit" [nzLoading]="busy()">Change password</button>
      </form>
      @if (problem()?.fieldErrors?.['token']) {
        <p class="mt-6 text-sm"><a routerLink="/forgot-password" class="pz-link">Ask for a new link</a></p>
      }
    }
  `,
})
export class ResetPasswordPage implements OnInit {
  private readonly auth = inject(AuthService);
  protected token: string | null = null;
  protected readonly tip = `At least ${PASSWORD_MIN} characters. Two-step sign-in stays on.`;
  protected readonly form = inject(NonNullableFormBuilder).group({
    password: ['', [Validators.required, Validators.minLength(PASSWORD_MIN), Validators.maxLength(PASSWORD_MAX)]],
  });
  protected readonly busy = signal(false);
  protected readonly done = signal(false);
  protected readonly problem = signal<ApiProblem | null>(null);

  ngOnInit(): void {
    this.token = takeFragmentToken();
  }

  protected async submit(): Promise<void> {
    if (!valid(this.form) || this.token === null) return;
    this.busy.set(true);
    this.problem.set(null);
    try {
      await this.auth.resetPassword(this.token, this.form.getRawValue().password);
      this.done.set(true);
    } catch (error) {
      this.problem.set(toProblem(error));
    } finally {
      this.busy.set(false);
    }
  }
}
