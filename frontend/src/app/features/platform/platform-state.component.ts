import { Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { NzAlertModule } from 'ng-zorro-antd/alert';
import { NzResultModule } from 'ng-zorro-antd/result';
import { AuthService } from '../../core/auth/auth.service';

/**
 * Wraps the platform pages (CL-21): shows them only to an operator whose session passed two-step sign-in. The API checks
 * the same on every request; this only explains why a page is empty.
 */
@Component({
  selector: 'pz-platform-state',
  imports: [RouterLink, NzAlertModule, NzResultModule],
  template: `
    @if (auth.user(); as user) {
      @if (!user.platformOperator) {
        <nz-result nzStatus="403" nzTitle="Platform operators only" nzSubTitle="This page is for the team that runs protectZ.">
          <div nz-result-extra><a routerLink="/" class="pz-link">Go to the overview</a></div>
        </nz-result>
      } @else if (!user.mfaVerified) {
        <nz-alert
          nzType="warning"
          nzShowIcon
          nzMessage="Platform pages need two-step sign-in"
          [nzDescription]="mfaHelp"
        />
        <ng-template #mfaHelp>
          @if (user.mfaEnabled) {
            Sign out and sign in again with your authenticator code.
          } @else {
            <a routerLink="/account/security" class="pz-link">Set up two-step sign-in</a>, then sign out and sign in again.
          }
        </ng-template>
      } @else {
        <ng-content />
      }
    }
  `,
})
export class PlatformStateComponent {
  protected readonly auth = inject(AuthService);
}
