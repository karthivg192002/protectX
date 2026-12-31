import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { provideNzI18n, en_US } from 'ng-zorro-antd/i18n';
import { AssetResponse, CurrentUser, DashboardSummaryResponse, OrganizationDetailsResponse, Page, PlatformUserResponse } from '../core/api/types';
import { AuthService } from '../core/auth/auth.service';
import { TenantService } from '../core/tenant/tenant.service';
import { CursorList } from '../shared/cursor-list';
import { describeChanges } from '../shared/labels';
import { AssetPage } from './assets/asset.page';
import { dayStart } from './audit/audit-log.page';
import { DashboardComponent } from './dashboard/dashboard.component';
import { MembersPage } from './members/members.page';
import { UnlockPage } from './auth/unlock.page';
import { PlatformUsersPage, actionsFor } from './platform/platform-users.page';

const ORG: OrganizationDetailsResponse = {
  id: 'org-1', name: 'Acme', slug: 'acme', kind: 'organization', settings: {}, createdAt: '', roles: ['owner'],
  permissions: ['org.read', 'member.read', 'member.manage', 'asset.read', 'asset.write', 'audit.read'],
};

function setUp() {
  TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting(), provideNzI18n(en_US)] });
  const tenant = TestBed.inject(TenantService);
  tenant.organizations.set([{ id: ORG.id, name: ORG.name, slug: ORG.slug, kind: ORG.kind, createdAt: '' }]);
  tenant.currentId.set(ORG.id);
  tenant.current.set(ORG);
  return { tenant, backend: TestBed.inject(HttpTestingController) };
}

const settle = () => new Promise((resolve) => setTimeout(resolve));

describe('CursorList', () => {
  it('appends pages and drops the answer to a request made before a reload', async () => {
    const answers: ((page: Page<number>) => void)[] = [];
    const list = new CursorList<number>(() => new Promise((resolve) => answers.push(resolve)));
    const first = list.reload();
    const second = list.reload();
    answers[1]({ items: [1, 2], nextCursor: 'c' });
    answers[0]({ items: [9], nextCursor: null });
    await Promise.all([first, second]);
    expect(list.items()).toEqual([1, 2]);
    const more = list.more();
    answers[2]({ items: [3], nextCursor: null });
    await more;
    expect(list.items()).toEqual([1, 2, 3]);
    expect(list.next()).toBeNull();
  });
});

describe('labels', () => {
  it('describes asset changes in words', () => {
    expect(describeChanges({ criticality: { from: 5, to: 4 }, classification: { from: 'restricted', to: null }, tags: { from: ['a'], to: [] } })).toEqual([
      { field: 'Criticality', from: '5 · Very high', to: '4 · High' },
      { field: 'Classification', from: 'Restricted', to: 'Not classified' },
      { field: 'Tags', from: 'a', to: 'none' },
    ]);
  });

  it('sends audit dates as the start of a local day with time zone', () => {
    expect(dayStart('2026-12-25')).toBe(new Date(2026, 11, 25).toISOString());
    expect(dayStart('2026-12-31', 1)).toBe(new Date(2027, 0, 1).toISOString());
  });
});

describe('DashboardComponent', () => {
  const zeros = (values: string[]) => values.map((value) => ({ value, count: 0 }));
  const summary = (overrides: Partial<DashboardSummaryResponse>): DashboardSummaryResponse => ({
    generatedAt: '2026-12-28T10:00:00Z', active: 0, archived: 0, byType: zeros(['domain', 'server', 'api']),
    byCriticality: [1, 2, 3, 4, 5].map((criticality) => ({ criticality, count: 0 })), byClassification: zeros(['public', 'internal']).concat([{ value: null as unknown as string, count: 0 }]),
    topTags: [], recentChanges: [], ...overrides,
  });

  it('shows an empty state for an organization without assets', async () => {
    const { backend } = setUp();
    const fixture = TestBed.createComponent(DashboardComponent);
    await fixture.whenStable();
    backend.expectOne('/api/v1/dashboard/summary').flush(summary({}));
    await settle();
    await fixture.whenStable();
    expect((fixture.nativeElement as HTMLElement).textContent).toContain('No assets yet');
  });

  it('shows the figures it was given, types with assets only, largest first', async () => {
    const { backend } = setUp();
    const fixture = TestBed.createComponent(DashboardComponent);
    await fixture.whenStable();
    backend.expectOne('/api/v1/dashboard/summary').flush(summary({
      active: 7, archived: 2,
      byType: [{ value: 'domain', count: 2 }, { value: 'server', count: 5 }, { value: 'api', count: 0 }],
      byCriticality: [1, 2, 3, 4, 5].map((criticality) => ({ criticality, count: criticality === 5 ? 3 : 1 })),
      topTags: [{ name: 'prod', assets: 4 }],
    }));
    await settle();
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;
    const tiles = Array.from(element.querySelectorAll('[aria-label="Key figures"] li')).map((li) =>
      Array.from(li.querySelectorAll('span')).map((span) => span.textContent?.trim()).join(' '),
    );
    expect(tiles).toEqual(['Active assets 7', 'Very high criticality 3', 'Archived assets 2']);
    const types = Array.from(element.querySelectorAll('section[aria-labelledby="by-type"] li')).map((li) => li.textContent?.replace(/\s+/g, ' ').trim());
    expect(types).toEqual(['Server:5 assets', 'Domain:2 assets']);
    expect(element.querySelector('section[aria-labelledby="top-tags"] a')?.getAttribute('href')).toBe('/assets?status=active&tag=prod');
  });
});

