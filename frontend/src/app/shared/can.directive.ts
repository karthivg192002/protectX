import { Directive, TemplateRef, ViewContainerRef, effect, inject, input } from '@angular/core';
import { TenantService } from '../core/tenant/tenant.service';

/**
 * Shows its content only if the user has the permission in the current organization: `*pzCan="'member.manage'"`.
 * It only hides; the API checks every request anyway.
 */
@Directive({ selector: '[pzCan]' })
export class CanDirective {
  private readonly tenant = inject(TenantService);
  private readonly template = inject(TemplateRef<unknown>);
  private readonly container = inject(ViewContainerRef);
  private shown = false;

  readonly pzCan = input.required<string>();

  constructor() {
    effect(() => {
      const allowed = this.tenant.permissions().has(this.pzCan());
      if (allowed && !this.shown) this.container.createEmbeddedView(this.template);
      if (!allowed && this.shown) this.container.clear();
      this.shown = allowed;
    });
  }
}
