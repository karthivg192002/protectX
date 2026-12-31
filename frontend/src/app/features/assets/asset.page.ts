import { DatePipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Component, effect, inject, input, signal, untracked } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { NzAlertModule } from 'ng-zorro-antd/alert';
import { NzButtonModule } from 'ng-zorro-antd/button';
import { NzDescriptionsModule } from 'ng-zorro-antd/descriptions';
import { NzSkeletonModule } from 'ng-zorro-antd/skeleton';
import { NzTagModule } from 'ng-zorro-antd/tag';
import { firstValueFrom } from 'rxjs';
import { ApiProblem, toProblem } from '../../core/api/problem';
import { API, AssetHistoryResponse, AssetResponse, Page, UpdateAssetRequest } from '../../core/api/types';
import { TenantService } from '../../core/tenant/tenant.service';
import { CanDirective } from '../../shared/can.directive';
import { CursorList } from '../../shared/cursor-list';
import { ASSET_ACTIONS, assetTypeLabel, classificationLabel, criticalityLabel, describeChanges } from '../../shared/labels';
import { OrganizationStateComponent } from '../../shared/organization-state.component';
import { ProblemAlertComponent } from '../../shared/problem-alert.component';
import { AssetFormComponent, AssetFormValue } from './asset-form.component';

type Mode = 'view' | 'edit' | 'archive';

/** One asset: details, change, archive or restore, and its history. */
@Component({
  selector: 'pz-asset-page',
  imports: [
    DatePipe, RouterLink, NzAlertModule, NzButtonModule, NzDescriptionsModule, NzSkeletonModule, NzTagModule, AssetFormComponent, CanDirective,
    OrganizationStateComponent, ProblemAlertComponent,
  ],
  template: `
    <pz-organization-state>
      <p class="mb-2 text-sm"><a class="pz-link" routerLink="/assets">Assets</a></p>
      @if (asset(); as a) {
        <div class="mb-4 flex flex-wrap items-center gap-3">
          <h1 class="m-0 text-2xl font-semibold break-all">{{ a.name }}</h1>
          @if (a.status === 'archived') {
            <nz-tag>Archived</nz-tag>
          }
          <span class="flex-1"></span>
          @if (mode() === 'view') {
            <ng-container *pzCan="'asset.write'">
              @if (a.status === 'active') {
                <button nz-button type="button" (click)="edit()">Edit</button>
                <button nz-button nzDanger type="button" (click)="mode.set('archive')">Archive</button>
              } @else {
                <button nz-button type="button" [nzLoading]="busy()" (click)="restore()">Restore</button>
              }
            </ng-container>
          }
        </div>

        <div aria-live="polite">
          @if (notice(); as n) {
            <nz-alert class="mb-4 block" nzType="success" nzShowIcon [nzMessage]="n" />
          }
        </div>
        <pz-problem-alert class="mb-4 block" [problem]="problem()" />

        @if (mode() === 'archive') {
          <section class="mb-6 rounded-pz border border-line bg-surface p-4" aria-labelledby="archive-heading">
            <h2 id="archive-heading" class="mb-2 text-base font-semibold">Archive this asset?</h2>
            <p class="mb-4">"{{ a.name }}" stays in the inventory as archived, with its history, and can be restored. It cannot be changed while archived.</p>
            <div class="flex gap-3">
              <button nz-button nzType="primary" nzDanger type="button" [nzLoading]="busy()" (click)="archive()" id="confirm-archive">Archive</button>
              <button nz-button type="button" (click)="mode.set('view')">Cancel</button>
            </div>
          </section>
        }

        @if (mode() === 'edit') {
          <section class="mb-6" aria-label="Edit asset">
            <pz-asset-form [asset]="a" [busy]="busy()" (saved)="save($event)" (cancelled)="mode.set('view')" />
          </section>
        } @else {
          <nz-descriptions nzBordered [nzColumn]="1" nzSize="small" class="mb-8 block">
            <nz-descriptions-item nzTitle="Type">{{ type(a.type) }}</nz-descriptions-item>
            <nz-descriptions-item nzTitle="Identifier"><span class="font-mono break-all">{{ a.identifier }}</span></nz-descriptions-item>
            <nz-descriptions-item nzTitle="Criticality">{{ criticality(a.criticality) }}</nz-descriptions-item>
            <nz-descriptions-item nzTitle="Classification">{{ classification(a.classification) }}</nz-descriptions-item>
            <nz-descriptions-item nzTitle="Tags">
              @for (t of a.tags; track t) {
                <a class="mr-1" [routerLink]="['/assets']" [queryParams]="{ tag: t }"><nz-tag>{{ t }}</nz-tag></a>
              } @empty {
                <span class="text-ink-muted">None</span>
              }
            </nz-descriptions-item>
            <nz-descriptions-item nzTitle="Registered">{{ a.createdAt | date: 'medium' }}</nz-descriptions-item>
            <nz-descriptions-item nzTitle="Last changed">{{ a.updatedAt | date: 'medium' }}</nz-descriptions-item>
            @if (a.archivedAt) {
              <nz-descriptions-item nzTitle="Archived">{{ a.archivedAt | date: 'medium' }}</nz-descriptions-item>
            }
          </nz-descriptions>
        }

        <section aria-labelledby="history-heading">
          <h2 id="history-heading" class="mb-3 text-lg font-semibold">History</h2>
          <pz-problem-alert class="mb-4 block" [problem]="history.problem()" [retryable]="true" (retry)="history.reload()" />
          <ol class="m-0 list-none space-y-3 p-0">
            @for (entry of history.items(); track entry.id) {
              <li class="rounded-pz border border-line bg-surface p-3">
                <p class="m-0 mb-1">
                  <strong>{{ action(entry.action) }}</strong>
                  by {{ entry.actorName ?? 'a removed user' }},
                  <time class="text-ink-muted" [attr.datetime]="entry.createdAt">{{ entry.createdAt | date: 'medium' }}</time>
                </p>
                <ul class="m-0 pl-5 text-sm">
                  @for (c of changes(entry); track c.field) {
                    <li>
                      @if (entry.action === 'registered') {
                        {{ c.field }}: {{ c.to }}
                      } @else {
                        {{ c.field }}: {{ c.from }} → {{ c.to }}
                      }
                    </li>
                  }
                </ul>
              </li>
            }
          </ol>
          @if (history.next()) {
            <button nz-button type="button" class="mt-3" [nzLoading]="history.loading()" (click)="history.more()">Show older changes</button>
          }
        </section>
      } @else if (loadProblem(); as p) {
        <pz-problem-alert [problem]="p" [retryable]="p.status !== 404" (retry)="load()" />
      } @else {
        <nz-skeleton [nzActive]="true" [nzParagraph]="{ rows: 6 }" aria-busy="true" aria-label="Loading" />
      }
    </pz-organization-state>
  `,
})
export class AssetPage {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly tenant = inject(TenantService);

