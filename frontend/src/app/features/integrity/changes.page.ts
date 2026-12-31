import { DatePipe, DecimalPipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Component, ElementRef, effect, inject, input, signal, untracked, viewChild } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { NzAlertModule } from 'ng-zorro-antd/alert';
import { NzButtonModule } from 'ng-zorro-antd/button';
import { NzInputModule } from 'ng-zorro-antd/input';
import { NzSelectModule } from 'ng-zorro-antd/select';
import { NzTableModule } from 'ng-zorro-antd/table';
import { NzTagModule } from 'ng-zorro-antd/tag';
import { firstValueFrom } from 'rxjs';
import { ApiProblem, toProblem } from '../../core/api/problem';
import { API, FileChangeResponse, Page } from '../../core/api/types';
import { TenantService } from '../../core/tenant/tenant.service';
import { CursorList } from '../../shared/cursor-list';
import { CHANGE_REASONS, CHANGE_TYPES, CLASSIFICATION_TAGS } from '../../shared/labels';
import { OrganizationStateComponent } from '../../shared/organization-state.component';
import { ProblemAlertComponent } from '../../shared/problem-alert.component';

type Decision = 'approve' | 'confirm-malicious';

const DECISIONS: Record<Decision, { label: string; explain: string; done: string }> = {
  approve: { label: 'Approve', explain: 'The file as it is after this change becomes the expected state.', done: 'The change is approved.' },
  'confirm-malicious': { label: 'Confirm malicious', explain: 'Marks the change as an attack. protectZ does not change the server: remove the file there yourself.', done: 'The change is marked as malicious.' },
};

/** Which decisions are possible for a change. */
export function decisionsFor(change: Pick<FileChangeResponse, 'classification'>): Decision[] {
  if (change.classification === 'approved') return [];
  return change.classification === 'confirmed_malicious' ? ['approve'] : ['approve', 'confirm-malicious'];
}

/**
 * Changes of files on monitored servers (spec 005). The filters live in the address, so a link in an alert opens the
 * changes of one directory.
 */
@Component({
  selector: 'pz-changes-page',
  imports: [
    DatePipe, DecimalPipe, FormsModule, RouterLink, NzAlertModule, NzButtonModule, NzInputModule, NzSelectModule, NzTableModule, NzTagModule,
    OrganizationStateComponent, ProblemAlertComponent,
  ],
  template: `
    <pz-organization-state>
      <h1 class="mb-1 text-2xl font-semibold">File changes</h1>
      <p class="mb-4 text-ink-muted">Changes on your monitored servers, compared with the approved baseline.</p>

      <form class="mb-4 grid grid-cols-1 gap-3 sm:grid-cols-3" role="search" aria-label="Filter changes" (submit)="$event.preventDefault()">
        <div>
          <label for="change-search" class="mb-1 block text-sm">Path</label>
          <input nz-input id="change-search" type="search" maxlength="200" [ngModel]="search() ?? ''" [ngModelOptions]="{ standalone: true }" (ngModelChange)="typed($event)" />
        </div>
        <div>
          <label for="change-show" class="mb-1 block text-sm">Show</label>
          <nz-select nzId="change-show" class="w-full" [ngModel]="show() ?? 'open'" [ngModelOptions]="{ standalone: true }" (ngModelChange)="filter({ show: $event })">
            <nz-option nzValue="open" nzLabel="Not approved" />
            <nz-option nzValue="suspicious" nzLabel="Suspicious only" />
            <nz-option nzValue="all" nzLabel="All changes" />
          </nz-select>
        </div>
        @if (directoryId()) {
          <div class="self-end"><button nz-button type="button" (click)="filter({ directoryId: null })">Show all directories</button></div>
        }
      </form>

      <div aria-live="polite">
        @if (done(); as message) {
          <nz-alert class="mb-4 block" nzType="success" nzShowIcon [nzMessage]="message" nzCloseable (nzOnClose)="done.set(null)" />
        }
      </div>
      @if (pending(); as p) {
        <section #confirmBox tabindex="-1" class="mb-4 rounded-pz border border-line bg-surface p-4" aria-labelledby="decision-title">
          <h2 id="decision-title" class="mb-1 text-lg font-semibold break-all">{{ decisions[p.decision].label }}: {{ p.change.path }}</h2>
          <p class="mb-3">{{ decisions[p.decision].explain }}</p>
          <pz-problem-alert class="mb-3 block" [problem]="problem()" />
          <form (ngSubmit)="confirm()">
            <label for="decision-reason" class="mb-1 block text-sm">Reason (kept with the change)</label>
            <input nz-input id="decision-reason" name="reason" required minlength="3" maxlength="500" [(ngModel)]="reason" autocomplete="off" />
            <div class="mt-3 flex gap-2">
              <button nz-button nzType="primary" [nzDanger]="p.decision === 'confirm-malicious'" type="submit" [nzLoading]="busy()" [disabled]="reason.trim().length < 3">
                {{ decisions[p.decision].label }}
              </button>
              <button nz-button type="button" (click)="pending.set(null)">Cancel</button>
            </div>
          </form>
        </section>
      }

      <pz-problem-alert class="mb-4 block" [problem]="list.problem()" [retryable]="true" (retry)="list.reload()" />
      @if (list.loaded() && list.items().length === 0) {
        <p class="rounded-pz border border-line bg-surface p-6 text-ink-muted">
          @if (search() || directoryId() || (show() ?? 'open') !== 'open') {
            No changes match these filters.
          } @else {
            Nothing to decide. <a class="pz-link" routerLink="/servers">Monitored servers</a>
          }
        </p>
      } @else {
        <nz-table #table [nzData]="list.items()" [nzFrontPagination]="false" [nzShowPagination]="false" [nzLoading]="!list.loaded() && list.loading()" nzSize="middle" [nzScroll]="{ x: '900px' }">
          <caption class="sr-only">File changes, newest first</caption>
          <thead>
            <tr>
              <th scope="col">File</th>
              <th scope="col">Change</th>
              <th scope="col">Result</th>
              <th scope="col">Received</th>
              @if (canDecide()) {
                <th scope="col"><span class="sr-only">Actions</span></th>
              }
            </tr>
          </thead>
          <tbody>
            @for (c of table.data; track c.id) {
              <tr>
                <td>
                  <span class="font-mono break-all">{{ c.path }}</span>
                  <span class="block font-mono text-xs break-all text-ink-muted">{{ c.directoryPath }}</span>
                </td>
                <td>
                  {{ types[c.changeType] ?? c.changeType }}
                  <span class="block text-xs text-ink-muted">
                    @if (c.after; as after) {
                      {{ +after.size | number }} bytes{{ after.mode ? ', rights ' + after.mode : '' }}
                      <span class="block font-mono" [title]="after.sha256">SHA-256 {{ after.sha256.slice(0, 12) }}…</span>
                    }
                  </span>
                </td>
                <td>
                  <nz-tag [nzColor]="tags[c.classification]?.color">{{ tags[c.classification]?.label ?? c.classification }}</nz-tag>
                  @if (c.changingPath) {
                    <nz-tag>Changing path</nz-tag>
                  }
                  <span class="block text-xs text-ink-muted">{{ reasons[c.reason] ?? c.reason }}</span>
                  @if (c.decisionNote) {
                    <span class="block text-xs text-ink-muted">{{ c.decidedByName ?? 'Someone' }}: {{ c.decisionNote }}</span>
                  }
                </td>
                <td class="whitespace-nowrap"><time [attr.datetime]="c.receivedAt">{{ c.receivedAt | date: 'medium' }}</time></td>
                @if (canDecide()) {
                  <td>
                    <span class="flex flex-wrap justify-end gap-1">
                      @for (d of decisionsFor(c); track d) {
                        <button nz-button nzSize="small" type="button" [nzDanger]="d === 'confirm-malicious'" (click)="ask(c, d)" [attr.aria-label]="decisions[d].label + ': ' + c.path">
                          {{ decisions[d].label }}
                        </button>
                      }
                    </span>
                  </td>
                }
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
    </pz-organization-state>
  `,
})
export class ChangesPage {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly tenant = inject(TenantService);
  private readonly confirmBox = viewChild<ElementRef<HTMLElement>>('confirmBox');

