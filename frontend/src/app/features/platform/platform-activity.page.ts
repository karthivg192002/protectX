import { DatePipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Component, OnInit, inject } from '@angular/core';
import { NzButtonModule } from 'ng-zorro-antd/button';
import { NzTableModule } from 'ng-zorro-antd/table';
import { firstValueFrom } from 'rxjs';
import { API, Page, PlatformActivityResponse } from '../../core/api/types';
import { CursorList } from '../../shared/cursor-list';
import { platformActionLabel } from '../../shared/labels';
import { ProblemAlertComponent } from '../../shared/problem-alert.component';
import { PlatformStateComponent } from './platform-state.component';

/** What platform operators did, newest first. */
@Component({
  selector: 'pz-platform-activity-page',
  imports: [DatePipe, NzButtonModule, NzTableModule, ProblemAlertComponent, PlatformStateComponent],
  template: `
    <pz-platform-state>
      <h1 class="mb-1 text-2xl font-semibold">Activity</h1>
      <p class="mb-4 text-ink-muted">Every action of a platform operator, with the reason they gave. Entries cannot be changed or removed.</p>
      <pz-problem-alert class="mb-4 block" [problem]="list.problem()" [retryable]="true" (retry)="list.reload()" />
      @if (list.loaded() && list.items().length === 0) {
        <p class="rounded-pz border border-line bg-surface p-6 text-ink-muted">No operator actions yet.</p>
      } @else {
        <nz-table #table [nzData]="list.items()" [nzFrontPagination]="false" [nzShowPagination]="false" [nzLoading]="!list.loaded() && list.loading()" nzSize="middle" [nzScroll]="{ x: '820px' }">
          <caption class="sr-only">Platform operator actions, newest first</caption>
          <thead>
            <tr>
              <th scope="col">Time</th>
              <th scope="col">Action</th>
              <th scope="col">By</th>
              <th scope="col">Account</th>
              <th scope="col">Reason</th>
            </tr>
          </thead>
          <tbody>
            @for (a of table.data; track a.id) {
              <tr>
                <td class="whitespace-nowrap"><time [attr.datetime]="a.occurredAt">{{ a.occurredAt | date: 'medium' }}</time></td>
                <td>{{ label(a.action) }}</td>
                <td>{{ a.actorEmail ?? (a.actorId ? 'Removed user' : 'Command line') }}</td>
                <td>{{ a.targetEmail ?? '—' }}</td>
                <td class="break-words">{{ a.reason }}</td>
              </tr>
            }
          </tbody>
        </nz-table>
        @if (list.next()) {
          <div class="mt-4 text-center">
            <button nz-button type="button" [nzLoading]="list.loading()" (click)="list.more()">Load older entries</button>
          </div>
        }
      }
    </pz-platform-state>
  `,
})
export class PlatformActivityPage implements OnInit {
  private readonly http = inject(HttpClient);
  protected readonly label = platformActionLabel;
  protected readonly list = new CursorList<PlatformActivityResponse>((cursor) =>
    firstValueFrom(this.http.get<Page<PlatformActivityResponse>>(`${API}/platform/activity`, { params: cursor ? { limit: 50, cursor } : { limit: 50 } })),
  );

  ngOnInit(): void {
    void this.list.reload();
  }
}
