import { HttpClient } from '@angular/common/http';
import { Component, computed, effect, inject, input, untracked } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { NzButtonModule } from 'ng-zorro-antd/button';
import { NzEmptyModule } from 'ng-zorro-antd/empty';
import { NzInputModule } from 'ng-zorro-antd/input';
import { NzSelectModule } from 'ng-zorro-antd/select';
import { NzTableModule } from 'ng-zorro-antd/table';
import { NzTagModule } from 'ng-zorro-antd/tag';
import { firstValueFrom } from 'rxjs';
import { API, AssetResponse, Page } from '../../core/api/types';
import { TenantService } from '../../core/tenant/tenant.service';
import { CanDirective } from '../../shared/can.directive';
import { CursorList } from '../../shared/cursor-list';
import { ASSET_TYPES, CLASSIFICATIONS, CRITICALITIES, assetTypeLabel, classificationLabel, criticalityLabel } from '../../shared/labels';
import { OrganizationStateComponent } from '../../shared/organization-state.component';
import { ProblemAlertComponent } from '../../shared/problem-alert.component';
import { TagSearch } from './tag-search';

/**
 * The asset inventory with filters. The filters live in the address (?type=&criticality=&status=&tag=&search=), so
 * links from the dashboard open a filtered list and the browser's back button works.
 */
@Component({
  selector: 'pz-assets-page',
  imports: [
    FormsModule, RouterLink, NzButtonModule, NzEmptyModule, NzInputModule, NzSelectModule, NzTableModule, NzTagModule, CanDirective,
    OrganizationStateComponent, ProblemAlertComponent,
  ],
  template: `
    <pz-organization-state>
      <div class="mb-4 flex flex-wrap items-center gap-3">
        <h1 class="m-0 text-2xl font-semibold">Assets</h1>
        <span class="flex-1"></span>
        <a *pzCan="'asset.write'" nz-button nzType="primary" routerLink="/assets/new">Register an asset</a>
      </div>

      <form class="mb-4 grid grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-5" role="search" aria-label="Filter assets" (submit)="$event.preventDefault()">
        <div>
          <label for="asset-search" class="mb-1 block text-sm">Search</label>
          <input
            nz-input
            id="asset-search"
            type="search"
            placeholder="Name or identifier"
            maxlength="200"
            [ngModel]="search() ?? ''"
            [ngModelOptions]="{ standalone: true }"
            (ngModelChange)="typed($event)"
          />
        </div>
        <div>
          <label for="asset-type" class="mb-1 block text-sm">Type</label>
          <nz-select nzId="asset-type" class="w-full" nzAllowClear nzPlaceHolder="All types" [ngModel]="type() ?? null" [ngModelOptions]="{ standalone: true }" (ngModelChange)="filter({ type: $event })">
            @for (t of types; track t.value) {
              <nz-option [nzValue]="t.value" [nzLabel]="t.label" />
            }
          </nz-select>
        </div>
        <div>
          <label for="asset-criticality" class="mb-1 block text-sm">Criticality</label>
          <nz-select nzId="asset-criticality" class="w-full" nzAllowClear nzPlaceHolder="Any" [ngModel]="criticalityValue()" [ngModelOptions]="{ standalone: true }" (ngModelChange)="filter({ criticality: $event })">
            @for (c of criticalities; track c.value) {
              <nz-option [nzValue]="c.value" [nzLabel]="c.label" />
            }
          </nz-select>
        </div>
        <div>
          <label for="asset-status" class="mb-1 block text-sm">Status</label>
          <nz-select nzId="asset-status" class="w-full" nzAllowClear nzPlaceHolder="Active and archived" [ngModel]="status() ?? null" [ngModelOptions]="{ standalone: true }" (ngModelChange)="filter({ status: $event })">
            <nz-option nzValue="active" nzLabel="Active" />
            <nz-option nzValue="archived" nzLabel="Archived" />
          </nz-select>
        </div>
        <div>
          <label for="asset-tag" class="mb-1 block text-sm">Tag</label>
          <nz-select
            nzId="asset-tag"
            class="w-full"
            nzAllowClear
            nzShowSearch
            nzServerSearch
            nzPlaceHolder="Any tag"
            [nzLoading]="tags.loading()"
            [ngModel]="tag() ?? null"
            [ngModelOptions]="{ standalone: true }"
            (nzOnSearch)="tags.search($event)"
            (nzOpenChange)="$event && tags.search('')"
            (ngModelChange)="filter({ tag: $event })"
          >
            @if (tag(); as current) {
              <nz-option [nzValue]="current" [nzLabel]="current" nzHide />
            }
            @for (t of tags.options(); track t.name) {
              <nz-option [nzValue]="t.name" [nzLabel]="t.name + ' (' + t.assets + ')'" />
            }
          </nz-select>
        </div>
      </form>

      <pz-problem-alert class="mb-4 block" [problem]="list.problem()" [retryable]="true" (retry)="list.reload()" />

      @if (list.loaded() && list.items().length === 0) {
        <div class="rounded-pz border border-line bg-surface p-8">
          @if (filtered()) {
            <nz-empty nzNotFoundContent="No asset matches these filters." [nzNotFoundFooter]="clear" />
            <ng-template #clear><button nz-button type="button" (click)="clearFilters()">Clear filters</button></ng-template>
          } @else {
            <nz-empty nzNotFoundContent="No assets registered yet." [nzNotFoundFooter]="first" />
            <ng-template #first><a *pzCan="'asset.write'" nz-button nzType="primary" routerLink="/assets/new">Register an asset</a></ng-template>
          }
        </div>
      } @else {
        <nz-table
          #table
          [nzData]="list.items()"
          [nzFrontPagination]="false"
          [nzShowPagination]="false"
          [nzLoading]="list.loading() && !list.loaded()"
          nzSize="middle"
          [nzScroll]="{ x: '900px' }"
        >
          <caption class="sr-only">Assets{{ filtered() ? ', filtered' : '' }}</caption>
          <thead>
            <tr>
              <th scope="col">Name</th>
              <th scope="col">Type</th>
              <th scope="col">Identifier</th>
              <th scope="col">Criticality</th>
              <th scope="col">Classification</th>
              <th scope="col">Tags</th>
              <th scope="col">Status</th>
            </tr>
          </thead>
          <tbody>
            @for (asset of table.data; track asset.id) {
              <tr>
                <td><a class="pz-link font-medium" [routerLink]="['/assets', asset.id]">{{ asset.name }}</a></td>
                <td>{{ typeLabel(asset.type) }}</td>
                <td class="max-w-72 font-mono text-sm break-all">{{ asset.identifier }}</td>
                <td>{{ criticalityText(asset.criticality) }}</td>
                <td>{{ classificationText(asset.classification) }}</td>
                <td>
                  @for (t of asset.tags; track t) {
                    <nz-tag>{{ t }}</nz-tag>
                  }
                </td>
                <td>
                  @if (asset.status === 'archived') {
                    <nz-tag>Archived</nz-tag>
                  } @else {
                    Active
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
    </pz-organization-state>
  `,
})
export class AssetsPage {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly tenant = inject(TenantService);
  protected readonly tags = new TagSearch();
  protected readonly types = ASSET_TYPES;
  protected readonly criticalities = CRITICALITIES;
  protected readonly classifications = CLASSIFICATIONS;

