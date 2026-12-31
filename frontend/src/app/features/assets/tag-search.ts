import { HttpClient } from '@angular/common/http';
import { inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { API, ListResponse, TagUsage } from '../../core/api/types';

/** Tags of the organization for a select, searched on the server as the user types. */
export class TagSearch {
  private readonly http = inject(HttpClient);
  private run = 0;
  readonly options = signal<TagUsage[]>([]);
  readonly loading = signal(false);

  async search(text: string): Promise<void> {
    const run = ++this.run;
    this.loading.set(true);
    try {
      const params: Record<string, string | number> = { limit: 50 };
      if (text.trim()) params['search'] = text.trim().slice(0, 50);
      const result = await firstValueFrom(this.http.get<ListResponse<TagUsage>>(`${API}/assets/tags`, { params }));
      if (run === this.run) this.options.set(result.items);
    } catch {
      // Suggestions only; typing a tag still works without them.
      if (run === this.run) this.options.set([]);
    } finally {
      if (run === this.run) this.loading.set(false);
    }
  }
}
