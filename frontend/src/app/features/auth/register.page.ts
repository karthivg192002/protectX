import { Component, inject, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { NzButtonModule } from 'ng-zorro-antd/button';
import { NzFormModule } from 'ng-zorro-antd/form';
import { NzInputModule } from 'ng-zorro-antd/input';
import { NzResultModule } from 'ng-zorro-antd/result';
import { ApiProblem, toProblem } from '../../core/api/problem';
import { AuthService } from '../../core/auth/auth.service';
import { PASSWORD_MAX, PASSWORD_MIN, valid } from '../../shared/forms';
import { ProblemAlertComponent } from '../../shared/problem-alert.component';

@Component({
  selector: 'pz-register-page',
  imports: [ReactiveFormsModule, RouterLink, NzFormModule, NzInputModule, NzButtonModule, NzResultModule, ProblemAlertComponent],
  template: `
    @if (sentTo(); as address) {
      <nz-result nzStatus="success" nzTitle="Check your email" [nzSubTitle]="'We sent a link to ' + address + '. Open it to finish creating your account.'">
        <div nz-result-extra><a routerLink="/login" class="pz-link">Back to sign in</a></div>
      </nz-result>
    } @else {
      <h1 class="mb-6 text-xl font-semibold">Create an account</h1>
      <pz-problem-alert class="mb-4 block" [problem]="problem()" />
      <form nz-form nzLayout="vertical" [formGroup]="form" (ngSubmit)="submit()">
        <nz-form-item>
          <nz-form-label nzFor="displayName" nzRequired>Your name</nz-form-label>
          <nz-form-control nzErrorTip="Enter your name (up to 200 characters).">
            <input nz-input id="displayName" formControlName="displayName" autocomplete="name" />
          </nz-form-control>
        </nz-form-item>
        <nz-form-item>
          <nz-form-label nzFor="email" nzRequired>Email</nz-form-label>
          <nz-form-control nzErrorTip="Enter a valid email address.">
            <input nz-input id="email" type="email" formControlName="email" autocomplete="email" />
          </nz-form-control>
        </nz-form-item>
        <nz-form-item>
          <nz-form-label nzFor="password" nzRequired>Password</nz-form-label>
          <nz-form-control [nzErrorTip]="passwordTip" [nzExtra]="passwordTip">
            <input nz-input id="password" type="password" formControlName="password" autocomplete="new-password" />
          </nz-form-control>
        </nz-form-item>
        <button nz-button nzType="primary" nzBlock type="submit" [nzLoading]="busy()">Create account</button>
      </form>
      <p class="mt-6 text-sm">Already have an account? <a routerLink="/login" class="pz-link">Sign in</a></p>
    }
  `,
})
export class RegisterPage {
  private readonly auth = inject(AuthService);
  protected readonly passwordTip = `At least ${PASSWORD_MIN} characters. A long phrase is easiest to remember. Known leaked passwords are refused.`;
  protected readonly form = inject(NonNullableFormBuilder).group({
    displayName: ['', [Validators.required, Validators.maxLength(200), Validators.pattern(/.*\S.*/)]],
    email: ['', [Validators.required, Validators.email, Validators.maxLength(254)]],
    password: ['', [Validators.required, Validators.minLength(PASSWORD_MIN), Validators.maxLength(PASSWORD_MAX)]],
  });
  protected readonly busy = signal(false);
  protected readonly problem = signal<ApiProblem | null>(null);
  protected readonly sentTo = signal<string | null>(null);

  protected async submit(): Promise<void> {
    if (!valid(this.form)) return;
    const { displayName, email, password } = this.form.getRawValue();
    this.busy.set(true);
    this.problem.set(null);
    try {
      // The answer is the same whether or not the address already has an account, so it reveals nothing.
      await this.auth.register(email.trim(), password, displayName.trim());
      this.sentTo.set(email.trim());
    } catch (error) {
      this.problem.set(toProblem(error));
    } finally {
      this.busy.set(false);
    }
  }
}
