import { Component, computed, input } from '@angular/core';
import { NgTemplateOutlet } from '@angular/common';
import { RouterLink } from '@angular/router';

export interface BarRow {
  label: string;
  count: number;
  /** Opens the matching assets; leave out for rows that cannot be filtered. */
  link?: { path: string; query: Record<string, string | number> };
}

/**
 * Counts as horizontal bars of one colour on a shared baseline, each with its name and number as text, so the list
 * is its own table and nothing depends on colour. Bars are scaled to the largest row.
 */
@Component({
  selector: 'pz-bar-list',
  imports: [RouterLink, NgTemplateOutlet],
  template: `
    @if (rows().length) {
      <ul class="m-0 list-none space-y-1 p-0">
        @for (row of rows(); track row.label) {
          <li>
            @if (row.link; as link) {
              <a
                class="grid min-h-8 grid-cols-[minmax(6.5rem,9rem)_1fr_3rem] items-center gap-3 -mx-2 rounded-pz px-2 py-0.5 text-ink no-underline hover:bg-surface-muted focus-visible:bg-surface-muted"
                [routerLink]="link.path"
                [queryParams]="link.query"
              >
                <ng-container *ngTemplateOutlet="content; context: { $implicit: row }" />
              </a>
            } @else {
              <div class="grid min-h-8 grid-cols-[minmax(6.5rem,9rem)_1fr_3rem] items-center gap-3 -mx-2 rounded-pz px-2 py-0.5">
                <ng-container *ngTemplateOutlet="content; context: { $implicit: row }" />
              </div>
            }
          </li>
        }
      </ul>
      <ng-template #content let-row>
        <span class="truncate">{{ row.label }}<span class="sr-only">:</span></span>
        <span class="h-3 overflow-hidden rounded-[4px] bg-primary-soft" aria-hidden="true">
          <span class="block h-3 rounded-r-[4px] bg-primary" [style.width.%]="width(row.count)"></span>
        </span>
        <span class="text-right tabular-nums">{{ row.count }}<span class="sr-only"> {{ unit() }}</span></span>
      </ng-template>
    } @else {
      <p class="m-0 text-ink-muted">{{ empty() }}</p>
    }
  `,
})
export class BarListComponent {
  readonly rows = input.required<BarRow[]>();
  readonly unit = input('assets');
  readonly empty = input('Nothing to show yet.');
  private readonly max = computed(() => Math.max(1, ...this.rows().map((r) => r.count)));

  protected width(count: number): number {
    return (count / this.max()) * 100;
  }
}
