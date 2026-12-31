import { Component, inject, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router } from '@angular/router';
import { NzButtonModule } from 'ng-zorro-antd/button';
import { NzFormModule } from 'ng-zorro-antd/form';
import { NzInputModule } from 'ng-zorro-antd/input';
import { NzRadioModule } from 'ng-zorro-antd/radio';
import { ApiProblem, toProblem } from '../../core/api/problem';
import { TenantService } from '../../core/tenant/tenant.service';
import { valid } from '../../shared/forms';
import { ProblemAlertComponent } from '../../shared/problem-alert.component';

@Component({
  selector: 'pz-new-organization-page',
  imports: [ReactiveFormsModule, NzFormModule, NzInputModule, NzRadioModule, NzButtonModule, ProblemAlertComponent],
  template: `
    <h1 class="mb-2 text-2xl font-semibold">New organization</h1>
    <p class="mb-6 text-ink-muted">You become its Owner. Owners need two-step sign-in to work in it.</p>
    <pz-problem-alert class="mb-4 block max-w-lg" [problem]="problem()" />
    <form nz-form nzLayout="vertical" class="max-w-lg" [formGroup]="form" (ngSubmit)="submit()">
      <nz-form-item>
        <nz-form-label nzFor="name" nzRequired>Name</nz-form-label>
        <nz-form-control nzErrorTip="Enter a name (up to 200 characters).">
          <input nz-input id="name" formControlName="name" autocomplete="organization" />
        </nz-form-control>
      </nz-form-item>
      <nz-form-item>
        <fieldset class="m-0 border-0 p-0">
          <legend class="mb-2 text-sm">Kind</legend>
          <nz-radio-group formControlName="kind">
            <label nz-radio nzValue="organization">Organization, for a team</label>
            <label nz-radio nzValue="personal">Personal, for yourself</label>
          </nz-radio-group>
        </fieldset>
      </nz-form-item>
      <button nz-button nzType="primary" type="submit" [nzLoading]="busy()">Create</button>
    </form>
  `,
})
export class NewOrganizationPage {
  private readonly tenant = inject(TenantService);
  private readonly router = inject(Router);
  protected readonly form = inject(NonNullableFormBuilder).group({
    name: ['', [Validators.required, Validators.maxLength(200), Validators.pattern(/.*\S.*/)]],
    kind: ['organization' as 'organization' | 'personal', Validators.required],
  });
  protected readonly busy = signal(false);
  protected readonly problem = signal<ApiProblem | null>(null);

  protected async submit(): Promise<void> {
    if (!valid(this.form)) return;
    this.busy.set(true);
    this.problem.set(null);
    try {
      const { name, kind } = this.form.getRawValue();
      await this.tenant.create({ name: name.trim(), kind });
      await this.router.navigateByUrl('/');
    } catch (error) {
      this.problem.set(toProblem(error));
    } finally {
      this.busy.set(false);
    }
  }
}
