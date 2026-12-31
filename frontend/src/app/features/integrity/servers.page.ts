import { DatePipe, DecimalPipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Component, effect, inject, signal, untracked } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { NzAlertModule } from 'ng-zorro-antd/alert';
import { NzButtonModule } from 'ng-zorro-antd/button';
import { NzInputModule } from 'ng-zorro-antd/input';
import { NzPopconfirmModule } from 'ng-zorro-antd/popconfirm';
import { NzSelectModule } from 'ng-zorro-antd/select';
import { NzTagModule } from 'ng-zorro-antd/tag';
import { firstValueFrom } from 'rxjs';
import { ApiProblem, toProblem } from '../../core/api/problem';
import { API, AgentResponse, AssetResponse, BaselineResponse, DirectoryResponse, EnrollmentTokenResponse, Page } from '../../core/api/types';
import { TenantService } from '../../core/tenant/tenant.service';
import { CanDirective } from '../../shared/can.directive';
import { CursorList } from '../../shared/cursor-list';
import { AGENT_STATUS_TAGS, DIRECTORY_STATUS_TAGS } from '../../shared/labels';
import { OrganizationStateComponent } from '../../shared/organization-state.component';
import { ProblemAlertComponent } from '../../shared/problem-alert.component';

/** One pattern a line, without empty lines. */
export function patterns(text: string): string[] {
  return text.split('\n').map((line) => line.trim()).filter((line) => line.length > 0);
}

