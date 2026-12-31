import { DatePipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Component, ElementRef, OnDestroy, OnInit, inject, signal, viewChild } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { NzAlertModule } from 'ng-zorro-antd/alert';
import { NzButtonModule } from 'ng-zorro-antd/button';
import { NzInputModule } from 'ng-zorro-antd/input';
import { NzSelectModule } from 'ng-zorro-antd/select';
import { NzTableModule } from 'ng-zorro-antd/table';
import { NzTagModule } from 'ng-zorro-antd/tag';
import { firstValueFrom } from 'rxjs';
import { ApiProblem, toProblem } from '../../core/api/problem';
import { AuthService } from '../../core/auth/auth.service';
import { API, Page, PlatformUserResponse } from '../../core/api/types';
import { CursorList } from '../../shared/cursor-list';
import { ProblemAlertComponent } from '../../shared/problem-alert.component';
import { PlatformStateComponent } from './platform-state.component';

export type PlatformUserAction = 'disable' | 'enable' | 'unlock' | 'end-sessions' | 'reset-mfa';

export const USER_ACTIONS: Record<PlatformUserAction, { label: string; explain: string; done: string }> = {
  unlock: { label: 'Unlock', explain: 'Ends every sign-in lock of this account, for all addresses.', done: 'Sign-in is unlocked.' },
  'end-sessions': { label: 'Sign out everywhere', explain: 'Ends every session of this account. The user can sign in again.', done: 'The user is signed out everywhere.' },
  'reset-mfa': {
    label: 'Reset two-step',
    explain: 'For a user who lost the app and the recovery codes. Make sure that it is really this person. Removes two-step sign-in and signs the user out everywhere; the password alone is then enough until they set it up again. The user gets an email.',
    done: 'Two-step sign-in is removed.',
  },
  disable: { label: 'Disable', explain: 'Signs the user out everywhere and stops every further sign-in. The user gets an email.', done: 'The account is disabled.' },
  enable: { label: 'Enable', explain: 'Lets the user sign in again. The user gets an email.', done: 'The account is enabled.' },
};

/** Which actions make sense for a user, in the order of the buttons. */
export function actionsFor(user: PlatformUserResponse, me: string | undefined): PlatformUserAction[] {
  if (user.id === me) return [];
  const actions: PlatformUserAction[] = [];
  if (user.lockedUntil || Number(user.lockedAddresses) > 0) actions.push('unlock');
  if (user.status === 'disabled') actions.push('enable');
  else {
    actions.push('end-sessions');
    if (user.mfaEnabled && !user.platformOperator) actions.push('reset-mfa');
    if (!user.platformOperator) actions.push('disable');
  }
  return actions;
}

