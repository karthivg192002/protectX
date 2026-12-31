import { DatePipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Component, effect, inject, signal, untracked } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { NzButtonModule } from 'ng-zorro-antd/button';
import { NzSwitchModule } from 'ng-zorro-antd/switch';
import { NzTagModule } from 'ng-zorro-antd/tag';
import { firstValueFrom } from 'rxjs';
import { ApiProblem, toProblem } from '../../core/api/problem';
import { API, AlertPreferences, NotificationResponse, Page } from '../../core/api/types';
import { UnreadService } from '../../core/unread.service';
import { TenantService } from '../../core/tenant/tenant.service';
import { CursorList } from '../../shared/cursor-list';
import { OrganizationStateComponent } from '../../shared/organization-state.component';
import { ProblemAlertComponent } from '../../shared/problem-alert.component';

interface AlertText {
  title: string;
  text: string;
  link: string;
  query?: Record<string, string>;
}

const SIGNALS: Record<string, string> = {
  program_changed: 'The program of the agent was exchanged without a new version. Check that this was a planned update.',
  sequence_gap: 'Reports of the agent are missing. It compares everything again.',
  request_repeated: 'A request of the agent arrived twice. Another computer may be using its key: if you cannot explain it, disconnect the server and connect it anew.',
};

const count = (n: unknown, one: string, many: string): string => `${Number(n)} ${Number(n) === 1 ? one : many}`;

/** The API sends IDs and numbers; the words are here. */
export function describeAlert(n: Pick<NotificationResponse, 'kind' | 'data'>): AlertText {
  const data = n.data as Record<string, unknown>;
  switch (n.kind) {
    case 'integrity.changes': {
      const suspicious = Number(data['suspicious']);
      const parts = [suspicious ? count(suspicious, 'suspicious change', 'suspicious changes') : '', Number(data['unexpected']) ? count(data['unexpected'], 'unexpected change', 'unexpected changes') : ''];
      return {
        title: suspicious ? 'Suspicious file changes' : 'Unexpected file changes', text: parts.filter(Boolean).join(' and ') + ' that nobody approved.',
        link: '/changes', query: { directoryId: String(data['directoryId']) },
      };
    }
    case 'agent.silent':
      return { title: 'A server stopped reporting', text: 'Until it returns, changes there are not noticed.', link: '/servers' };
    case 'agent.signalled':
      return { title: 'Check an agent', text: SIGNALS[String(data['signal'])] ?? 'It behaves in an unusual way.', link: '/servers' };
    default:
      return { title: n.kind, text: '', link: '/servers' };
  }
}

