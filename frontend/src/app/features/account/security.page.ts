import { DatePipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Component, Injector, OnInit, afterNextRender, inject, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { NzAlertModule } from 'ng-zorro-antd/alert';
import { NzButtonModule } from 'ng-zorro-antd/button';
import { NzFormModule } from 'ng-zorro-antd/form';
import { NzInputModule } from 'ng-zorro-antd/input';
import { NzPopconfirmModule } from 'ng-zorro-antd/popconfirm';
import { NzQRCodeModule } from 'ng-zorro-antd/qr-code';
import { NzTableModule } from 'ng-zorro-antd/table';
import { NzTagModule } from 'ng-zorro-antd/tag';
import { firstValueFrom } from 'rxjs';
import { ApiProblem, toProblem } from '../../core/api/problem';
import { API, MfaEnrolResponse, Page, SessionResponse } from '../../core/api/types';
import { AuthService } from '../../core/auth/auth.service';
import { TenantService } from '../../core/tenant/tenant.service';
import { describeDevice } from '../../shared/device';
import { valid } from '../../shared/forms';
import { ProblemAlertComponent } from '../../shared/problem-alert.component';

type Step = 'idle' | 'password' | 'scan' | 'codes' | 'off';

@Component({
  selector: 'pz-security-page',
  imports: [
    DatePipe, ReactiveFormsModule, NzAlertModule, NzButtonModule, NzFormModule, NzInputModule, NzPopconfirmModule, NzQRCodeModule,
    NzTableModule, NzTagModule, ProblemAlertComponent,
  ],
  template: `
    <h1 class="mb-6 text-2xl font-semibold">Account security</h1>

    <section aria-labelledby="mfa-heading" class="mb-10 rounded-pz border border-line bg-surface p-6">
      <h2 id="mfa-heading" class="mb-2 text-lg font-semibold">Two-step sign-in</h2>
      @if (auth.user(); as user) {
        <p class="mb-4">
          Status:
          @if (user.mfaEnabled) {
            <nz-tag nzColor="success">On</nz-tag>
          } @else {
            <nz-tag nzColor="warning">Off</nz-tag>
          }
        </p>
      }
      <pz-problem-alert class="mb-4 block max-w-lg" [problem]="mfaProblem()" />

      @switch (step()) {
        @case ('idle') {
          <p class="mb-4 max-w-2xl text-ink-muted">
            Sign-in then needs a code from an authenticator app on your phone as well as your password.
            @if (auth.user()?.mfaEnabled) {
              Setting up a new app replaces the old one; this needs a session that passed two-step sign-in.
            }
          </p>
          <button nz-button nzType="primary" type="button" (click)="begin()">
            {{ auth.user()?.mfaEnabled ? 'Use a new authenticator app' : 'Set up two-step sign-in' }}
          </button>
          @if (auth.user()?.mfaEnabled && !auth.user()?.platformOperator) {
            <button nz-button nzDanger type="button" class="ml-2" (click)="beginOff()">Turn off</button>
          }
        }
        @case ('password') {
          <form nz-form nzLayout="vertical" class="max-w-sm" [formGroup]="passwordForm" (ngSubmit)="enrol()">
            <nz-form-item>
              <nz-form-label nzFor="mfa-password" nzRequired>Confirm with your password</nz-form-label>
              <nz-form-control nzErrorTip="Enter your password.">
                <input nz-input id="mfa-password" type="password" formControlName="password" autocomplete="current-password" />
              </nz-form-control>
            </nz-form-item>
            <button nz-button nzType="primary" type="submit" [nzLoading]="busy()">Continue</button>
            <button nz-button nzType="link" type="button" (click)="cancel()">Cancel</button>
          </form>
        }
        @case ('off') {
          <p class="mb-4 max-w-2xl">
            Your password alone is then enough to sign in, and your recovery codes stop working. As an Owner, Admin or Analyst you cannot use
            your organizations until you set it up again.
          </p>
          <form nz-form nzLayout="vertical" class="max-w-sm" [formGroup]="offForm" (ngSubmit)="turnOff()">
            <nz-form-item>
              <nz-form-label nzFor="off-password" nzRequired>Password</nz-form-label>
              <nz-form-control nzErrorTip="Enter your password.">
                <input nz-input id="off-password" type="password" formControlName="password" autocomplete="current-password" />
              </nz-form-control>
            </nz-form-item>
            <nz-form-item>
              <nz-form-label nzFor="off-code" nzRequired>Code from the app, or a recovery code</nz-form-label>
              <nz-form-control nzErrorTip="Enter a code.">
                <input nz-input id="off-code" formControlName="code" autocomplete="one-time-code" class="font-mono" />
              </nz-form-control>
            </nz-form-item>
            <button nz-button nzType="primary" nzDanger type="submit" [nzLoading]="busy()">Turn off two-step sign-in</button>
            <button nz-button nzType="link" type="button" (click)="cancel()">Cancel</button>
          </form>
        }
        @case ('scan') {
          @if (enrolment(); as e) {
            <ol class="mb-4 max-w-2xl list-decimal space-y-2 pl-5">
              <li>Open your authenticator app and scan this code.</li>
              <li>If you cannot scan it, enter this key instead: <code class="font-mono select-all break-all">{{ e.secret }}</code></li>
              <li>Enter the 6-digit code the app shows.</li>
            </ol>
            <nz-qrcode class="mb-4" [nzValue]="e.uri" nzLevel="M" />
            <form nz-form nzLayout="vertical" class="max-w-sm" [formGroup]="codeForm" (ngSubmit)="confirm()">
              <nz-form-item>
                <nz-form-label nzFor="mfa-code" nzRequired>Code from the app</nz-form-label>
                <nz-form-control nzErrorTip="Enter the 6-digit code.">
                  <input nz-input id="mfa-code" formControlName="code" autocomplete="one-time-code" inputmode="numeric" class="font-mono" />
                </nz-form-control>
              </nz-form-item>
              <button nz-button nzType="primary" type="submit" [nzLoading]="busy()">Turn on</button>
              <button nz-button nzType="link" type="button" (click)="cancel()">Cancel</button>
            </form>
          }
        }
        @case ('codes') {
          <nz-alert
            class="mb-4 block max-w-2xl"
            nzType="success"
            nzShowIcon
            nzMessage="Two-step sign-in is on."
            nzDescription="Save these recovery codes somewhere safe, such as a password manager. Each works once if you lose your phone. They are shown only now; earlier codes no longer work. Your other devices were signed out."
          />
          <ul class="mb-4 grid max-w-md list-none grid-cols-2 gap-2 p-0 font-mono" aria-label="Recovery codes">
            @for (code of recoveryCodes(); track code) {
              <li class="rounded-pz border border-line bg-surface-muted px-3 py-1 select-all">{{ code }}</li>
            }
          </ul>
          <button nz-button type="button" (click)="copyCodes()">{{ copied() ? 'Copied' : 'Copy codes' }}</button>
          <button nz-button nzType="primary" type="button" class="ml-2" (click)="finish()">I saved them</button>
        }
      }
    </section>

    <section aria-labelledby="sessions-heading" class="rounded-pz border border-line bg-surface p-6">
      <h2 id="sessions-heading" class="mb-4 text-lg font-semibold">Where you are signed in</h2>
      <pz-problem-alert class="mb-4 block" [problem]="sessionsProblem()" [retryable]="true" (retry)="loadSessions()" />
      <nz-table #table [nzData]="sessions()" [nzLoading]="sessionsLoading()" [nzFrontPagination]="false" nzSize="small" [nzNoResult]="'No sessions'">
        <thead>
          <tr>
            <th scope="col">Device</th>
            <th scope="col">Address</th>
            <th scope="col">Signed in</th>
            <th scope="col">Ends</th>
            <th scope="col"><span class="sr-only">Actions</span></th>
          </tr>
        </thead>
        <tbody>
          @for (session of table.data; track session.id) {
            <tr>
              <td [title]="session.device">{{ device(session.device) }} @if (session.current) {<nz-tag nzColor="blue">This device</nz-tag>}</td>
              <td class="font-mono">{{ session.ip }}</td>
              <td>{{ session.createdAt | date: 'medium' }}</td>
              <td>{{ session.expiresAt | date: 'mediumDate' }}</td>
              <td class="text-right">
                <button
                  nz-button
                  nzSize="small"
                  nzDanger
                  type="button"
                  nz-popconfirm
                  [nzPopconfirmTitle]="session.current ? 'Sign out on this device?' : 'Sign out this session?'"
                  (nzOnConfirm)="revoke(session)"
                  [attr.aria-label]="'Sign out session on ' + device(session.device)"
                >
                  Sign out
                </button>
              </td>
            </tr>
          }
        </tbody>
      </nz-table>
    </section>
  `,
})
export class SecurityPage implements OnInit {
  protected readonly auth = inject(AuthService);
  private readonly tenant = inject(TenantService);
  private readonly http = inject(HttpClient);
  private readonly forms = inject(NonNullableFormBuilder);
  private readonly injector = inject(Injector);

  protected readonly step = signal<Step>('idle');
  protected readonly busy = signal(false);
  protected readonly mfaProblem = signal<ApiProblem | null>(null);
  protected readonly enrolment = signal<MfaEnrolResponse | null>(null);
  protected readonly recoveryCodes = signal<string[]>([]);
  protected readonly copied = signal(false);
  protected readonly passwordForm = this.forms.group({ password: ['', [Validators.required, Validators.maxLength(128)]] });
  protected readonly codeForm = this.forms.group({ code: ['', [Validators.required, Validators.pattern(/^\s*\d{6}\s*$/)]] });

  protected readonly offForm = this.forms.group({
    password: ['', [Validators.required, Validators.maxLength(128)]],
    code: ['', [Validators.required, Validators.maxLength(50)]],
  });

  protected readonly device = describeDevice;
  protected readonly sessions = signal<SessionResponse[]>([]);
  protected readonly sessionsLoading = signal(true);
  protected readonly sessionsProblem = signal<ApiProblem | null>(null);

  ngOnInit(): void {
    void this.loadSessions();
  }

  protected begin(): void {
    this.mfaProblem.set(null);
    this.step.set('password');
    this.focusSoon('mfa-password');
  }

  protected beginOff(): void {
    this.mfaProblem.set(null);
    this.step.set('off');
    this.focusSoon('off-password');
  }

  protected async turnOff(): Promise<void> {
    if (!valid(this.offForm)) return;
    await this.mfaStep(async () => {
      const { password, code } = this.offForm.getRawValue();
      await this.auth.disableMfa(password, code);
      this.offForm.reset();
      this.step.set('idle');
      const id = this.tenant.currentId();
      if (id) await this.tenant.select(id);
    });
  }

  /** Once the form is drawn. */
  private focusSoon(id: string): void {
    afterNextRender(() => document.getElementById(id)?.focus(), { injector: this.injector });
  }

  protected cancel(): void {
    this.step.set('idle');
    this.enrolment.set(null);
    this.passwordForm.reset();
    this.codeForm.reset();
    this.offForm.reset();
    this.mfaProblem.set(null);
  }

  protected async enrol(): Promise<void> {
    if (!valid(this.passwordForm)) return;
    await this.mfaStep(async () => {
      this.enrolment.set(await this.auth.enrolMfa(this.passwordForm.getRawValue().password));
      this.passwordForm.reset();
      this.step.set('scan');
      // ng-zorro draws the code on a canvas with role="img" and no name.
      afterNextRender(() => document.querySelector('nz-qrcode canvas')?.setAttribute('aria-label', 'QR code for the authenticator app'), {
        injector: this.injector,
      });
    });
  }

  protected async confirm(): Promise<void> {
    if (!valid(this.codeForm)) return;
    await this.mfaStep(async () => {
      this.recoveryCodes.set(await this.auth.confirmMfa(this.codeForm.getRawValue().code));
      this.enrolment.set(null);
      this.codeForm.reset();
      this.step.set('codes');
      // Confirming signs out the other devices.
      await this.loadSessions();
      // Roles that need MFA work now; reload what the organization allows.
      const id = this.tenant.currentId();
      if (id) await this.tenant.select(id);
    });
  }

  protected async copyCodes(): Promise<void> {
    await navigator.clipboard.writeText(this.recoveryCodes().join('\n'));
    this.copied.set(true);
  }

  protected finish(): void {
    this.recoveryCodes.set([]);
    this.copied.set(false);
    this.step.set('idle');
  }

  async loadSessions(): Promise<void> {
    this.sessionsLoading.set(true);
    this.sessionsProblem.set(null);
    try {
      const page = await firstValueFrom(this.http.get<Page<SessionResponse>>(`${API}/auth/sessions`, { params: { limit: 100 } }));
      this.sessions.set(page.items);
    } catch (error) {
      this.sessionsProblem.set(toProblem(error));
    } finally {
      this.sessionsLoading.set(false);
    }
  }

  protected async revoke(session: SessionResponse): Promise<void> {
    try {
      await firstValueFrom(this.http.delete(`${API}/auth/sessions/${session.id}`));
      if (session.current) await this.auth.logout();
      else this.sessions.update((list) => list.filter((s) => s.id !== session.id));
    } catch (error) {
      this.sessionsProblem.set(toProblem(error));
    }
  }

  private async mfaStep(work: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    this.mfaProblem.set(null);
    try {
      await work();
    } catch (error) {
      this.mfaProblem.set(toProblem(error));
    } finally {
      this.busy.set(false);
    }
  }
}
