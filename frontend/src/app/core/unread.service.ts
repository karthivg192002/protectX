import { HttpClient } from '@angular/common/http';
import { DestroyRef, Injectable, effect, inject, signal, untracked } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { API, UnreadCount } from './api/types';
import { TenantService } from './tenant/tenant.service';

/** How many alerts of the current organization the user has not read. Asked again every minute while the page is visible. */
@Injectable({ providedIn: 'root' })
export class UnreadService {
  private readonly http = inject(HttpClient);
  private readonly tenant = inject(TenantService);
  readonly count = signal(0);

  constructor() {
    effect(() => {
      const current = this.tenant.current();
      untracked(() => {
        this.count.set(0);
        if (current) void this.refresh();
      });
    });
    const timer = setInterval(() => {
      if (this.tenant.current() && document.visibilityState === 'visible') void this.refresh();
    }, 60_000);
    inject(DestroyRef).onDestroy(() => clearInterval(timer));
  }

  async refresh(): Promise<void> {
    const organization = this.tenant.currentId();
    try {
      const answer = await firstValueFrom(this.http.get<UnreadCount>(`${API}/notifications/unread-count`));
      if (organization === this.tenant.currentId()) this.count.set(Number(answer.unread));
    } catch {
      // Only a number in the header. The page of the alerts shows errors.
    }
  }

  /** One alert, or all with null. */
  async markRead(id: string | null): Promise<void> {
    const answer = await firstValueFrom(this.http.post<UnreadCount>(`${API}/notifications/read`, { id }));
    this.count.set(Number(answer.unread));
  }
}