describe('AssetPage', () => {
  const asset: AssetResponse = {
    id: 'a-1', type: 'domain', name: 'Shop', identifier: 'shop.example', criticality: 3, classification: null, status: 'active', tags: [],
    version: 2, createdAt: '', updatedAt: '', archivedAt: null,
  };

  it('sends the ETag it read, and after a conflict shows the latest version', async () => {
    const { backend } = setUp();
    const fixture = TestBed.createComponent(AssetPage);
    fixture.componentRef.setInput('id', 'a-1');
    await fixture.whenStable();
    backend.expectOne('/api/v1/assets/a-1').flush(asset, { headers: { ETag: '"2"' } });
    await settle();
    backend.expectOne((r) => r.url === '/api/v1/assets/a-1/history').flush({ items: [], nextCursor: null });

    const page = fixture.componentInstance as unknown as { save(v: object): Promise<void>; problem(): { message: string } | null };
    const saving = page.save({ name: 'Shop 2', criticality: 3, classification: null, tags: [], type: 'domain', identifier: 'shop.example' });
    const patch = backend.expectOne((r) => r.method === 'PATCH');
    expect(patch.request.headers.get('If-Match')).toBe('"2"');
    patch.flush({ code: 'precondition_failed', detail: 'changed' }, { status: 412, statusText: 'Precondition Failed' });
    await settle();
    backend.expectOne('/api/v1/assets/a-1').flush({ ...asset, name: 'Shop by Bob', version: 3 }, { headers: { ETag: '"3"' } });
    await saving;
    expect(page.problem()?.message).toContain('Someone else changed this asset');
    await fixture.whenStable();
    expect((fixture.nativeElement as HTMLElement).querySelector('h1')?.textContent).toContain('Shop by Bob');
  });
});

describe('MembersPage', () => {
  it('repeats an invitation with the same Idempotency-Key after a lost answer', async () => {
    const { backend } = setUp();
    const fixture = TestBed.createComponent(MembersPage);
    await fixture.whenStable();
    backend.expectOne((r) => r.url === '/api/v1/members').flush({ items: [], nextCursor: null });
    backend.expectOne('/api/v1/roles').flush({ items: [{ id: 'r-viewer', key: 'viewer', name: 'Viewer', permissions: [] }] });
    backend.expectOne((r) => r.url === '/api/v1/organizations/org-1/invitations').flush({ items: [], nextCursor: null });
    await settle();

    const page = fixture.componentInstance as unknown as { inviteForm: { setValue(v: object): void }; invite(): Promise<void> };
    page.inviteForm.setValue({ email: 'new@example.com', roleId: 'r-viewer' });
    const first = page.invite();
    const lost = backend.expectOne((r) => r.method === 'POST');
    expect(lost.request.body).toEqual({ email: 'new@example.com', roleId: 'r-viewer' });
    lost.error(new ProgressEvent('error'));
    await first;
    const second = page.invite();
    const retry = backend.expectOne((r) => r.method === 'POST');
    expect(retry.request.headers.get('Idempotency-Key')).toBe(lost.request.headers.get('Idempotency-Key'));
    retry.flush({}, { status: 201, statusText: 'Created' });
    await settle();
    backend.expectOne((r) => r.url === '/api/v1/organizations/org-1/invitations').flush({ items: [], nextCursor: null });
    await second;
    page.inviteForm.setValue({ email: 'other@example.com', roleId: 'r-viewer' });
    void page.invite();
    expect(backend.expectOne((r) => r.method === 'POST').request.headers.get('Idempotency-Key')).not.toBe(retry.request.headers.get('Idempotency-Key'));
  });
});