/** Servers with an agent, the directories it watches, and their baselines (spec 005). */
@Component({
  selector: 'pz-servers-page',
  imports: [
    DatePipe, DecimalPipe, FormsModule, RouterLink, NzAlertModule, NzButtonModule, NzInputModule, NzPopconfirmModule, NzSelectModule, NzTagModule,
    CanDirective, OrganizationStateComponent, ProblemAlertComponent,
  ],
  template: `
    <pz-organization-state>
      <h1 class="mb-1 text-2xl font-semibold">Monitored servers</h1>
      <p class="mb-4 text-ink-muted">A small program on the server, the agent, reports changes of files. It reads only folders that you allow on the server itself.</p>

      <section *pzCan="'baseline.approve'" class="mb-6 rounded-pz border border-line bg-surface p-4" aria-labelledby="connect-title">
        <h2 id="connect-title" class="mb-2 text-lg font-semibold">Connect a server</h2>
        <pz-problem-alert class="mb-3 block" [problem]="tokenProblem()" />
        @if (serverAssets(); as assets) {
          @if (assets.length === 0) {
            <p class="m-0">Register the server as an asset first. <a class="pz-link" routerLink="/assets/new">Register an asset</a></p>
          } @else {
            <form class="flex flex-wrap items-end gap-3" (ngSubmit)="createToken()">
              <div class="w-full max-w-sm">
                <label for="connect-asset" class="mb-1 block text-sm">Server</label>
                <nz-select nzId="connect-asset" name="asset" class="w-full" nzShowSearch nzPlaceHolder="Choose a server" [(ngModel)]="assetId">
                  @for (a of assets; track a.id) {
                    <nz-option [nzValue]="a.id" [nzLabel]="a.name" />
                  }
                </nz-select>
              </div>
              <button nz-button nzType="primary" type="submit" [disabled]="!assetId" [nzLoading]="busy() === 'token'">Create a token</button>
            </form>
          }
        }
        <div aria-live="polite">
          @if (token(); as t) {
            <nz-alert class="mt-4 block" nzType="info" nzShowIcon nzMessage="Token for one installation" [nzDescription]="steps" />
            <ng-template #steps>
              <p class="mb-2">It works once, until {{ t.expiresAt | date: 'shortTime' }}, and is shown only now. On the server, in the unpacked folder of the agent, run the installer and enter the token when it asks:</p>
              <p class="mb-2 font-mono break-all select-all">{{ t.token }}</p>
              <p class="mb-1">Linux: <code class="font-mono break-all select-all">sudo ./install.sh {{ address }} /var/www/html</code></p>
              <p class="m-0">Windows: <code class="font-mono break-all select-all">.\\install.ps1 -Server {{ address }} -Allow C:\\inetpub\\wwwroot</code></p>
            </ng-template>
          }
        </div>
      </section>

      <div aria-live="polite">
        @if (done(); as message) {
          <nz-alert class="mb-4 block" nzType="success" nzShowIcon [nzMessage]="message" nzCloseable (nzOnClose)="done.set(null)" />
        }
      </div>
      <pz-problem-alert class="mb-4 block" [problem]="problem()" />
      <pz-problem-alert class="mb-4 block" [problem]="agents.problem()" [retryable]="true" (retry)="agents.reload()" />
      @if (agents.loaded() && agents.items().length === 0) {
        <p class="rounded-pz border border-line bg-surface p-6 text-ink-muted">No server is connected yet.</p>
      }
      @for (agent of agents.items(); track agent.id) {
        <section class="mb-4 rounded-pz border border-line bg-surface p-4" [attr.aria-labelledby]="'agent-' + agent.id">
          <div class="mb-3 flex flex-wrap items-center gap-2">
            <h2 [id]="'agent-' + agent.id" class="m-0 text-lg font-semibold">{{ agent.assetName }}</h2>
            <nz-tag [nzColor]="agentTags[agent.status]?.color">{{ agentTags[agent.status]?.label ?? agent.status }}</nz-tag>
            @if (agent.resynchronizing) {
              <nz-tag nzColor="processing">Comparing everything</nz-tag>
            }
            <span class="flex-1"></span>
            @if (agent.status !== 'revoked') {
              <button
                *pzCan="'baseline.approve'" nz-button nzSize="small" nzDanger type="button" nz-popconfirm
                nzPopconfirmTitle="protectZ will refuse this agent from now on. Its history stays. Disconnect?" (nzOnConfirm)="revoke(agent)"
                [attr.aria-label]="'Disconnect ' + agent.assetName"
              >
                Disconnect
              </button>
            }
          </div>
          <p class="mb-3 text-sm text-ink-muted">
            {{ agent.hostName }}, {{ agent.platform === 'windows' ? 'Windows' : 'Linux' }}, agent {{ agent.version }}. Last report:
            @if (agent.lastHeartbeatAt) {
              <time [attr.datetime]="agent.lastHeartbeatAt">{{ agent.lastHeartbeatAt | date: 'medium' }}</time>.
            }
            @if (+agent.queuedEvents > 0) { {{ +agent.queuedEvents | number }} events wait on the server. }
            @if (+agent.skippedFiles > 0) { {{ +agent.skippedFiles | number }} files could not be read. }
          </p>

          @for (d of agent.directories; track d.id) {
            <div class="mb-3 border-t border-line pt-3">
              <div class="flex flex-wrap items-center gap-2">
                <h3 class="m-0 font-mono text-base break-all">{{ d.path }}</h3>
                @if (d.enabled) {
                  <nz-tag [nzColor]="directoryTags[d.status]?.color">{{ directoryTags[d.status]?.label ?? d.status }}</nz-tag>
                } @else {
                  <nz-tag>Paused</nz-tag>
                }
                <span class="flex-1"></span>
                <a class="pz-link" routerLink="/changes" [queryParams]="{ directoryId: d.id, show: 'all' }" [attr.aria-label]="'Changes in ' + d.path">Changes</a>
              </div>
              @if (d.statusDetail) {
                <p class="mt-1 mb-0 text-sm">{{ d.statusDetail }}</p>
              }
              <p class="mt-1 mb-2 text-sm text-ink-muted">
                @if (d.lastScanAt) { Compared completely: <time [attr.datetime]="d.lastScanAt">{{ d.lastScanAt | date: 'medium' }}</time>. } @else { Not read completely yet. }
                @if (d.exclude.length) { Left out: <span class="font-mono">{{ d.exclude.join(', ') }}</span>. }
                @if (d.changing.length) { Changing in normal use: <span class="font-mono">{{ d.changing.join(', ') }}</span>. }
              </p>
              @if (baselines()[d.id]; as b) {
                <p class="mb-2 text-sm">
                  @if (b[0]; as current) {
                    Baseline {{ current.version }} with {{ +current.files | number }} {{ +current.files === 1 ? 'file' : 'files' }}, approved by {{ current.approvedByName ?? 'someone' }} on
                    {{ current.approvedAt | date: 'medium' }}: {{ current.reason }}
                  } @else {
                    No baseline yet: approve the state of the directory when you know that it is right.
                  }
                </p>
              }
              @if (d.enabled && d.firstScanAt && agent.status !== 'revoked') {
                <div *pzCan="'baseline.approve'">
                  @if (approving() === d.id) {
                    <form class="flex flex-wrap items-end gap-2" (ngSubmit)="approve(d)">
                      <div class="w-full max-w-md">
                        <label [for]="'reason-' + d.id" class="mb-1 block text-sm">Why is the state right now the expected one?</label>
                        <input nz-input [id]="'reason-' + d.id" name="reason" required minlength="3" maxlength="500" [(ngModel)]="reason" autocomplete="off" placeholder="Release 1.4 deployed" />
                      </div>
                      <button nz-button nzType="primary" type="submit" [disabled]="reason.trim().length < 3" [nzLoading]="busy() === d.id">Approve baseline</button>
                      <button nz-button type="button" (click)="approving.set(null)">Cancel</button>
                    </form>
                  } @else {
                    <button nz-button nzSize="small" type="button" (click)="startApproval(d)" [attr.aria-label]="'Approve current state of ' + d.path">Approve current state</button>
                  }
                </div>
              }
              <button
                *pzCan="'baseline.approve'" nz-button nzSize="small" nzType="link" type="button" class="mt-1 px-0" [nzLoading]="busy() === 'toggle-' + d.id"
                (click)="toggle(d)" [attr.aria-label]="(d.enabled ? 'Pause monitoring' : 'Resume monitoring') + ' of ' + d.path"
              >
                {{ d.enabled ? 'Pause monitoring' : 'Resume monitoring' }}
              </button>
            </div>
          }

          @if (agent.status !== 'revoked') {
            <div *pzCan="'baseline.approve'" class="border-t border-line pt-3">
              @if (adding() === agent.id) {
                <form (ngSubmit)="add(agent)" class="max-w-xl">
                  <label [for]="'path-' + agent.id" class="mb-1 block text-sm">Directory (full path, inside a folder allowed at installation)</label>
                  <input nz-input [id]="'path-' + agent.id" name="path" required maxlength="1000" class="font-mono" [(ngModel)]="path" autocomplete="off" spellcheck="false" />
                  <label [for]="'changing-' + agent.id" class="mt-3 mb-1 block text-sm">Paths that change in normal use, one a line, such as logs/** (listed, no alert)</label>
                  <textarea nz-input [id]="'changing-' + agent.id" name="changing" rows="2" class="font-mono" [(ngModel)]="changing" spellcheck="false"></textarea>
                  <label [for]="'exclude-' + agent.id" class="mt-3 mb-1 block text-sm">Paths to leave out, one a line, such as cache/** (not monitored at all)</label>
                  <textarea nz-input [id]="'exclude-' + agent.id" name="exclude" rows="2" class="font-mono" [(ngModel)]="exclude" spellcheck="false"></textarea>
                  <div class="mt-3 flex gap-2">
                    <button nz-button nzType="primary" type="submit" [disabled]="!path.trim()" [nzLoading]="busy() === 'add'">Monitor directory</button>
                    <button nz-button type="button" (click)="adding.set(null)">Cancel</button>
                  </div>
                </form>
              } @else {
                <button nz-button type="button" (click)="startAdding(agent)" [attr.aria-label]="'Add a directory on ' + agent.assetName">Add a directory</button>
              }
            </div>
          }
        </section>
      }
      @if (agents.next()) {
        <div class="mt-4 text-center"><button nz-button type="button" [nzLoading]="agents.loading()" (click)="agents.more()">Load more</button></div>
      }
    </pz-organization-state>
  `,
})
export class ServersPage {
  private readonly http = inject(HttpClient);
  private readonly tenant = inject(TenantService);