  // From the address.
  readonly search = input<string>();
  readonly show = input<string>();
  readonly directoryId = input<string>();

  protected readonly decisions = DECISIONS;
  protected readonly decisionsFor = decisionsFor;
  protected readonly types = CHANGE_TYPES;
  protected readonly reasons = CHANGE_REASONS;
  protected readonly tags = CLASSIFICATION_TAGS;
  protected readonly pending = signal<{ change: FileChangeResponse; decision: Decision } | null>(null);
  protected readonly busy = signal(false);
  protected readonly problem = signal<ApiProblem | null>(null);
  protected readonly done = signal<string | null>(null);
  protected reason = '';
  private timer?: ReturnType<typeof setTimeout>;

  protected readonly list = new CursorList<FileChangeResponse>((cursor) => {
    const params: Record<string, string | number | boolean> = { limit: 50 };
    const show = this.show() ?? 'open';
    if (show === 'open') params['open'] = true;
    if (show === 'suspicious') params['classification'] = 'suspicious';
    if (this.search()) params['search'] = this.search()!;
    if (this.directoryId()) params['directoryId'] = this.directoryId()!;
    if (cursor) params['cursor'] = cursor;
    return firstValueFrom(this.http.get<Page<FileChangeResponse>>(`${API}/integrity/changes`, { params }));
  });

  constructor() {
    effect(() => {
      this.search();
      this.show();
      this.directoryId();
      if (!this.tenant.current()) return;
      untracked(() => {
        this.pending.set(null);
        void this.list.reload();
      });
    });
  }

  protected canDecide(): boolean {
    return this.tenant.can('baseline.approve');
  }

  protected typed(text: string): void {
    clearTimeout(this.timer);
    this.timer = setTimeout(() => this.filter({ search: text.trim() || null }), 300);
  }

  protected filter(changes: Record<string, string | null>): void {
    void this.router.navigate([], { queryParams: changes, queryParamsHandling: 'merge', replaceUrl: true });
  }

  protected ask(change: FileChangeResponse, decision: Decision): void {
    this.reason = '';
    this.problem.set(null);
    this.done.set(null);
    this.pending.set({ change, decision });
    setTimeout(() => this.confirmBox()?.nativeElement.focus());
  }

  protected async confirm(): Promise<void> {
    const p = this.pending();
    if (!p || this.reason.trim().length < 3) return;
    this.busy.set(true);
    this.problem.set(null);
    try {
      await firstValueFrom(this.http.post(`${API}/integrity/changes/${p.change.id}/${p.decision}`, { reason: this.reason.trim() }));
      this.pending.set(null);
      this.done.set(`${p.change.path}: ${DECISIONS[p.decision].done}`);
      await this.list.reload();
    } catch (error) {
      this.problem.set(toProblem(error));
    } finally {
      this.busy.set(false);
    }
  }
}
