import { DatePipe, DecimalPipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Component, OnDestroy, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { NzButtonModule } from 'ng-zorro-antd/button';
import { NzInputModule } from 'ng-zorro-antd/input';
import { NzTableModule } from 'ng-zorro-antd/table';
import { firstValueFrom } from 'rxjs';
import { ApiProblem, toProblem } from '../../core/api/problem';
import { API, AuditChainStatus, Page, PlatformOrganizationResponse } from '../../core/api/types';
import { CursorList } from '../../shared/cursor-list';
import { ProblemAlertComponent } from '../../shared/problem-alert.component';
import { PlatformStateComponent } from './platform-state.component';

/** All organizations with member and asset counts, for platform operators. None of their data. */
@Component({
  selector: 'pz-platform-organizations-page',
  imports: [DatePipe, DecimalPipe, FormsModule, NzButtonModule, NzInputModule, NzTableModule, ProblemAlertComponent, PlatformStateComponent],
  template: `
    <pz-platform-state>
      <h1 class="mb-1 text-2xl font-semibold">Organizations</h1>
      <p class="mb-4 text-ink-muted">Every organization on the platform. You see names and counts, not their assets or findings. You can check that an audit log was not changed, not read it.</p>
      <form class="mb-4 max-w-md" role="search" aria-label="Search organizations" (submit)="$event.preventDefault()">
        <label for="org-search" class="mb-1 block text-sm">Name or slug</label>
        <input nz-input id="org-search" name="search" maxlength="100" [(ngModel)]="search" (ngModelChange)="searchSoon()" autocomplete="off" />
      </form>
      <pz-problem-alert class="mb-4 block" [problem]="list.problem()" [retryable]="true" (retry)="list.reload()" />
      <pz-problem-alert class="mb-4 block" [problem]="checkProblem()" />
      @if (list.loaded() && list.items().length === 0) {
        <p class="rounded-pz border border-line bg-surface p-6 text-ink-muted">No organizations{{ search ? ' match this search' : ' yet' }}.</p>
      } @else {
        <nz-table #table [nzData]="list.items()" [nzFrontPagination]="false" [nzShowPagination]="false" [nzLoading]="!list.loaded() && list.loading()" nzSize="middle" [nzScroll]="{ x: '720px' }">
          <caption class="sr-only">Organizations, newest first</caption>
          <thead>
            <tr>
              <th scope="col">Name</th>
              <th scope="col">Kind</th>
              <th scope="col" nzAlign="right">Members</th>
              <th scope="col" nzAlign="right">Assets</th>
              <th scope="col">Created</th>
              <th scope="col">Status</th>
              <th scope="col">Audit log</th>
            </tr>
          </thead>
          <tbody>
            @for (o of table.data; track o.id) {
              <tr>
                <td>{{ o.name }} <span class="block font-mono text-xs text-ink-muted">{{ o.slug }}</span></td>
                <td>{{ o.kind === 'personal' ? 'Personal' : 'Organization' }}</td>
                <td nzAlign="right">{{ o.members | number }}</td>
                <td nzAlign="right">{{ o.assets | number }}</td>
                <td class="whitespace-nowrap"><time [attr.datetime]="o.createdAt">{{ o.createdAt | date: 'mediumDate' }}</time></td>
                <td>{{ o.status === 'active' ? 'Active' : 'Being deleted' }}</td>
                <td aria-live="polite">
                  @if (checks()[o.id]; as c) {
                    {{ c.valid ? 'Unchanged' : 'Changed at entry ' + c.firstInvalidSequence }}
                    <span class="block text-xs text-ink-muted">{{ c.entries | number }} entries checked</span>
                  } @else {
                    <button nz-button nzSize="small" type="button" [nzLoading]="checking() === o.id" (click)="check(o)" [attr.aria-label]="'Check audit log: ' + o.name">
                      Check
                    </button>
                  }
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
export class PlatformOrganizationsPage implements OnInit, OnDestroy {
  private readonly http = inject(HttpClient);
  protected search = '';
  /** Results of audit log checks, by organization. */
  protected readonly checks = signal<Record<string, AuditChainStatus>>({});
  protected readonly checking = signal<string | null>(null);
  protected readonly checkProblem = signal<ApiProblem | null>(null);
  private timer?: ReturnType<typeof setTimeout>;

  protected readonly list = new CursorList<PlatformOrganizationResponse>((cursor) => {
    const params: Record<string, string | number> = { limit: 50 };
    if (this.search.trim()) params['search'] = this.search.trim();
    if (cursor) params['cursor'] = cursor;
    return firstValueFrom(this.http.get<Page<PlatformOrganizationResponse>>(`${API}/platform/organizations`, { params }));
  });

  ngOnInit(): void {
    void this.list.reload();
  }

  ngOnDestroy(): void {
    clearTimeout(this.timer);
  }

  protected async check(organization: PlatformOrganizationResponse): Promise<void> {
    this.checking.set(organization.id);
    this.checkProblem.set(null);
    try {
      const url = `${API}/platform/organizations/${organization.id}/audit-verification`;
      const result = await firstValueFrom(this.http.get<AuditChainStatus>(url));
      this.checks.update((all) => ({ ...all, [organization.id]: result }));
    } catch (error) {
      this.checkProblem.set(toProblem(error));
    } finally {
      this.checking.set(null);
    }
  }

  protected searchSoon(): void {
    clearTimeout(this.timer);
    this.timer = setTimeout(() => void this.list.reload(), 300);
  }
}