  protected readonly address = location.origin;
  protected readonly agentTags = AGENT_STATUS_TAGS;
  protected readonly directoryTags = DIRECTORY_STATUS_TAGS;
  protected readonly serverAssets = signal<AssetResponse[] | null>(null);
  protected readonly token = signal<EnrollmentTokenResponse | null>(null);
  protected readonly tokenProblem = signal<ApiProblem | null>(null);
  protected readonly problem = signal<ApiProblem | null>(null);
  protected readonly done = signal<string | null>(null);
  protected readonly busy = signal<string | null>(null);
  protected readonly adding = signal<string | null>(null);
  protected readonly approving = signal<string | null>(null);
  /** Newest first, by directory. */
  protected readonly baselines = signal<Record<string, BaselineResponse[]>>({});
  protected assetId: string | null = null;
  protected path = '';
  protected exclude = '';
  protected changing = '';
  protected reason = '';

  protected readonly agents = new CursorList<AgentResponse>(async (cursor) => {
    const params: Record<string, string | number> = { limit: 25 };
    if (cursor) params['cursor'] = cursor;
    const page = await firstValueFrom(this.http.get<Page<AgentResponse>>(`${API}/agents`, { params }));
    for (const directory of page.items.flatMap((a) => a.directories)) void this.loadBaseline(directory.id);
    return page;
  });