describe('UnlockPage', () => {
  it('takes the token from the link, sends it only after a click and confirms', async () => {
    history.replaceState(null, '', '/unlock#token=abc123');
    const { backend } = setUp();
    const fixture = TestBed.createComponent(UnlockPage);
    fixture.detectChanges();
    expect(location.hash).toBe('');
    backend.expectNone('/api/v1/auth/unlock');
    (fixture.nativeElement as HTMLElement).querySelector<HTMLButtonElement>('button')!.click();
    const request = backend.expectOne('/api/v1/auth/unlock');
    expect(request.request.body).toEqual({ token: 'abc123' });
    request.flush(null, { status: 204, statusText: 'No Content' });
    await settle();
    fixture.detectChanges();
    expect((fixture.nativeElement as HTMLElement).textContent).toContain('Sign-in is open again');
  });
});

describe('Platform', () => {
  const user = (over: Partial<PlatformUserResponse> = {}): PlatformUserResponse => ({
    id: 'u-1', email: 'una@test.example', displayName: 'Una', status: 'active', createdAt: '', emailVerifiedAt: '', mfaEnabled: true,
    lockedUntil: null, lockedAddresses: 0, lastSignInAt: null, platformOperator: false, ...over,
  });
  const operator = (over: Partial<CurrentUser> = {}): CurrentUser => ({
    id: 'op-1', email: 'op@test.example', displayName: 'Op', mfaEnabled: true, mfaVerified: true, platformOperator: true, ...over,
  });

  it('offers only actions that make sense', () => {
    expect(actionsFor(user(), 'op-1')).toEqual(['end-sessions', 'reset-mfa', 'disable']);
    expect(actionsFor(user({ mfaEnabled: false }), 'op-1')).toEqual(['end-sessions', 'disable']);
    expect(actionsFor(user({ lockedAddresses: 2 }), 'op-1')).toEqual(['unlock', 'end-sessions', 'reset-mfa', 'disable']);
    expect(actionsFor(user({ status: 'disabled' }), 'op-1')).toEqual(['enable']);
    expect(actionsFor(user({ platformOperator: true }), 'op-1')).toEqual(['end-sessions']);
    expect(actionsFor(user({ id: 'op-1' }), 'op-1')).toEqual([]);
  });

  it('shows platform pages only to an operator whose session passed MFA', async () => {
    const { backend } = setUp();
    const auth = TestBed.inject(AuthService);
    for (const [me, text] of [
      [operator({ platformOperator: false }), 'Platform operators only'],
      [operator({ mfaVerified: false }), 'need two-step sign-in'],
    ] as const) {
      auth.user.set(me);
      const fixture = TestBed.createComponent(PlatformUsersPage);
      fixture.detectChanges();
      expect((fixture.nativeElement as HTMLElement).textContent).toContain(text);
      backend.match(() => true).forEach((r) => r.flush({ items: [], nextCursor: null }));
    }
  });

  it('asks for a reason and sends it with the action', async () => {
    const { backend } = setUp();
    TestBed.inject(AuthService).user.set(operator());
    const fixture = TestBed.createComponent(PlatformUsersPage);
    fixture.detectChanges();
    backend.expectOne((r) => r.url === '/api/v1/platform/users').flush({ items: [user()], nextCursor: null });
    await settle();
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    element.querySelector<HTMLButtonElement>('button[aria-label="Disable: una@test.example"]')!.click();
    fixture.detectChanges();
    const submit = element.querySelector<HTMLButtonElement>('section button[type="submit"]')!;
    expect(submit.disabled).toBe(true);
    await fixture.whenStable();
    const reason = element.querySelector<HTMLInputElement>('#action-reason')!;
    reason.value = 'Abuse report 7';
    reason.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    const ready = element.querySelector<HTMLButtonElement>('section button[type="submit"]')!;
    expect(ready.disabled).toBe(false);
    ready.click();
    const request = backend.expectOne('/api/v1/platform/users/u-1/disable');
    expect(request.request.body).toEqual({ reason: 'Abuse report 7' });
    request.flush(null, { status: 204, statusText: 'No Content' });
    await settle();
    backend.expectOne((r) => r.url === '/api/v1/platform/users').flush({ items: [user({ status: 'disabled' })], nextCursor: null });
    await settle();
    fixture.detectChanges();
    expect(element.textContent).toContain('The account is disabled.');
  });
});
