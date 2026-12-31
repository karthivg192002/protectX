import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { AuthService } from './auth/auth.service';
import { takeFragmentToken } from './fragment-token';
import { safeReturnUrl } from './guards';
import { authInterceptor, tenantInterceptor } from './interceptors';
import { TenantService } from './tenant/tenant.service';

const user = { id: 'u1', email: 'ann@example.test', displayName: 'Ann', mfaEnabled: true, mfaVerified: true };
const tokens = (n: number) => ({ accessToken: `token-${n}`, tokenType: 'Bearer', expiresIn: 600 });

function setUp() {
  TestBed.configureTestingModule({
    providers: [provideRouter([]), provideHttpClient(withInterceptors([tenantInterceptor, authInterceptor])), provideHttpClientTesting()],
  });
  return {
    http: TestBed.inject(HttpClient),
    backend: TestBed.inject(HttpTestingController),
    auth: TestBed.inject(AuthService),
    tenant: TestBed.inject(TenantService),
  };
}

/** Answers a refresh, then the /auth/me that follows it. */
async function answerRefresh(backend: HttpTestingController, n: number): Promise<void> {
  const refresh = backend.expectOne('/api/v1/auth/refresh');
  expect(refresh.request.headers.get('X-CSRF-Protection')).toBe('1');
  expect(refresh.request.withCredentials).toBe(true);
  refresh.flush(tokens(n));
  await Promise.resolve();
  await vi.waitFor(() => backend.expectOne('/api/v1/auth/me').flush(user));
}

describe('AuthService and interceptors', () => {
  afterEach(() => TestBed.inject(HttpTestingController).verify());

  it('signs in without MFA, keeps the token in memory and loads the user', async () => {
    const { backend, auth } = setUp();
    const login = auth.login('ann@example.test', 'pw');
    const request = backend.expectOne('/api/v1/auth/login');
    expect(request.request.withCredentials).toBe(true);
    request.flush(tokens(1));
    await vi.waitFor(() => backend.expectOne('/api/v1/auth/me').flush(user));
    expect(await login).toBeNull();
    expect(auth.accessToken()).toBe('token-1');
    expect(auth.user()?.displayName).toBe('Ann');
  });

  it('returns the challenge when the account uses MFA, without signing in', async () => {
    const { backend, auth } = setUp();
    const login = auth.login('ann@example.test', 'pw');
    backend.expectOne('/api/v1/auth/login').flush({ mfaRequired: true, challengeId: 'c1' });
    expect(await login).toEqual({ challengeId: 'c1' });
    expect(auth.signedIn()).toBe(false);
  });

  it('runs one refresh for simultaneous callers', async () => {
    const { backend, auth } = setUp();
    const both = Promise.all([auth.refresh(), auth.refresh()]);
    await answerRefresh(backend, 1);
    expect(await both).toEqual([true, true]);
  });

  it('adds the token, and after a 401 refreshes once and repeats the request', async () => {
    const { http, backend, auth } = setUp();
    const restored = auth.refresh();
    await answerRefresh(backend, 1);
    await restored;

    const result = firstValueFrom(http.get('/api/v1/organizations'));
    const first = backend.expectOne('/api/v1/organizations');
    expect(first.request.headers.get('Authorization')).toBe('Bearer token-1');
    first.flush(null, { status: 401, statusText: 'Unauthorized' });
    await answerRefresh(backend, 2);
    const second = await vi.waitFor(() => backend.expectOne('/api/v1/organizations'));
    expect(second.request.headers.get('Authorization')).toBe('Bearer token-2');
    second.flush({ items: [], nextCursor: null });
    expect(await result).toEqual({ items: [], nextCursor: null });
  });

  it('sends the user to sign-in when the refresh fails', async () => {
    const { http, backend } = setUp();
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    const result = firstValueFrom(http.get('/api/v1/organizations'));
    backend.expectOne('/api/v1/organizations').flush(null, { status: 401, statusText: 'Unauthorized' });
    backend.expectOne('/api/v1/auth/refresh').flush({ code: 'invalid_refresh_token' }, { status: 401, statusText: 'Unauthorized' });
    await expect(result).rejects.toMatchObject({ status: 401 });
    expect(navigate).toHaveBeenCalledWith(['/login'], expect.objectContaining({ queryParams: expect.objectContaining({ ended: 1 }) }));
  });

  it('does not refresh for a failed sign-in', async () => {
    const { backend, auth } = setUp();
    const login = auth.login('ann@example.test', 'wrong');
    backend.expectOne('/api/v1/auth/login').flush({ code: 'invalid_credentials' }, { status: 401, statusText: 'Unauthorized' });
    await expect(login).rejects.toMatchObject({ status: 401 });
    backend.expectNone('/api/v1/auth/refresh');
  });

  it('adds the organization header only to tenant resources', async () => {
    const { http, backend, tenant } = setUp();
    tenant.currentId.set('org-1');
    for (const url of ['/api/v1/members', '/api/v1/assets/1', '/api/v1/roles', '/api/v1/audit-logs?limit=5']) {
      void firstValueFrom(http.get(url));
      expect(backend.expectOne(url).request.headers.get('X-Organization-Id')).toBe('org-1');
    }
    for (const url of ['/api/v1/organizations', '/api/v1/auth/me', '/api/v1/membership', 'https://elsewhere.example/members']) {
      void firstValueFrom(http.get(url));
      expect(backend.expectOne(url).request.headers.has('X-Organization-Id')).toBe(false);
    }
  });

  it('forgets the organizations on sign-out', async () => {
    const { backend, auth, tenant } = setUp();
    vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    tenant.organizations.set([{ id: 'org-1', name: 'Acme', slug: 'acme', kind: 'organization', createdAt: '' }]);
    tenant.currentId.set('org-1');
    const generation = tenant.generation();
    const out = auth.logout();
    backend.expectOne('/api/v1/auth/logout').flush(null);
    await out;
    expect(tenant.organizations()).toBeNull();
    expect(tenant.currentId()).toBeNull();
    expect(tenant.generation()).toBeGreaterThan(generation);
  });
});

