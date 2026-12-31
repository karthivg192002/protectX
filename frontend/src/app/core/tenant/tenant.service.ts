import { HttpClient } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { API, CreateOrganizationRequest, OrganizationDetailsResponse, OrganizationResponse, Page } from '../api/types';
import { ApiProblem, toProblem } from '../api/problem';

const STORAGE_KEY = 'protectz.organization';

/**
 * The organization the user works in. Its ID is sent as X-Organization-Id, which the API treats as an untrusted
 * selector and checks against membership. Switching clears everything that belonged to the previous one.
 */
@Injectable({ providedIn: 'root' })
export class TenantService {
  private readonly http = inject(HttpClient);

  readonly organizations = signal<OrganizationResponse[] | null>(null);
  readonly currentId = signal<string | null>(null);
  readonly current = signal<OrganizationDetailsResponse | null>(null);
  /** Why the current organization cannot be used, such as mfa_required for an Owner without MFA. */
  readonly problem = signal<ApiProblem | null>(null);
  /** Changes on every switch. Screens that cache data per organization watch it and drop their data. */
  readonly generation = signal(0);

  readonly permissions = computed(() => new Set(this.current()?.permissions ?? []));

  can(permission: string): boolean {
    return this.permissions().has(permission);
  }

  /** Loads the user's organizations and selects the last one used, or the first. */
  async load(): Promise<void> {
    // 100 is the API's largest page. More organizations per user are not expected in Phase 1.
    const page = await firstValueFrom(this.http.get<Page<OrganizationResponse>>(`${API}/organizations`, { params: { limit: 100 } }));
    this.organizations.set(page.items);
    const stored = localStorage.getItem(STORAGE_KEY);
    const next = page.items.find((o) => o.id === stored) ?? page.items[0];
    if (next) await this.select(next.id);
    else this.forget();
  }

  async select(id: string): Promise<void> {
    if (id !== this.currentId()) {
      this.currentId.set(id);
      this.current.set(null);
      this.generation.update((g) => g + 1);
      localStorage.setItem(STORAGE_KEY, id);
    }
    this.problem.set(null);
    try {
      this.current.set(await firstValueFrom(this.http.get<OrganizationDetailsResponse>(`${API}/organizations/${id}`)));
    } catch (error) {
      this.problem.set(toProblem(error));
    }
  }

  async create(request: CreateOrganizationRequest): Promise<OrganizationResponse> {
    const created = await firstValueFrom(this.http.post<OrganizationResponse>(`${API}/organizations`, request));
    this.organizations.update((list) => [created, ...(list ?? [])]);
    await this.select(created.id);
    return created;
  }

  /** On sign-out; the stored choice stays, as it is only an ID. */
  reset(): void {
    this.forget();
    this.organizations.set(null);
  }

  private forget(): void {
    this.currentId.set(null);
    this.current.set(null);
    this.problem.set(null);
    this.generation.update((g) => g + 1);
  }
}
