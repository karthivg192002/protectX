import { Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { NzAlertModule } from 'ng-zorro-antd/alert';
import { NzButtonModule } from 'ng-zorro-antd/button';
import { NzEmptyModule } from 'ng-zorro-antd/empty';
import { NzSkeletonModule } from 'ng-zorro-antd/skeleton';
import { TenantService } from '../core/tenant/tenant.service';
import { ProblemAlertComponent } from './problem-alert.component';

/**
 * Wraps every screen of an organization. Shows its content only once the current organization is loaded, and
 * otherwise the reason: no organization yet, two-step sign-in needed, an error, or loading.
 */
@Component({
  selector: 'pz-organization-state',
  imports: [RouterLink, NzAlertModule, NzButtonModule, NzEmptyModule, NzSkeletonModule, ProblemAlertComponent],
  template: `
    @if (tenant.organizations()?.length === 0) {
      <h1 class="mb-6 text-2xl font-semibold">Welcome to protectZ</h1>
      <nz-empty nzNotFoundContent="You are not in an organization yet. Create one, or open an invitation link you received." [nzNotFoundFooter]="create" />
      <ng-template #create><a nz-button nzType="primary" routerLink="/organizations/new">Create an organization</a></ng-template>
    } @else if (tenant.problem(); as problem) {
      @if (problem.code === 'mfa_required') {
        <h1 class="mb-6 text-2xl font-semibold">Set up two-step sign-in</h1>
        <nz-alert
          nzType="warning"
          nzShowIcon
          nzMessage="Your role in this organization needs two-step sign-in."
          nzDescription="Owners, Admins and Analysts can only work in a session that passed two-step sign-in. Set it up now; it takes a minute with an authenticator app."
          [nzAction]="setUp"
        />
        <ng-template #setUp><a nz-button nzType="primary" routerLink="/account/security">Set up</a></ng-template>
      } @else {
        <pz-problem-alert [problem]="problem" [retryable]="true" (retry)="reload()" />
      }
    } @else if (tenant.current()) {
      <ng-content />
    } @else {
      <nz-skeleton [nzActive]="true" [nzParagraph]="{ rows: 3 }" aria-busy="true" aria-label="Loading" />
    }
  `,
})
export class OrganizationStateComponent {
  protected readonly tenant = inject(TenantService);

  protected reload(): void {
    const id = this.tenant.currentId();
    if (id) void this.tenant.select(id);
  }
}
