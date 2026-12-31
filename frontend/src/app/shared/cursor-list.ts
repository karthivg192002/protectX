import { signal } from '@angular/core';
import { ApiProblem, toProblem } from '../core/api/problem';
import { Page } from '../core/api/types';

/**
 * A list read page by page with the API's cursor ("Load more"). A reload discards answers to earlier requests, so a
 * slow answer for the previous organization or filter never shows up in the new list.
 */
export class CursorList<T> {
  readonly items = signal<T[]>([]);
  readonly next = signal<string | null>(null);
  readonly loading = signal(false);
  /** True once the first page of the current reload has arrived. */
  readonly loaded = signal(false);
  readonly problem = signal<ApiProblem | null>(null);
  private run = 0;

  constructor(private readonly fetch: (cursor: string | null) => Promise<Page<T>>) {}

  reload(): Promise<void> {
    const run = ++this.run;
    this.items.set([]);
    this.next.set(null);
    this.loaded.set(false);
    return this.load(run, null);
  }

  more(): Promise<void> {
    const cursor = this.next();
    return cursor && !this.loading() ? this.load(this.run, cursor) : Promise.resolve();
  }

  private async load(run: number, cursor: string | null): Promise<void> {
    this.loading.set(true);
    this.problem.set(null);
    try {
      const page = await this.fetch(cursor);
      if (run !== this.run) return;
      this.items.update((items) => (cursor ? [...items, ...page.items] : page.items));
      this.next.set(page.nextCursor);
      this.loaded.set(true);
    } catch (error) {
      if (run === this.run) this.problem.set(toProblem(error));
    } finally {
      if (run === this.run) this.loading.set(false);
    }
  }
}
