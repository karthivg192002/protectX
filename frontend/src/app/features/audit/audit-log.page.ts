import { DatePipe, JsonPipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Component, effect, inject, signal, untracked } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { NzAlertModule } from 'ng-zorro-antd/alert';
import { NzButtonModule } from 'ng-zorro-antd/button';
import { NzInputModule } from 'ng-zorro-antd/input';
import { NzSelectModule } from 'ng-zorro-antd/select';
import { NzTableModule } from 'ng-zorro-antd/table';
import { firstValueFrom } from 'rxjs';
import { ApiProblem, toProblem } from '../../core/api/problem';
import { API, AuditChainStatus, AuditLogResponse, Page } from '../../core/api/types';
import { TenantService } from '../../core/tenant/tenant.service';
import { CursorList } from '../../shared/cursor-list';
import { AUDIT_ACTIONS, auditActionLabel } from '../../shared/labels';
import { OrganizationStateComponent } from '../../shared/organization-state.component';
import { ProblemAlertComponent } from '../../shared/problem-alert.component';

/** Start of a local calendar day as an instant with time zone, as the API wants. */
export function dayStart(day: string, addDays = 0): string {
  const [y, m, d] = day.split('-').map(Number);
  return new Date(y, m - 1, d + addDays).toISOString();
}

/** The organization's audit log, newest first, with filters and the check of its hash chain. */
@Component({
  selector: 'pz-audit-log-page',
  imports: [DatePipe, JsonPipe, FormsModule, RouterLink, NzAlertModule, NzButtonModule, NzInputModule, NzSelectModule, NzTableModule, OrganizationStateComponent, ProblemAlertComponent],
  template: `
    <pz-organization-state>
      <div class="mb-4 flex flex-wrap items-center gap-3">
        <h1 class="m-0 text-2xl font-semibold">Audit log</h1>
        <span class="flex-1"></span>
        <button nz-button type="button" [nzLoading]="checking()" (click)="verify()">Check integrity</button>
      </div>

      <div aria-live="polite">
        @if (chain(); as c) {
          @if (c.valid) {
            <nz-alert
              class="mb-4 block"
              nzType="success"
              nzShowIcon
              [nzMessage]="'The log is intact: all ' + c.entries + ' entries match their hashes.'"
              [nzDescription]="last"
            />
            <ng-template #last>
              @if (c.lastSequence !== null) {
                Last entry #{{ c.lastSequence }}, hash <code class="font-mono break-all select-all">{{ c.lastHash }}</code>.
                Note these two values somewhere else: comparing them later shows whether newest entries were removed, which this check cannot see.
              }
            </ng-template>
          } @else {
            <nz-alert
              class="mb-4 block"
              nzType="error"
              nzShowIcon
              [nzMessage]="'The log was changed: entry #' + c.firstInvalidSequence + ' does not match its hash.'"
              nzDescription="Entries from this one on cannot be trusted. Tell your security contact."
            />
          }
        }
      </div>
      <pz-problem-alert class="mb-4 block" [problem]="checkProblem()" />

      <form class="mb-4 grid grid-cols-1 gap-3 sm:grid-cols-3" role="search" aria-label="Filter the audit log" (submit)="$event.preventDefault()">
        <div>
          <label for="audit-action" class="mb-1 block text-sm">Action</label>
          <nz-select nzShowSearch nzId="audit-action" class="w-full" nzAllowClear nzPlaceHolder="All actions" [(ngModel)]="action" name="action" (ngModelChange)="list.reload()">
            @for (a of actions; track a[0]) {
              <nz-option [nzValue]="a[0]" [nzLabel]="a[1]" />
            }
          </nz-select>
        </div>
        <div>
          <label for="audit-from" class="mb-1 block text-sm">From (including)</label>
          <input nz-input id="audit-from" type="date" name="from" [(ngModel)]="from" (ngModelChange)="list.reload()" />
        </div>
        <div>
          <label for="audit-to" class="mb-1 block text-sm">To (including)</label>
          <input nz-input id="audit-to" type="date" name="to" [(ngModel)]="to" (ngModelChange)="list.reload()" />
        </div>
      </form>

      <pz-problem-alert class="mb-4 block" [problem]="list.problem()" [retryable]="true" (retry)="list.reload()" />
      @if (list.loaded() && list.items().length === 0) {
        <p class="rounded-pz border border-line bg-surface p-6 text-ink-muted">No entries{{ action || from || to ? ' match these filters' : ' yet' }}.</p>
      } @else {
        <nz-table #table [nzData]="list.items()" [nzFrontPagination]="false" [nzShowPagination]="false" [nzLoading]="!list.loaded() && list.loading()" nzSize="middle" [nzScroll]="{ x: '820px' }">
          <caption class="sr-only">Audit log entries, newest first</caption>
          <thead>
            <tr>
              <th scope="col" nzWidth="3rem"><span class="sr-only">Details</span></th>
              <th scope="col">Time</th>
              <th scope="col">Action</th>
              <th scope="col">By</th>
              <th scope="col">Target</th>
            </tr>
          </thead>
          <tbody>
            @for (e of table.data; track e.id) {
              <tr>
                <td>
                  <button
                    nz-button
                    nzType="text"
                    nzSize="small"
                    type="button"
                    [attr.aria-expanded]="open().has(e.id)"
                    [attr.aria-controls]="'audit-' + e.id"
                    [attr.aria-label]="'Details of entry ' + e.sequence"
                    (click)="toggle(e.id)"
                  >
                    {{ open().has(e.id) ? '−' : '+' }}
                  </button>
                </td>
                <td class="whitespace-nowrap"><time [attr.datetime]="e.createdAt">{{ e.createdAt | date: 'medium' }}</time></td>
                <td>{{ label(e.action) }}</td>
                <td>{{ e.actorName ?? (e.actorType === 'user' ? 'Removed user' : e.actorType) }}</td>
                <td>
                  @if (e.targetName) {
                    {{ e.targetName }}
                  } @else if (e.targetType === 'asset' && e.targetId) {
                    <a class="pz-link" [routerLink]="['/assets', e.targetId]">Asset</a>
                  } @else {
                    {{ targetLabel(e.targetType) }}
                  }
                </td>
              </tr>
              @if (open().has(e.id)) {
                <tr [id]="'audit-' + e.id">
                  <td></td>
                  <td colspan="4">
                    <dl class="m-0 grid grid-cols-[9rem_1fr] gap-x-4 gap-y-1 text-sm">
                      <dt>Entry</dt>
                      <dd class="m-0">#{{ e.sequence }}</dd>
                      <dt>Code</dt>
                      <dd class="m-0 font-mono">{{ e.action }}</dd>
                      <dt>Target</dt>
                      <dd class="m-0">{{ e.targetType }} <span class="font-mono">{{ e.targetId }}</span></dd>
                      <dt>Data</dt>
                      <dd class="m-0"><pre class="m-0 font-mono text-xs whitespace-pre-wrap">{{ e.data | json }}</pre></dd>
                      <dt>Request reference</dt>
                      <dd class="m-0 font-mono break-all">{{ e.correlationId }}</dd>
                      <dt>Hash</dt>
                      <dd class="m-0 font-mono break-all">{{ e.hash }}</dd>
                    </dl>
                  </td>
                </tr>
              }
            }
          </tbody>
        </nz-table>
        @if (list.next()) {
          <div class="mt-4 text-center">
            <button nz-button type="button" [nzLoading]="list.loading()" (click)="list.more()">Load older entries</button>
          </div>
        }
      }
    </pz-organization-state>
  `,
})
export class AuditLogPage {
  private readonly http = inject(HttpClient);
  private readonly tenant = inject(TenantService);
  protected readonly actions = Object.entries(AUDIT_ACTIONS);
  protected action: string | null = null;
  protected from = '';
  protected to = '';
  protected readonly open = signal(new Set<string>());
  protected readonly chain = signal<AuditChainStatus | null>(null);
  protected readonly checking = signal(false);
  protected readonly checkProblem = signal<ApiProblem | null>(null);

