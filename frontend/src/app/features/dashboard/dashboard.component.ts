import { DatePipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { RouterLink } from '@angular/router';
import { NzButtonModule } from 'ng-zorro-antd/button';
import { NzEmptyModule } from 'ng-zorro-antd/empty';
import { NzSkeletonModule } from 'ng-zorro-antd/skeleton';
import { firstValueFrom } from 'rxjs';
import { ApiProblem, toProblem } from '../../core/api/problem';
import { API, DashboardSummaryResponse } from '../../core/api/types';
import { TenantService } from '../../core/tenant/tenant.service';
import { CanDirective } from '../../shared/can.directive';
import { ASSET_ACTIONS, assetTypeLabel, classificationLabel, criticalityLabel } from '../../shared/labels';
import { ProblemAlertComponent } from '../../shared/problem-alert.component';
import { BarListComponent, BarRow } from './bar-list.component';

/**
 * The organization's figures (FR-ASSET-006). Every number comes from GET /dashboard/summary, which counts stored
 * rows; nothing here is estimated or filled in, and an empty organization shows empty states.
 */
@Component({
  selector: 'pz-dashboard',
  imports: [DatePipe, RouterLink, NzButtonModule, NzEmptyModule, NzSkeletonModule, BarListComponent, CanDirective, ProblemAlertComponent],
  template: `
    <pz-problem-alert [problem]="problem()" [retryable]="true" (retry)="load()" />
    @if (summary(); as s) {
      @if (Number(s.active) + Number(s.archived) === 0) {
        <div class="rounded-pz border border-line bg-surface p-8">
          <nz-empty nzNotFoundContent="No assets yet. Register the domains, servers, repositories and other things you own to see figures here." [nzNotFoundFooter]="first" />
          <ng-template #first>
            <a *pzCan="'asset.write'" nz-button nzType="primary" routerLink="/assets/new">Register an asset</a>
          </ng-template>
        </div>
      } @else {
        <h2 class="mb-1 text-xl font-semibold">Asset inventory</h2>
        <p class="mb-4 text-sm text-ink-muted">Counted from stored data at {{ s.generatedAt | date: 'medium' }}. Distributions count active assets.</p>
        <ul class="m-0 mb-4 grid list-none grid-cols-1 divide-y divide-line rounded-pz border border-line bg-surface p-0 sm:grid-cols-3 sm:divide-x sm:divide-y-0" aria-label="Key figures">
          @for (tile of tiles(); track tile.label) {
            <li>
              <a class="block rounded-pz px-6 py-5 text-ink no-underline hover:bg-surface-muted" routerLink="/assets" [queryParams]="tile.query">
                <span class="block text-sm text-ink-muted">{{ tile.label }}</span>
                <span class="mt-1 block text-4xl font-semibold tracking-tight">{{ tile.value }}</span>
              </a>
            </li>
          }
        </ul>
        <div class="grid grid-cols-1 gap-4 lg:grid-cols-2">
          <section class="rounded-pz border border-line bg-surface p-5" aria-labelledby="by-type">
            <h2 id="by-type" class="mb-4 text-base font-semibold">Active assets by type</h2>
            <pz-bar-list [rows]="byType()" empty="No active assets." />
          </section>
          <section class="rounded-pz border border-line bg-surface p-5" aria-labelledby="by-criticality">
            <h2 id="by-criticality" class="mb-4 text-base font-semibold">By criticality</h2>
            <pz-bar-list [rows]="byCriticality()" />
          </section>
          <section class="rounded-pz border border-line bg-surface p-5" aria-labelledby="by-classification">
            <h2 id="by-classification" class="mb-4 text-base font-semibold">By classification</h2>
            <pz-bar-list [rows]="byClassification()" />
          </section>
          <section class="rounded-pz border border-line bg-surface p-5" aria-labelledby="top-tags">
            <h2 id="top-tags" class="mb-4 text-base font-semibold">Most used tags</h2>
            <pz-bar-list [rows]="topTags()" empty="No active asset has a tag." />
          </section>
        </div>
        <section class="mt-4 rounded-pz border border-line bg-surface p-5" aria-labelledby="recent">
          <h2 id="recent" class="mb-4 text-base font-semibold">Recent changes</h2>
          <ul class="m-0 list-none divide-y divide-line p-0">
            @for (change of s.recentChanges; track change.id) {
              <li class="flex flex-wrap items-baseline gap-x-3 py-2">
                <time class="w-44 shrink-0 text-sm text-ink-muted" [attr.datetime]="change.createdAt">{{ change.createdAt | date: 'medium' }}</time>
                <span>
                  {{ action(change.action) }}
                  <a class="pz-link" [routerLink]="['/assets', change.assetId]">{{ change.assetName }}</a>
                  <span class="text-ink-muted"> ({{ type(change.assetType) }}) by {{ change.actorName ?? 'a removed user' }}</span>
                </span>
              </li>
            }
          </ul>
        </section>
      }
    } @else if (!problem()) {
      <nz-skeleton [nzActive]="true" [nzParagraph]="{ rows: 6 }" aria-busy="true" aria-label="Loading figures" />
    }
  `,
})
export class DashboardComponent {
  private readonly http = inject(HttpClient);
  private readonly tenant = inject(TenantService);
  protected readonly summary = signal<DashboardSummaryResponse | null>(null);
  protected readonly problem = signal<ApiProblem | null>(null);
  private run = 0;
  protected readonly Number = Number;

  protected readonly tiles = computed(() => {
    const s = this.summary();
    if (!s) return [];
    const highest = s.byCriticality.find((c) => Number(c.criticality) === 5);
    return [
      { label: 'Active assets', value: Number(s.active), query: { status: 'active' } },
      { label: 'Very high criticality', value: Number(highest?.count ?? 0), query: { status: 'active', criticality: 5 } },
      { label: 'Archived assets', value: Number(s.archived), query: { status: 'archived' } },
    ];
  });

  protected readonly byType = computed<BarRow[]>(() =>
    (this.summary()?.byType ?? [])
      .map((c) => ({ label: assetTypeLabel(c.value ?? ''), count: Number(c.count), link: { path: '/assets', query: { status: 'active', type: c.value ?? '' } } }))
      .filter((r) => r.count > 0)
      .sort((a, b) => b.count - a.count || a.label.localeCompare(b.label)),
  );

  // Criticality keeps its natural order, highest first; every level is listed, also with 0.
  protected readonly byCriticality = computed<BarRow[]>(() =>
    [...(this.summary()?.byCriticality ?? [])]
      .sort((a, b) => Number(b.criticality) - Number(a.criticality))
      .map((c) => ({ label: criticalityLabel(c.criticality), count: Number(c.count), link: { path: '/assets', query: { status: 'active', criticality: Number(c.criticality) } } })),
  );

  // The list filter has no "not classified", so only classified rows link.
  protected readonly byClassification = computed<BarRow[]>(() =>
    (this.summary()?.byClassification ?? []).map((c) => ({
      label: classificationLabel(c.value),
      count: Number(c.count),
      link: undefined,
    })),
  );

  protected readonly topTags = computed<BarRow[]>(() =>
    (this.summary()?.topTags ?? []).map((t) => ({ label: t.name, count: Number(t.assets), link: { path: '/assets', query: { status: 'active', tag: t.name } } })),
  );

  constructor() {
    effect(() => {
      if (this.tenant.current()) untracked(() => void this.load());
    });
  }

  protected async load(): Promise<void> {
    const run = ++this.run;
    this.summary.set(null);
    this.problem.set(null);
    try {
      const summary = await firstValueFrom(this.http.get<DashboardSummaryResponse>(`${API}/dashboard/summary`));
      if (run === this.run) this.summary.set(summary);
    } catch (error) {
      if (run === this.run) this.problem.set(toProblem(error));
    }
  }

  protected action(value: string): string {
    return ASSET_ACTIONS[value] ?? value;
  }

  protected type(value: string): string {
    return assetTypeLabel(value);
  }
}
