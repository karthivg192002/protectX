import { HttpClient } from '@angular/common/http';
import { Component, inject, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiProblem, toProblem } from '../../core/api/problem';
import { API, AssetResponse, RegisterAssetRequest } from '../../core/api/types';
import { OrganizationStateComponent } from '../../shared/organization-state.component';
import { ProblemAlertComponent } from '../../shared/problem-alert.component';
import { AssetFormComponent, AssetFormValue } from './asset-form.component';

@Component({
  selector: 'pz-new-asset-page',
  imports: [RouterLink, AssetFormComponent, OrganizationStateComponent, ProblemAlertComponent],
  template: `
    <pz-organization-state>
      <p class="mb-2 text-sm"><a class="pz-link" routerLink="/assets">Assets</a></p>
      <h1 class="mb-6 text-2xl font-semibold">Register an asset</h1>
      <pz-problem-alert class="mb-4 block max-w-2xl" [problem]="problem()" />
      <pz-asset-form [busy]="busy()" (saved)="register($event)" (cancelled)="back()" />
    </pz-organization-state>
  `,
})
export class NewAssetPage {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  protected readonly busy = signal(false);
  protected readonly problem = signal<ApiProblem | null>(null);

  protected async register(value: AssetFormValue): Promise<void> {
    this.busy.set(true);
    this.problem.set(null);
    try {
      const body: RegisterAssetRequest = { ...value };
      const created = await firstValueFrom(this.http.post<AssetResponse>(`${API}/assets`, body));
      await this.router.navigate(['/assets', created.id]);
    } catch (error) {
      this.problem.set(toProblem(error));
    } finally {
      this.busy.set(false);
    }
  }

  protected back(): void {
    void this.router.navigateByUrl('/assets');
  }
}
