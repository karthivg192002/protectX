import { Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { NzButtonModule } from 'ng-zorro-antd/button';
import { TenantService } from '../../core/tenant/tenant.service';
import { CanDirective } from '../../shared/can.directive';
import { OrganizationStateComponent } from '../../shared/organization-state.component';
import { DashboardComponent } from '../dashboard/dashboard.component';
import { PostureComponent } from '../dashboard/posture.component';

/** Landing page of an organization: its name, the user's roles and the dashboard. */
@Component({
  selector: 'pz-overview-page',
  imports: [RouterLink, NzButtonModule, CanDirective, OrganizationStateComponent, DashboardComponent, PostureComponent],
  template: `
    <pz-organization-state>
      @if (tenant.current(); as org) {
        <div class="mb-6 flex flex-wrap items-center gap-3">
          <div>
            <h1 class="m-0 text-2xl font-semibold">{{ org.name }}</h1>
            <p class="mt-1 mb-0 text-ink-muted">You are <span class="capitalize">{{ org.roles.join(', ') }}</span> here</p>
          </div>
          <span class="flex-1"></span>
          <a *pzCan="'asset.write'" nz-button nzType="primary" routerLink="/assets/new">Register an asset</a>
        </div>
        @if (org.permissions.includes('asset.read')) {
          <pz-posture />
          <pz-dashboard />
        }
      }
    </pz-organization-state>
  `,
})
export class OverviewPage {
  protected readonly tenant = inject(TenantService);
}