  // Query parameters, bound by the router.
  readonly type = input<string>();
  readonly criticality = input<string>();
  readonly status = input<string>();
  readonly tag = input<string>();
  readonly search = input<string>();

  protected readonly criticalityValue = computed(() => (this.criticality() ? Number(this.criticality()) : null));
  protected readonly filtered = computed(() => !!(this.type() || this.criticality() || this.status() || this.tag() || this.search()));

  protected readonly list = new CursorList<AssetResponse>((cursor) => {
    const params: Record<string, string | number> = { limit: 50 };
    for (const [key, value] of Object.entries(this.filters())) if (value) params[key] = value;
    if (cursor) params['cursor'] = cursor;
    return firstValueFrom(this.http.get<Page<AssetResponse>>(`${API}/assets`, { params }));
  });

  private readonly filters = computed(() => ({
    type: this.type(), criticality: this.criticality(), status: this.status(), tag: this.tag(), search: this.search()?.trim(),
  }));
  private typing?: ReturnType<typeof setTimeout>;

  constructor() {
    effect(() => {
      this.filters();
      if (this.tenant.current()) untracked(() => void this.list.reload());
    });
  }

  protected typed(text: string): void {
    clearTimeout(this.typing);
    this.typing = setTimeout(() => this.filter({ search: text }), 300);
  }

  protected filter(change: Record<string, string | number | null>): void {
    const queryParams = Object.fromEntries(Object.entries(change).map(([k, v]) => [k, v === '' || v === null ? null : v]));
    void this.router.navigate([], { queryParams, queryParamsHandling: 'merge', replaceUrl: true });
  }

  protected clearFilters(): void {
    void this.router.navigate([], { queryParams: {} });
  }

  protected typeLabel(value: string): string {
    return assetTypeLabel(value);
  }

  protected criticalityText(value: number | string): string {
    return criticalityLabel(value);
  }

  protected classificationText(value: string | null): string {
    return classificationLabel(value);
  }
}
