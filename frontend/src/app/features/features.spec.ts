import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Router, provideRouter } from '@angular/router';
import { provideNzI18n, en_US } from 'ng-zorro-antd/i18n';
import { TenantService } from '../core/tenant/tenant.service';
import { CanDirective } from '../shared/can.directive';
import { LoginPage } from './auth/login.page';

@Component({
  imports: [CanDirective],
  template: `<button *pzCan="'member.manage'">Invite</button><span *pzCan="'asset.read'">Assets</span>`,
})
class CanHost {}

describe('pzCan', () => {
  it('shows content only with the permission, and follows changes', async () => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    const tenant = TestBed.inject(TenantService);
    const fixture = TestBed.createComponent(CanHost);
    const text = () => (fixture.nativeElement as HTMLElement).textContent?.trim();
    await fixture.whenStable();
    expect(text()).toBe('');
    tenant.current.set({ id: 'a', name: 'A', slug: 'a', kind: 'organization', settings: {}, createdAt: '', roles: ['viewer'], permissions: ['asset.read'] });
    await fixture.whenStable();
    expect(text()).toBe('Assets');
    tenant.current.set(null);
    await fixture.whenStable();
    expect(text()).toBe('');
  });
});

describe('LoginPage', () => {
  function render() {
    TestBed.configureTestingModule({
      imports: [LoginPage],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting(), provideNzI18n(en_US)],
    });
    const fixture = TestBed.createComponent(LoginPage);
    const element = fixture.nativeElement as HTMLElement;
    const type = (id: string, value: string) => {
      const input = element.querySelector<HTMLInputElement>(`#${id}`)!;
      input.value = value;
      input.dispatchEvent(new Event('input'));
    };
    const submit = () => element.querySelector('form')!.dispatchEvent(new Event('submit'));
    return { fixture, element, type, submit, backend: TestBed.inject(HttpTestingController) };
  }

  it('labels every field', async () => {
    const { fixture, element } = render();
    await fixture.whenStable();
    for (const input of Array.from(element.querySelectorAll('input'))) {
      expect(element.querySelector(`label[for="${input.id}"]`), input.id).not.toBeNull();
    }
  });

  it('does not send an empty form', async () => {
    const { fixture, submit, backend } = render();
    await fixture.whenStable();
    submit();
    backend.expectNone('/api/v1/auth/login');
  });

  it('asks for the second step, then signs in and goes to the return address', async () => {
    const { fixture, element, type, submit, backend } = render();
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
    fixture.componentRef.setInput('returnUrl', '/account/security');
    await fixture.whenStable();
    type('email', ' ann@example.test ');
    type('password', 'correct horse battery');
    submit();
    const login = backend.expectOne('/api/v1/auth/login');
    expect(login.request.body).toEqual({ email: 'ann@example.test', password: 'correct horse battery' });
    login.flush({ mfaRequired: true, challengeId: 'c1' });
    await vi.waitFor(() => {
      fixture.detectChanges();
      expect(element.querySelector('#code')).not.toBeNull();
    });
    expect(element.querySelector('h1')?.textContent).toContain('Two-step sign-in');

    type('code', '123456');
    submit();
    const verify = backend.expectOne('/api/v1/auth/mfa/verify');
    expect(verify.request.body).toEqual({ challengeId: 'c1', code: '123456' });
    verify.flush({ accessToken: 't', tokenType: 'Bearer', expiresIn: 600 });
    await vi.waitFor(() => backend.expectOne('/api/v1/auth/me').flush({ id: 'u', email: 'ann@example.test', displayName: 'Ann', mfaEnabled: true, mfaVerified: true }));
    await vi.waitFor(() => expect(navigate).toHaveBeenCalledWith('/account/security'));
  });

  it('never follows a return address to another site', async () => {
    const { fixture, type, submit, backend } = render();
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
    fixture.componentRef.setInput('returnUrl', '//evil.example');
    await fixture.whenStable();
    type('email', 'ann@example.test');
    type('password', 'pw');
    submit();
    backend.expectOne('/api/v1/auth/login').flush({ accessToken: 't', tokenType: 'Bearer', expiresIn: 600 });
    await vi.waitFor(() => backend.expectOne('/api/v1/auth/me').flush({ id: 'u', email: 'a', displayName: 'A', mfaEnabled: false, mfaVerified: false }));
    await vi.waitFor(() => expect(navigate).toHaveBeenCalledWith('/'));
  });

  it('shows the API message and reference on failure', async () => {
    const { fixture, element, type, submit, backend } = render();
    await fixture.whenStable();
    type('email', 'ann@example.test');
    type('password', 'wrong');
    submit();
    backend
      .expectOne('/api/v1/auth/login')
      .flush({ code: 'invalid_credentials', detail: 'The email or password is wrong.', correlationId: 'ref-9' }, { status: 401, statusText: 'Unauthorized' });
    await vi.waitFor(() => {
      fixture.detectChanges();
      expect(element.querySelector('[role="alert"]')?.textContent).toContain('The email or password is wrong.');
    });
    expect(element.textContent).toContain('ref-9');
  });
});