  constructor() {
    effect(() => {
      if (!this.tenant.current()) return;
      untracked(() => {
        this.token.set(null);
        this.assetId = null;
        this.adding.set(null);
        this.approving.set(null);
        this.baselines.set({});
        void this.agents.reload();
        if (this.tenant.can('baseline.approve')) void this.loadAssets();
      });
    });
  }

  private async loadAssets(): Promise<void> {
    try {
      const page = await firstValueFrom(this.http.get<Page<AssetResponse>>(`${API}/assets`, { params: { type: 'server', status: 'active', limit: 100 } }));
      this.serverAssets.set(page.items);
    } catch (error) {
      this.tokenProblem.set(toProblem(error));
    }
  }

  private async loadBaseline(directoryId: string): Promise<void> {
    try {
      const page = await firstValueFrom(this.http.get<Page<BaselineResponse>>(`${API}/integrity/directories/${directoryId}/baselines`, { params: { limit: 1 } }));
      this.baselines.update((all) => ({ ...all, [directoryId]: page.items }));
    } catch (error) {
      this.problem.set(toProblem(error));
    }
  }

  protected async createToken(): Promise<void> {
    this.tokenProblem.set(null);
    this.busy.set('token');
    try {
      this.token.set(await firstValueFrom(this.http.post<EnrollmentTokenResponse>(`${API}/agents/enrollment-tokens`, { assetId: this.assetId })));
    } catch (error) {
      this.tokenProblem.set(toProblem(error));
    } finally {
      this.busy.set(null);
    }
  }

  protected startAdding(agent: AgentResponse): void {
    [this.path, this.exclude, this.changing] = ['', '', ''];
    this.adding.set(agent.id);
    setTimeout(() => document.getElementById(`path-${agent.id}`)?.focus());
  }

  protected add(agent: AgentResponse): Promise<void> {
    return this.run('add', `${this.path.trim()} is monitored as soon as the agent has read it.`, async () => {
      const body = { agentId: agent.id, path: this.path.trim(), exclude: patterns(this.exclude), changing: patterns(this.changing) };
      await firstValueFrom(this.http.post(`${API}/integrity/directories`, body));
      this.adding.set(null);
    });
  }

  protected startApproval(directory: DirectoryResponse): void {
    this.reason = '';
    this.approving.set(directory.id);
    setTimeout(() => document.getElementById(`reason-${directory.id}`)?.focus());
  }

  protected approve(directory: DirectoryResponse): Promise<void> {
    return this.run(directory.id, `The current state of ${directory.path} is the new baseline.`, async () => {
      await firstValueFrom(this.http.post(`${API}/integrity/directories/${directory.id}/baselines`, { reason: this.reason.trim() }));
      this.approving.set(null);
    });
  }

  protected toggle(directory: DirectoryResponse): Promise<void> {
    return this.run(`toggle-${directory.id}`, `Monitoring of ${directory.path} is ${directory.enabled ? 'paused' : 'on again'}.`, async () => {
      await firstValueFrom(this.http.patch(`${API}/integrity/directories/${directory.id}`, { enabled: !directory.enabled }));
    });
  }

  protected revoke(agent: AgentResponse): Promise<void> {
    return this.run('revoke', `${agent.assetName} is disconnected.`, async () => {
      await firstValueFrom(this.http.post(`${API}/agents/${agent.id}/revoke`, {}));
    });
  }

  private async run(name: string, message: string, work: () => Promise<void>): Promise<void> {
    this.busy.set(name);
    this.problem.set(null);
    this.done.set(null);
    try {
      await work();
      this.done.set(message);
      await this.agents.reload();
    } catch (error) {
      this.problem.set(toProblem(error));
    } finally {
      this.busy.set(null);
    }
  }
}