  protected readonly list = new CursorList<AuditLogResponse>((cursor) => {
    const params: Record<string, string | number> = { limit: 50 };
    if (this.action) params['action'] = this.action;
    if (this.from) params['from'] = dayStart(this.from);
    if (this.to) params['to'] = dayStart(this.to, 1);
    if (cursor) params['cursor'] = cursor;
    return firstValueFrom(this.http.get<Page<AuditLogResponse>>(`${API}/audit-logs`, { params }));
  });

  constructor() {
    effect(() => {
      if (!this.tenant.current()) return;
      untracked(() => {
        this.chain.set(null);
        this.checkProblem.set(null);
        this.open.set(new Set());
        void this.list.reload();
      });
    });
  }

  protected label(action: string): string {
    return auditActionLabel(action);
  }

  protected targetLabel(type: string): string {
    return ({ organization: 'Organization', invitation: 'Invitation', user: 'Removed user', asset: 'Asset' } as Record<string, string>)[type] ?? type;
  }

  protected toggle(id: string): void {
    this.open.update((set) => {
      const next = new Set(set);
      if (!next.delete(id)) next.add(id);
      return next;
    });
  }

  protected async verify(): Promise<void> {
    this.checking.set(true);
    this.chain.set(null);
    this.checkProblem.set(null);
    try {
      this.chain.set(await firstValueFrom(this.http.get<AuditChainStatus>(`${API}/audit-logs/verification`)));
    } catch (error) {
      this.checkProblem.set(toProblem(error));
    } finally {
      this.checking.set(false);
    }
  }
}