/** All users, with sign-in locks, and the actions of platform operators. Every action asks for a reason. */
@Component({
  selector: 'pz-platform-users-page',
  imports: [DatePipe, FormsModule, NzAlertModule, NzButtonModule, NzInputModule, NzSelectModule, NzTableModule, NzTagModule, ProblemAlertComponent, PlatformStateComponent],
  template: `
    <pz-platform-state>
      <h1 class="mb-1 text-2xl font-semibold">Users</h1>
      <p class="mb-4 text-ink-muted">Every account on the platform. Your own account is changed under Account security, not here.</p>

      <form class="mb-4 grid grid-cols-1 gap-3 sm:grid-cols-3" role="search" aria-label="Search users" (submit)="$event.preventDefault()">
        <div class="sm:col-span-2">
          <label for="user-search" class="mb-1 block text-sm">Email or name</label>
          <input nz-input id="user-search" name="search" maxlength="100" [(ngModel)]="search" (ngModelChange)="searchSoon()" autocomplete="off" />
        </div>
        <div>
          <label for="user-status" class="mb-1 block text-sm">Status</label>
          <nz-select nzId="user-status" class="w-full" nzAllowClear nzPlaceHolder="All" [(ngModel)]="status" name="status" (ngModelChange)="list.reload()">
            <nz-option nzValue="active" nzLabel="Active" />
            <nz-option nzValue="pending" nzLabel="Email not confirmed" />
            <nz-option nzValue="disabled" nzLabel="Disabled" />
          </nz-select>
        </div>
      </form>

      <div aria-live="polite">
        @if (done(); as message) {
          <nz-alert class="mb-4 block" nzType="success" nzShowIcon [nzMessage]="message" nzCloseable (nzOnClose)="done.set(null)" />
        }
      </div>

      @if (pending(); as p) {
        <section #confirmBox tabindex="-1" class="mb-4 rounded-pz border border-line bg-surface p-4" aria-labelledby="confirm-title">
          <h2 id="confirm-title" class="mb-1 text-lg font-semibold">{{ actions[p.action].label }}: {{ p.user.email }}</h2>
          <p class="mb-3">{{ actions[p.action].explain }}</p>
          <pz-problem-alert class="mb-3 block" [problem]="actionProblem()" />
          <form (ngSubmit)="confirm()">
            <label for="action-reason" class="mb-1 block text-sm">Reason (recorded in the platform activity)</label>
            <input nz-input id="action-reason" name="reason" required minlength="3" maxlength="500" [(ngModel)]="reason" autocomplete="off" />
            <div class="mt-3 flex gap-2">
              <button nz-button nzType="primary" [nzDanger]="p.action === 'disable' || p.action === 'reset-mfa'" type="submit" [nzLoading]="busy()" [disabled]="reason.trim().length < 3">
                {{ actions[p.action].label }}
              </button>
              <button nz-button type="button" (click)="cancel()">Cancel</button>
            </div>
          </form>
        </section>
      }

      <pz-problem-alert class="mb-4 block" [problem]="list.problem()" [retryable]="true" (retry)="list.reload()" />
      @if (list.loaded() && list.items().length === 0) {
        <p class="rounded-pz border border-line bg-surface p-6 text-ink-muted">No users{{ search || status ? ' match these filters' : ' yet' }}.</p>
      } @else {
        <nz-table #table [nzData]="list.items()" [nzFrontPagination]="false" [nzShowPagination]="false" [nzLoading]="!list.loaded() && list.loading()" nzSize="middle" [nzScroll]="{ x: '960px' }">
          <caption class="sr-only">Users, newest first</caption>
          <thead>
            <tr>
              <th scope="col">User</th>
              <th scope="col">Status</th>
              <th scope="col">Two-step</th>
              <th scope="col">Last sign-in</th>
              <th scope="col">Registered</th>
              <th scope="col"><span class="sr-only">Actions</span></th>
            </tr>
          </thead>
          <tbody>
            @for (u of table.data; track u.id) {
              <tr>
                <td>
                  {{ u.displayName }}
                  <span class="block text-sm text-ink-muted">{{ u.email }}</span>
                </td>
                <td>
                  <span class="flex flex-wrap gap-1">
                    <nz-tag [nzColor]="u.status === 'active' ? 'success' : u.status === 'disabled' ? 'error' : 'default'">{{ statusLabel(u.status) }}</nz-tag>
                    @if (u.lockedUntil) {
                      <nz-tag nzColor="warning">Locked until {{ u.lockedUntil | date: 'shortTime' }}</nz-tag>
                    }
                    @if (+u.lockedAddresses > 0) {
                      <nz-tag nzColor="warning">{{ u.lockedAddresses }} address{{ +u.lockedAddresses === 1 ? '' : 'es' }} locked</nz-tag>
                    }
                    @if (u.platformOperator) {
                      <nz-tag nzColor="processing">Operator</nz-tag>
                    }
                  </span>
                </td>
                <td>{{ u.mfaEnabled ? 'On' : 'Off' }}</td>
                <td class="whitespace-nowrap">
                  @if (u.lastSignInAt) {
                    <time [attr.datetime]="u.lastSignInAt">{{ u.lastSignInAt | date: 'medium' }}</time>
                  } @else {
                    Never
                  }
                </td>
                <td class="whitespace-nowrap"><time [attr.datetime]="u.createdAt">{{ u.createdAt | date: 'mediumDate' }}</time></td>
                <td>
                  <span class="flex flex-wrap justify-end gap-1">
                    @for (a of actionsOf(u); track a) {
                      <button nz-button nzSize="small" type="button" [nzDanger]="a === 'disable'" (click)="ask(u, a)" [attr.aria-label]="actions[a].label + ': ' + u.email">
                        {{ actions[a].label }}
                      </button>
                    }
                  </span>
                </td>
              </tr>
            }
          </tbody>
        </nz-table>
        @if (list.next()) {
          <div class="mt-4 text-center">
            <button nz-button type="button" [nzLoading]="list.loading()" (click)="list.more()">Load more</button>
          </div>
        }
      }
    </pz-platform-state>
  `,
})
export class PlatformUsersPage implements OnInit, OnDestroy {
  private readonly http = inject(HttpClient);
  private readonly auth = inject(AuthService);
  private readonly confirmBox = viewChild<ElementRef<HTMLElement>>('confirmBox');
  protected readonly actions = USER_ACTIONS;
  protected search = '';
  protected status: string | null = null;
  protected reason = '';
  protected readonly pending = signal<{ user: PlatformUserResponse; action: PlatformUserAction } | null>(null);
  protected readonly busy = signal(false);
  protected readonly actionProblem = signal<ApiProblem | null>(null);
  protected readonly done = signal<string | null>(null);
  private timer?: ReturnType<typeof setTimeout>;

  protected readonly list = new CursorList<PlatformUserResponse>((cursor) => {
    const params: Record<string, string | number> = { limit: 50 };
    if (this.search.trim()) params['search'] = this.search.trim();
    if (this.status) params['status'] = this.status;
    if (cursor) params['cursor'] = cursor;
    return firstValueFrom(this.http.get<Page<PlatformUserResponse>>(`${API}/platform/users`, { params }));
  });

  ngOnInit(): void {
    void this.list.reload();
  }

  ngOnDestroy(): void {
    clearTimeout(this.timer);
  }

  protected searchSoon(): void {
    clearTimeout(this.timer);
    this.timer = setTimeout(() => void this.list.reload(), 300);
  }

  protected actionsOf(user: PlatformUserResponse): PlatformUserAction[] {
    return actionsFor(user, this.auth.user()?.id);
  }

  protected statusLabel(status: string): string {
    return status === 'active' ? 'Active' : status === 'disabled' ? 'Disabled' : 'Email not confirmed';
  }

  protected ask(user: PlatformUserResponse, action: PlatformUserAction): void {
    this.reason = '';
    this.actionProblem.set(null);
    this.done.set(null);
    this.pending.set({ user, action });
    setTimeout(() => this.confirmBox()?.nativeElement.focus());
  }

  protected cancel(): void {
    this.pending.set(null);
  }

  protected async confirm(): Promise<void> {
    const p = this.pending();
    if (!p || this.reason.trim().length < 3) return;
    this.busy.set(true);
    this.actionProblem.set(null);
    try {
      await firstValueFrom(this.http.post(`${API}/platform/users/${p.user.id}/${p.action}`, { reason: this.reason.trim() }));
      this.pending.set(null);
      this.done.set(`${p.user.email}: ${USER_ACTIONS[p.action].done}`);
      await this.list.reload();
    } catch (error) {
      this.actionProblem.set(toProblem(error));
    } finally {
      this.busy.set(false);
    }
  }
}
