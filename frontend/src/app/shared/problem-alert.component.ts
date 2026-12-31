import { Component, input, output } from '@angular/core';
import { NzAlertModule } from 'ng-zorro-antd/alert';
import { NzButtonModule } from 'ng-zorro-antd/button';
import { ApiProblem } from '../core/api/problem';

/** Error state: a plain message, the reference for support and, where it helps, a retry. */
@Component({
  selector: 'pz-problem-alert',
  imports: [NzAlertModule, NzButtonModule],
  template: `
    @if (problem(); as p) {
      <nz-alert nzType="error" nzShowIcon [nzMessage]="p.message" [nzDescription]="details" role="alert" />
      <ng-template #details>
        @if (fields(p).length) {
          <ul class="my-1 pl-4">
            @for (f of fields(p); track f) {
              <li>{{ f }}</li>
            }
          </ul>
        }
        @if (p.correlationId) {
          <span class="text-xs">Reference: <code class="font-mono select-all">{{ p.correlationId }}</code></span>
        }
        @if (retryable()) {
          <div class="mt-2"><button nz-button nzSize="small" type="button" (click)="retry.emit()">Try again</button></div>
        }
      </ng-template>
    }
  `,
})
export class ProblemAlertComponent {
  readonly problem = input<ApiProblem | null>(null);
  readonly retryable = input(false);
  readonly retry = output<void>();

  protected fields(problem: ApiProblem): string[] {
    return Object.values(problem.fieldErrors).flat();
  }
}