  readonly id = input.required<string>();

  protected readonly asset = signal<AssetResponse | null>(null);
  protected readonly loadProblem = signal<ApiProblem | null>(null);
  protected readonly problem = signal<ApiProblem | null>(null);
  protected readonly notice = signal<string | null>(null);
  protected readonly mode = signal<Mode>('view');
  protected readonly busy = signal(false);
  /** The ETag of the version on screen; a change is refused if someone else saved in the meantime. */
  private etag: string | null = null;

  protected readonly history = new CursorList<AssetHistoryResponse>((cursor) =>
    firstValueFrom(this.http.get<Page<AssetHistoryResponse>>(`${API}/assets/${this.id()}/history`, { params: cursor ? { limit: 20, cursor } : { limit: 20 } })),
  );

  constructor() {
    let organization: string | null = null;
    effect(() => {
      this.id();
      const current = this.tenant.current();
      if (!current) return;
      // An asset belongs to one organization: after a switch, the list of the new one is the useful place.
      if (organization && organization !== current.id) {
        void this.router.navigateByUrl('/assets');
        return;
      }
      organization = current.id;
      untracked(() => void this.load());
    });
  }

  protected async load(): Promise<void> {
    this.loadProblem.set(null);
    try {
      const response = await firstValueFrom(this.http.get<AssetResponse>(`${API}/assets/${this.id()}`, { observe: 'response' }));
      this.etag = response.headers.get('ETag');
      this.asset.set(response.body);
      void this.history.reload();
    } catch (error) {
      const problem = toProblem(error);
      this.loadProblem.set(problem.status === 404 ? { ...problem, message: 'This asset does not exist in this organization.' } : problem);
    }
  }

  protected edit(): void {
    this.notice.set(null);
    this.problem.set(null);
    this.mode.set('edit');
  }

  protected async save(value: AssetFormValue): Promise<void> {
    const current = this.asset();
    if (!current) return;
    const change: UpdateAssetRequest = { name: value.name, criticality: value.criticality, classification: value.classification, tags: value.tags };
    await this.act(async () => {
      const response = await firstValueFrom(
        this.http.patch<AssetResponse>(`${API}/assets/${current.id}`, change, { observe: 'response', headers: { 'If-Match': this.etag ?? '' } }),
      );
      this.etag = response.headers.get('ETag');
      this.asset.set(response.body);
      return 'Changes saved.';
    });
  }

  protected archive(): Promise<void> {
    return this.act(async () => {
      await firstValueFrom(this.http.post(`${API}/assets/${this.id()}/archive`, null));
      await this.load();
      return 'Archived. Restore it to change it again.';
    });
  }

  protected restore(): Promise<void> {
    return this.act(async () => {
      await firstValueFrom(this.http.post(`${API}/assets/${this.id()}/restore`, null));
      await this.load();
      return 'Restored.';
    });
  }

  private async act(work: () => Promise<string>): Promise<void> {
    this.busy.set(true);
    this.problem.set(null);
    this.notice.set(null);
    try {
      this.notice.set(await work());
      this.mode.set('view');
      void this.history.reload();
    } catch (error) {
      const problem = toProblem(error);
      if (problem.status === 412 || problem.code === 'asset_archived') {
        // Someone else changed it: show their version and let the user decide again.
        this.problem.set({ ...problem, message: 'Someone else changed this asset in the meantime. The latest version is shown; make your change again.' });
        this.mode.set('view');
        await this.load();
      } else {
        this.problem.set(problem);
      }
    } finally {
      this.busy.set(false);
    }
  }

  protected type(value: string): string {
    return assetTypeLabel(value);
  }

  protected criticality(value: number | string): string {
    return criticalityLabel(value);
  }

  protected classification(value: string | null): string {
    return classificationLabel(value);
  }

  protected action(value: string): string {
    return ASSET_ACTIONS[value] ?? value;
  }

  protected changes(entry: AssetHistoryResponse) {
    return describeChanges(entry.changes);
  }
}
