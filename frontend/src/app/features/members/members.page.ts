import { DatePipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { FormsModule, NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { NzAlertModule } from 'ng-zorro-antd/alert';
import { NzButtonModule } from 'ng-zorro-antd/button';
import { NzFormModule } from 'ng-zorro-antd/form';
import { NzInputModule } from 'ng-zorro-antd/input';
import { NzPopconfirmModule } from 'ng-zorro-antd/popconfirm';
import { NzSelectModule } from 'ng-zorro-antd/select';
import { NzTableModule } from 'ng-zorro-antd/table';
import { NzTagModule } from 'ng-zorro-antd/tag';
import { firstValueFrom } from 'rxjs';
import { ApiProblem, toProblem } from '../../core/api/problem';
import { API, InvitationInfo, ListResponse, MemberResponse, Page, RoleInfo } from '../../core/api/types';
import { AuthService } from '../../core/auth/auth.service';
import { TenantService } from '../../core/tenant/tenant.service';
import { CanDirective } from '../../shared/can.directive';
import { CursorList } from '../../shared/cursor-list';
import { valid } from '../../shared/forms';
import { OrganizationStateComponent } from '../../shared/organization-state.component';
import { ProblemAlertComponent } from '../../shared/problem-alert.component';

/** What each role may do, summarised from the permission matrix of spec 001 (AccessPolicy). The API decides. */
export const ROLE_HELP: Record<string, string> = {
  owner: 'Everything, including deleting the organization and changing Owners',
  admin: 'Everything except deleting the organization and changing Owners',
  analyst: 'Changes assets, runs scans, approves baselines and actions, reads the audit log',
  developer: 'Changes assets and runs scans',
  viewer: 'Reads the organization, its members and assets',
};

/** Members with their roles and, for those who manage members, invitations. */
@Component({
  selector: 'pz-members-page',
  imports: [
    DatePipe, FormsModule, ReactiveFormsModule, NzAlertModule, NzButtonModule, NzFormModule, NzInputModule, NzPopconfirmModule, NzSelectModule,
    NzTableModule, NzTagModule, CanDirective, OrganizationStateComponent, ProblemAlertComponent,
  ],
  template: `
    <pz-organization-state>
      <h1 class="mb-4 text-2xl font-semibold">Members</h1>
      <div aria-live="polite">
        @if (notice(); as n) {
          <nz-alert class="mb-4 block" nzType="success" nzShowIcon [nzMessage]="n" />
        }
      </div>
      <pz-problem-alert class="mb-4 block" [problem]="problem()" />
      <pz-problem-alert class="mb-4 block" [problem]="members.problem()" [retryable]="true" (retry)="members.reload()" />

      <nz-table #table [nzData]="members.items()" [nzFrontPagination]="false" [nzShowPagination]="false" [nzLoading]="!members.loaded() && members.loading()" [nzScroll]="{ x: '760px' }">
        <caption class="sr-only">Members</caption>
        <thead>
          <tr>
            <th scope="col">Name</th>
            <th scope="col">Email</th>
            <th scope="col">Roles</th>
            <th scope="col">Member since</th>
            @if (canManage()) {
              <th scope="col"><span class="sr-only">Actions</span></th>
            }
          </tr>
        </thead>
        <tbody>
          @for (m of table.data; track m.id) {
            <tr>
              <td>
                {{ m.displayName }}
                @if (m.userId === auth.user()?.id) {
                  <span class="text-ink-muted">(you)</span>
                }
              </td>
              <td class="break-all">{{ m.email }}</td>
              <td>
                @if (editing() === m.id) {
                  <label [for]="'roles-' + m.id" class="sr-only">Roles of {{ m.displayName }}</label>
                  <nz-select [nzId]="'roles-' + m.id" nzMode="multiple" class="min-w-56" [(ngModel)]="editRoles" nzPlaceHolder="Choose roles">
                    @for (r of roles(); track r.id) {
                      <nz-option [nzValue]="r.id" [nzLabel]="r.name" />
                    }
                  </nz-select>
                } @else {
                  @for (r of m.roles; track r.id) {
                    <nz-tag>{{ r.name }}</nz-tag>
                  }
                }
              </td>
              <td>{{ m.createdAt | date: 'mediumDate' }}</td>
              @if (canManage()) {
                <td class="whitespace-nowrap text-right">
                  @if (editing() === m.id) {
                    <button nz-button nzType="primary" nzSize="small" type="button" [nzLoading]="busy()" (click)="saveRoles(m)">Save</button>
                    <button nz-button nzSize="small" type="button" class="ml-2" (click)="editing.set(null)">Cancel</button>
                  } @else {
                    <button nz-button nzSize="small" type="button" [attr.aria-label]="'Change roles of ' + m.displayName" (click)="startEdit(m)">Change roles</button>
                    <button
                      nz-button
                      nzSize="small"
                      nzDanger
                      type="button"
                      class="ml-2"
                      [attr.aria-label]="'Remove ' + m.displayName"
                      nz-popconfirm
                      [nzPopconfirmTitle]="'Remove ' + m.displayName + ' from this organization? They lose access at once.'"
                      nzOkText="Remove"
                      nzOkDanger
                      (nzOnConfirm)="remove(m)"
                    >
                      Remove
                    </button>
                  }
                </td>
              }
            </tr>
          }
        </tbody>
      </nz-table>
      @if (members.next()) {
        <button nz-button type="button" class="mt-3" [nzLoading]="members.loading()" (click)="members.more()">Load more</button>
      }

      <details class="mt-6 max-w-3xl">
        <summary class="cursor-pointer text-sm">What the roles may do</summary>
        <dl class="mt-2 grid grid-cols-[8rem_1fr] gap-x-4 gap-y-1 text-sm">
          @for (r of roles(); track r.id) {
            <dt class="font-medium">{{ r.name }}</dt>
            <dd class="m-0">{{ help(r.key) }}</dd>
          }
        </dl>
      </details>

      <section *pzCan="'member.manage'" class="mt-10" aria-labelledby="invite-heading">
        <h2 id="invite-heading" class="mb-3 text-lg font-semibold">Invitations</h2>
        <form nz-form nzLayout="inline" class="mb-4 flex flex-wrap items-start gap-y-2" [formGroup]="inviteForm" (ngSubmit)="invite()">
          <nz-form-item>
            <nz-form-label nzFor="invite-email" nzRequired>Email</nz-form-label>
            <nz-form-control nzErrorTip="Enter an email address.">
              <input nz-input id="invite-email" type="email" formControlName="email" autocomplete="off" class="w-72 max-w-full" />
            </nz-form-control>
          </nz-form-item>
          <nz-form-item>
            <nz-form-label nzFor="invite-role" nzRequired>Role</nz-form-label>
            <nz-form-control nzErrorTip="Choose a role.">
              <nz-select nzId="invite-role" formControlName="roleId" class="w-40" nzPlaceHolder="Role">
                @for (r of roles(); track r.id) {
                  <nz-option [nzValue]="r.id" [nzLabel]="r.name" />
                }
              </nz-select>
            </nz-form-control>
          </nz-form-item>
          <button nz-button nzType="primary" type="submit" [nzLoading]="busy()" [disabled]="roles().length === 0">Send invitation</button>
        </form>
        <p class="mb-4 text-sm text-ink-muted">The link works once, for 7 days, and only for someone signed in with that address. Inviting an address again replaces its open invitation.</p>
        <pz-problem-alert class="mb-4 block" [problem]="invitations.problem()" [retryable]="true" (retry)="invitations.reload()" />
        @if (invitations.loaded() && invitations.items().length === 0) {
          <p class="text-ink-muted">No open invitations.</p>
        } @else {
          <nz-table #open [nzData]="invitations.items()" [nzFrontPagination]="false" [nzShowPagination]="false" nzSize="small" [nzScroll]="{ x: '600px' }">
            <caption class="sr-only">Open invitations</caption>
            <thead>
              <tr>
                <th scope="col">Email</th>
                <th scope="col">Role</th>
                <th scope="col">Expires</th>
                <th scope="col"><span class="sr-only">Actions</span></th>
              </tr>
            </thead>
            <tbody>
              @for (i of open.data; track i.id) {
                <tr>
                  <td class="break-all">{{ i.email }}</td>
                  <td>{{ roleName(i.roleId) }}</td>
                  <td>{{ i.expiresAt | date: 'medium' }}</td>
                  <td class="text-right">
                    <button
                      nz-button
                      nzSize="small"
                      type="button"
                      [attr.aria-label]="'Cancel invitation for ' + i.email"
                      nz-popconfirm
                      nzPopconfirmTitle="Cancel this invitation? Its link stops working."
                      nzOkText="Cancel invitation"
                      nzCancelText="Keep"
                      (nzOnConfirm)="cancelInvitation(i)"
                    >
                      Cancel
                    </button>
                  </td>
                </tr>
              }
            </tbody>
          </nz-table>
          @if (invitations.next()) {
            <button nz-button type="button" class="mt-3" [nzLoading]="invitations.loading()" (click)="invitations.more()">Load more</button>
          }
        }
      </section>
    </pz-organization-state>
  `,
})
export class MembersPage {
  private readonly http = inject(HttpClient);
  protected readonly auth = inject(AuthService);
  private readonly tenant = inject(TenantService);

  protected readonly roles = signal<RoleInfo[]>([]);
  protected readonly editing = signal<string | null>(null);
  protected editRoles: string[] = [];
  protected readonly busy = signal(false);
  protected readonly notice = signal<string | null>(null);
  protected readonly problem = signal<ApiProblem | null>(null);
  protected readonly canManage = computed(() => this.tenant.permissions().has('member.manage'));
  /** Kept until the invitation is sent, so that sending again after a lost answer does not invite twice. */
  private inviteKey: string | null = null;

  protected readonly inviteForm = inject(NonNullableFormBuilder).group({
    email: ['', [Validators.required, Validators.email, Validators.maxLength(254)]],
    roleId: ['', Validators.required],
  });

  protected readonly members = new CursorList<MemberResponse>((cursor) =>
    firstValueFrom(this.http.get<Page<MemberResponse>>(`${API}/members`, { params: cursor ? { limit: 100, cursor } : { limit: 100 } })),
  );

  protected readonly invitations = new CursorList<InvitationInfo>((cursor) =>
    firstValueFrom(
      this.http.get<Page<InvitationInfo>>(`${API}/organizations/${this.tenant.currentId()}/invitations`, { params: cursor ? { limit: 100, cursor } : { limit: 100 } }),
    ),
  );

  constructor() {
    this.inviteForm.valueChanges.subscribe(() => (this.inviteKey = null));
    effect(() => {
      if (!this.tenant.current()) return;
      untracked(() => {
        this.editing.set(null);
        this.notice.set(null);
        this.problem.set(null);
        void this.members.reload();
        void this.loadRoles();
        if (this.canManage()) void this.invitations.reload();
      });
    });
  }

  protected help(key: string): string {
    return ROLE_HELP[key] ?? '';
  }

  protected roleName(id: string): string {
    return this.roles().find((r) => r.id === id)?.name ?? 'Unknown role';
  }

  protected startEdit(member: MemberResponse): void {
    this.editRoles = member.roles.map((r) => r.id);
    this.editing.set(member.id);
  }

  protected saveRoles(member: MemberResponse): Promise<void> {
    return this.act(async () => {
      await firstValueFrom(this.http.patch(`${API}/members/${member.id}`, { roleIds: this.editRoles }));
      this.editing.set(null);
      await this.members.reload();
      // Your own roles may have changed what you can do.
      if (member.userId === this.auth.user()?.id) await this.tenant.select(this.tenant.currentId()!);
      return `Roles of ${member.displayName} changed.`;
    });
  }

  protected remove(member: MemberResponse): Promise<void> {
    return this.act(async () => {
      await firstValueFrom(this.http.delete(`${API}/members/${member.id}`));
      await this.members.reload();
      return `${member.displayName} was removed.`;
    });
  }

  protected invite(): Promise<void> {
    if (!valid(this.inviteForm)) return Promise.resolve();
    this.inviteKey ??= crypto.randomUUID();
    const key = this.inviteKey;
    return this.act(async () => {
      const { email, roleId } = this.inviteForm.getRawValue();
      await firstValueFrom(
        this.http.post(`${API}/organizations/${this.tenant.currentId()}/invitations`, { email: email.trim(), roleId }, { headers: { 'Idempotency-Key': key } }),
      );
      this.inviteForm.reset({ email: '', roleId });
      this.inviteKey = null;
      await this.invitations.reload();
      return `Invitation sent to ${email.trim()}.`;
    });
  }

  protected cancelInvitation(invitation: InvitationInfo): Promise<void> {
    return this.act(async () => {
      await firstValueFrom(this.http.delete(`${API}/organizations/${this.tenant.currentId()}/invitations/${invitation.id}`));
      await this.invitations.reload();
      return `Invitation for ${invitation.email} cancelled.`;
    });
  }

  private async loadRoles(): Promise<void> {
    try {
      const result = await firstValueFrom(this.http.get<ListResponse<RoleInfo>>(`${API}/roles`));
      this.roles.set(result.items);
      if (!this.inviteForm.controls.roleId.value) {
        const viewer = result.items.find((r) => r.key === 'viewer');
        if (viewer) this.inviteForm.controls.roleId.setValue(viewer.id);
      }
    } catch (error) {
      this.problem.set(toProblem(error));
    }
  }

  private async act(work: () => Promise<string>): Promise<void> {
    this.busy.set(true);
    this.problem.set(null);
    this.notice.set(null);
    try {
      this.notice.set(await work());
    } catch (error) {
      this.problem.set(toProblem(error));
    } finally {
      this.busy.set(false);
    }
  }
}