describe('TenantService', () => {
  afterEach(() => TestBed.inject(HttpTestingController).verify());
  beforeEach(() => localStorage.clear());

  it('selects the organization used last and loads its permissions', async () => {
    const { backend, tenant } = setUp();
    localStorage.setItem('protectz.organization', 'b');
    const load = tenant.load();
    backend.expectOne((r) => r.url === '/api/v1/organizations').flush({
      items: [
        { id: 'a', name: 'A', slug: 'a', kind: 'organization', createdAt: '' },
        { id: 'b', name: 'B', slug: 'b', kind: 'personal', createdAt: '' },
      ],
      nextCursor: null,
    });
    await vi.waitFor(() =>
      backend.expectOne('/api/v1/organizations/b').flush({ id: 'b', name: 'B', slug: 'b', kind: 'personal', settings: {}, createdAt: '', roles: ['viewer'], permissions: ['asset.read'] }),
    );
    await load;
    expect(tenant.can('asset.read')).toBe(true);
    expect(tenant.can('member.manage')).toBe(false);
  });

  it('keeps the reason when the organization cannot be used', async () => {
    const { backend, tenant } = setUp();
    const select = tenant.select('a');
    backend.expectOne('/api/v1/organizations/a').flush({ code: 'mfa_required', detail: 'x' }, { status: 403, statusText: 'Forbidden' });
    await select;
    expect(tenant.problem()?.code).toBe('mfa_required');
    expect(tenant.permissions().size).toBe(0);
  });
});

describe('safeReturnUrl', () => {
  it('allows only paths of this application', () => {
    expect(safeReturnUrl('/account/security')).toBe('/account/security');
    for (const bad of ['https://evil.example', '//evil.example', '/\\evil.example', 'javascript:alert(1)', '', null, undefined]) {
      expect(safeReturnUrl(bad)).toBe('/');
    }
  });
});

describe('takeFragmentToken', () => {
  it('reads the token and removes it from the address', () => {
    history.replaceState(null, '', '/verify-email?x=1#token=abc');
    expect(takeFragmentToken()).toBe('abc');
    expect(window.location.hash).toBe('');
    expect(window.location.search).toBe('?x=1');
    expect(takeFragmentToken()).toBeNull();
  });
});
