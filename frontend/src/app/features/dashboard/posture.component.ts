import { DatePipe, DecimalPipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { RouterLink } from '@angular/router';
import { NzSkeletonModule } from 'ng-zorro-antd/skeleton';
import { firstValueFrom } from 'rxjs';
import { ApiProblem, toProblem } from '../../core/api/problem';
import { API, IntegrityOverview } from '../../core/api/types';
import { TenantService } from '../../core/tenant/tenant.service';
import { ProblemAlertComponent } from '../../shared/problem-alert.component';

export type Tone = 'critical' | 'attention' | 'good' | 'none';

export interface Posture {
  tone: Tone;
  status: string;
  title: string;
  text: string;
  action: { label: string; link: string; query?: Record<string, string> };
}

const plural = (n: number, one: string, many: string): string => `${n.toLocaleString('en')} ${n === 1 ? one : many}`;

/** The one sentence that matters most. It never says that all is well about something that is not watched. */
export function postureOf(o: IntegrityOverview): Posture {
  const [servers, reporting, directories, trusted] = [Number(o.servers), Number(o.serversReporting), Number(o.directories), Number(o.directoriesWithBaseline)];
  const suspicious = Number(o.openSuspicious);
  const unexpected = Number(o.openUnexpected);
  const silent = servers - reporting;
  if (servers === 0)
    return { tone: 'none', status: 'Not monitored', title: 'No server is monitored yet', text: 'Connect a server to see every change to its files, and whether someone approved it.', action: { label: 'Connect a server', link: '/servers' } };
  if (suspicious > 0)
    return {
      tone: 'critical', status: 'Act now', title: `${plural(suspicious, 'suspicious change needs', 'suspicious changes need')} a decision`,
      text: unexpected > 0 ? `${plural(unexpected, 'more change has', 'more changes have')} no approval either.` : 'A new script or program, or a file that can now be run.',
      action: { label: 'Review suspicious changes', link: '/changes', query: { show: 'suspicious' } },
    };
  if (silent > 0)
    return { tone: 'critical', status: 'Blind spot', title: `${plural(silent, 'server has', 'servers have')} stopped reporting`, text: 'Changes there are not noticed until it reports again.', action: { label: 'See the servers', link: '/servers' } };
  if (unexpected > 0)
    return { tone: 'attention', status: 'Decision needed', title: `${plural(unexpected, 'change needs', 'changes need')} a decision`, text: 'Approve what was planned. What nobody can explain needs a closer look.', action: { label: 'Review changes', link: '/changes' } };
  if (directories === 0)
    return { tone: 'none', status: 'Not monitored', title: 'Choose what to monitor', text: 'The server is connected, but no directory is monitored yet.', action: { label: 'Add a directory', link: '/servers' } };
  if (trusted < directories)
    return { tone: 'attention', status: 'Baseline missing', title: `${plural(directories - trusted, 'directory has', 'directories have')} no approved baseline`, text: 'Without one there is nothing to compare changes with.', action: { label: 'Approve a baseline', link: '/servers' } };
  return { tone: 'good', status: 'As approved', title: 'Every monitored file matches its approved state', text: 'You will be told as soon as that changes.', action: { label: 'See past changes', link: '/changes', query: { show: 'all' } } };
}

const TONES: Record<Tone, string> = { critical: '#ff9a8f', attention: '#ffc766', good: '#6fdca6', none: '#93a3c0' };

/** File integrity at a glance: the headline, how much is covered, and the changes of the last 14 days. */
@Component({
  selector: 'pz-posture',
  imports: [DatePipe, DecimalPipe, RouterLink, NzSkeletonModule, ProblemAlertComponent],
  template: `
    <pz-problem-alert class="mb-4 block" [problem]="problem()" [retryable]="true" (retry)="load()" />
    @if (overview(); as o) {
      @let p = posture()!;
      <section class="pz-posture mb-4 p-6 sm:p-8" aria-labelledby="posture-title">
        <div class="flex flex-wrap items-end justify-between gap-6">
          <div class="max-w-2xl">
            <p class="mb-3 flex items-center gap-2 text-sm font-medium" [style.color]="tones[p.tone]">
              <svg viewBox="0 0 16 16" width="14" height="14" aria-hidden="true">
                @switch (p.tone) {
                  @case ('good') { <path d="M2.5 8.5l3.500 3.500 7.500-8" fill="none" stroke="currentColor" stroke-width="2.200" stroke-linecap="round" stroke-linejoin="round" /> }
                  @case ('none') { <circle cx="8" cy="8" r="6" fill="none" stroke="currentColor" stroke-width="2" stroke-dasharray="3 3" /> }
                  @default { <path d="M8 1.500l7 12.500H1z" fill="currentColor" /> }
                }
              </svg>
              {{ p.status }}
            </p>
            <h2 id="posture-title" class="m-0 text-3xl leading-tight font-semibold tracking-tight text-balance text-white">{{ p.title }}</h2>
            <p class="mt-2 mb-0 text-base">{{ p.text }}</p>
          </div>
          <a class="pz-posture-action" [routerLink]="p.action.link" [queryParams]="p.action.query">{{ p.action.label }}</a>
        </div>
        @if (+o.servers > 0) {
          <dl class="mt-8 mb-0 grid grid-cols-2 gap-x-6 gap-y-5 border-t border-(--pz-rail-line) pt-6 lg:grid-cols-4">
            <div>
              <dt class="text-sm text-(--pz-rail-muted)">Servers reporting</dt>
              <dd class="m-0 mt-1 text-xl font-semibold text-white">{{ o.serversReporting }} of {{ o.servers }}</dd>
            </div>
            <div>
              <dt class="text-sm text-(--pz-rail-muted)">Directories with a baseline</dt>
              <dd class="m-0 mt-1 text-xl font-semibold text-white">{{ o.directoriesWithBaseline }} of {{ o.directories }}</dd>
            </div>
            <div>
              <dt class="text-sm text-(--pz-rail-muted)">Files watched</dt>
              <dd class="m-0 mt-1 text-xl font-semibold text-white">{{ +o.files | number }}</dd>
            </div>
            <div>
              <dt class="text-sm text-(--pz-rail-muted)">Everything compared since</dt>
              <dd class="m-0 mt-1 text-xl font-semibold text-white">{{ o.lastComparedAt ? (o.lastComparedAt | date: 'd MMM, HH:mm') : 'Not yet' }}</dd>
            </div>
          </dl>
        }
      </section>

      @if (+o.servers > 0) {
        <section class="mb-8 rounded-pz border border-line bg-surface p-6" aria-labelledby="days-title">
          <div class="mb-5 flex flex-wrap items-baseline justify-between gap-x-6 gap-y-2">
            <h2 id="days-title" class="m-0 text-base font-semibold">File changes, last 14 days</h2>
            <ul class="m-0 flex list-none flex-wrap gap-x-5 gap-y-1 p-0 text-sm text-ink-muted" aria-label="Colours of the chart">
              @for (k of kinds; track k.key) {
                <li class="flex items-center gap-2"><span class="size-2.5 rounded-[2px]" [style.background]="k.color" aria-hidden="true"></span>{{ k.label }} {{ total(k.key) | number }}</li>
              }
            </ul>
          </div>
          @if (highest() === 0) {
            <p class="m-0 rounded-pz bg-surface-muted p-5 text-ink-muted">No file has changed in the last 14 days.</p>
          } @else {
            <div aria-hidden="true">
              <div class="flex gap-3">
                <div class="flex h-44 w-8 shrink-0 flex-col justify-between text-right text-xs text-ink-muted tabular-nums"><span>{{ highest() | number }}</span><span>0</span></div>
                <div class="flex h-44 min-w-0 flex-1 gap-1 border-t border-b border-line">
                  @for (d of o.days; track d.date) {
                    <div class="pz-day">
                      @for (k of drawn; track k.key) {
                        @if (+d[k.key] > 0) {
                          <span [style.background]="k.color" [style.height.%]="height(+d[k.key])" [style.min-height.px]="3"></span>
                        }
                      }
                      <span class="pz-day-tip">
                        <strong class="block">{{ d.date | date: 'EEE d MMM' }}</strong>
                        @for (k of kinds; track k.key) { <span class="block">{{ k.label }}: {{ +d[k.key] | number }}</span> }
                      </span>
                    </div>
                  }
                </div>
              </div>
              <div class="mt-2 ml-11 flex justify-between text-xs text-ink-muted"><span>{{ o.days[0]?.date | date: 'd MMM' }}</span><span>{{ o.days[o.days.length - 1]?.date | date: 'd MMM' }}</span></div>
            </div>
          }
          <table class="sr-only">
            <caption>File changes by day</caption>
            <thead><tr><th scope="col">Day</th>@for (k of kinds; track k.key) { <th scope="col">{{ k.label }}</th> }</tr></thead>
            <tbody>
              @for (d of o.days; track d.date) {
                <tr><th scope="row">{{ d.date | date: 'mediumDate' }}</th>@for (k of kinds; track k.key) { <td>{{ d[k.key] }}</td> }</tr>
              }
            </tbody>
          </table>
        </section>
      }
    } @else if (!problem()) {
      <nz-skeleton class="mb-6 block" [nzActive]="true" [nzParagraph]="{ rows: 4 }" aria-busy="true" aria-label="Loading the state of your servers" />
    }
  `,
})
export class PostureComponent {
  private readonly http = inject(HttpClient);
  private readonly tenant = inject(TenantService);
  protected readonly tones = TONES;
  protected readonly overview = signal<IntegrityOverview | null>(null);
  protected readonly problem = signal<ApiProblem | null>(null);
  protected readonly posture = computed(() => (this.overview() ? postureOf(this.overview()!) : null));
  private run = 0;

  protected readonly kinds = [
    { key: 'approved', label: 'Approved', color: 'var(--pz-approved)' },
    { key: 'unexpected', label: 'Unexpected', color: 'var(--pz-unexpected)' },
    { key: 'suspicious', label: 'Suspicious', color: 'var(--pz-suspicious)' },
  ] as const;
  /** From top to bottom, so approved changes stand on the baseline. */
  protected readonly drawn = [...this.kinds].reverse();

  protected readonly highest = computed(() =>
    Math.max(0, ...(this.overview()?.days ?? []).map((d) => Number(d.approved) + Number(d.unexpected) + Number(d.suspicious))),
  );

  constructor() {
    effect(() => {
      if (this.tenant.current()) untracked(() => void this.load());
    });
  }

  protected total(key: 'approved' | 'unexpected' | 'suspicious'): number {
    return (this.overview()?.days ?? []).reduce((sum, d) => sum + Number(d[key]), 0);
  }

  /** In percent. The gaps between the parts come out of them evenly. */
  protected height(count: number): number {
    return (count / Math.max(1, this.highest())) * 100;
  }

  protected async load(): Promise<void> {
    const run = ++this.run;
    this.overview.set(null);
    this.problem.set(null);
    try {
      const overview = await firstValueFrom(this.http.get<IntegrityOverview>(`${API}/integrity/overview`));
      if (run === this.run) this.overview.set(overview);
    } catch (error) {
      if (run === this.run) this.problem.set(toProblem(error));
    }
  }
}