/** The member's own alerts, and whether they want them. */
@Component({
  selector: 'pz-notifications-page',
  imports: [DatePipe, FormsModule, RouterLink, NzButtonModule, NzSwitchModule, NzTagModule, OrganizationStateComponent, ProblemAlertComponent],
  template: `
    <pz-organization-state>
      <div class="mb-4 flex flex-wrap items-center gap-3">
        <h1 class="m-0 text-2xl font-semibold">Alerts</h1>
        <span class="flex-1"></span>
        @if (unread.count() > 0) {
          <button nz-button type="button" (click)="markRead(null)">Mark all as read</button>
        }
      </div>
      <pz-problem-alert class="mb-4 block" [problem]="problem()" />
      <pz-problem-alert class="mb-4 block" [problem]="list.problem()" [retryable]="true" (retry)="list.reload()" />

      @if (list.loaded() && list.items().length === 0) {
        <p class="rounded-pz border border-line bg-surface p-6 text-ink-muted">No alerts.</p>
      } @else {
        <ul class="m-0 list-none p-0" aria-label="Alerts, newest first">
          @for (n of list.items(); track n.id) {
            @let alert = describe(n);
            <li class="mb-2 rounded-pz border border-line bg-surface p-4">
              <div class="flex flex-wrap items-center gap-2">
                <strong>{{ alert.title }}</strong>
                @if (n.severity === 'critical') {
                  <nz-tag nzColor="error">Critical</nz-tag>
                }
                @if (!n.readAt) {
                  <nz-tag nzColor="processing">New</nz-tag>
                }
                <span class="flex-1"></span>
                <time class="text-sm text-ink-muted" [attr.datetime]="n.createdAt">{{ n.createdAt | date: 'medium' }}</time>
              </div>
              <p class="mt-1 mb-2">{{ alert.text }}</p>
              <a class="pz-link" [routerLink]="alert.link" [queryParams]="alert.query" (click)="markRead(n)">{{ alert.link === '/changes' ? 'See the changes' : 'See the servers' }}</a>
              @if (!n.readAt) {
                <button nz-button nzType="link" nzSize="small" type="button" (click)="markRead(n)" [attr.aria-label]="'Mark as read: ' + alert.title">Mark as read</button>
              }
            </li>
          }
        </ul>
        @if (list.next()) {
          <div class="mt-4 text-center"><button nz-button type="button" [nzLoading]="list.loading()" (click)="list.more()">Load more</button></div>
        }
      }

      @if (preferences(); as p) {
        <section class="mt-6 rounded-pz border border-line bg-surface p-4" aria-labelledby="preferences-title">
          <h2 id="preferences-title" class="mb-3 text-lg font-semibold">What I want to get from this organization</h2>
          <div class="mb-3 flex items-center gap-3">
            <nz-switch nzId="alerts-in-app" [ngModel]="p.inApp" (ngModelChange)="save({ inApp: $event, email: p.email })" [nzLoading]="saving()" />
            <label for="alerts-in-app">Alerts on this page</label>
          </div>
          <div class="flex items-center gap-3">
            <nz-switch nzId="alerts-email" [ngModel]="p.email" (ngModelChange)="save({ inApp: p.inApp, email: $event })" [nzLoading]="saving()" />
            <label for="alerts-email">Alerts by email (at most 10 an hour, without file names)</label>
          </div>
        </section>
      }
    </pz-organization-state>
  `,
})
export class NotificationsPage {
  private readonly http = inject(HttpClient);
  private readonly tenant = inject(TenantService);
  protected readonly unread = inject(UnreadService);
  protected readonly describe = describeAlert;
  protected readonly problem = signal<ApiProblem | null>(null);
  protected readonly preferences = signal<AlertPreferences | null>(null);
  protected readonly saving = signal(false);

  protected readonly list = new CursorList<NotificationResponse>((cursor) => {
    const params: Record<string, string | number> = { limit: 25 };
    if (cursor) params['cursor'] = cursor;
    return firstValueFrom(this.http.get<Page<NotificationResponse>>(`${API}/notifications`, { params }));
  });

  constructor() {
    effect(() => {
      if (!this.tenant.current()) return;
      untracked(() => {
        this.preferences.set(null);
        void this.list.reload();
        void this.unread.refresh();
        void this.attempt(async () => this.preferences.set(await firstValueFrom(this.http.get<AlertPreferences>(`${API}/notifications/preferences`))));
      });
    });
  }

  protected markRead(notification: NotificationResponse | null): Promise<void> {
    if (notification?.readAt) return Promise.resolve();
    return this.attempt(async () => {
      await this.unread.markRead(notification?.id ?? null);
      const now = new Date().toISOString();
      this.list.items.update((items) => items.map((n) => (!n.readAt && (!notification || n.id === notification.id) ? { ...n, readAt: now } : n)));
    });
  }

  protected async save(preferences: AlertPreferences): Promise<void> {
    this.saving.set(true);
    await this.attempt(async () => this.preferences.set(await firstValueFrom(this.http.put<AlertPreferences>(`${API}/notifications/preferences`, preferences))));
    this.saving.set(false);
  }

  private async attempt(work: () => Promise<void>): Promise<void> {
    this.problem.set(null);
    try {
      await work();
    } catch (error) {
      this.problem.set(toProblem(error));
    }
  }
}
