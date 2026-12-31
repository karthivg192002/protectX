import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { NzAlertModule } from 'ng-zorro-antd/alert';
import { NzButtonModule } from 'ng-zorro-antd/button';
import { NzDropdownModule } from 'ng-zorro-antd/dropdown';
import { NzMenuModule } from 'ng-zorro-antd/menu';
import { NzSelectModule } from 'ng-zorro-antd/select';
import { filter } from 'rxjs';
import { AuthService } from '../core/auth/auth.service';
import { NAVIGATION, NavItem, PLATFORM_NAVIGATION } from '../core/navigation';
import { UnreadService } from '../core/unread.service';
import { TenantService } from '../core/tenant/tenant.service';
import { BrandComponent, IconComponent } from '../shared/icon.component';

/** The signed-in application: header with organization switcher and user menu, side navigation, content. */
@Component({
  selector: 'pz-shell-layout',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, FormsModule, NzSelectModule, NzDropdownModule, NzMenuModule, NzButtonModule, NzAlertModule, BrandComponent, IconComponent],
  template: `
    <a class="pz-skip-link" href="#main">Skip to content</a>
    <div class="flex min-h-full">
      <nav id="side-navigation" aria-label="Main" class="pz-rail fixed inset-y-0 left-0 z-40 w-64 shrink-0 overflow-y-auto px-3 py-5 lg:sticky lg:top-0 lg:block lg:h-dvh" [class.hidden]="!menuOpen()">
        <pz-brand class="mb-6 px-3" />
        @for (group of groups(); track group.name) {
          @if (group.name) {
            <p [id]="'nav-' + $index" class="mt-6 mb-1.5 px-3 text-xs font-medium text-(--pz-rail-muted)">{{ group.name }}</p>
          }
          <ul class="m-0 list-none space-y-0.5 p-0" [attr.aria-labelledby]="group.name ? 'nav-' + $index : null">
            @for (item of group.items; track item.path) {
              <li>
                <a class="pz-rail-link" [routerLink]="item.path" routerLinkActive="pz-current" ariaCurrentWhenActive="page" [routerLinkActiveOptions]="{ exact: item.path === '/' }">
                  <pz-icon [name]="item.icon" />{{ item.label }}
                </a>
              </li>
            }
          </ul>
        }
      </nav>

      <div class="flex min-w-0 flex-1 flex-col">
        <header class="sticky top-0 z-30 flex min-h-16 items-center gap-3 border-b border-line bg-surface px-4 py-2 lg:px-8">
          <button
            nz-button
            nzType="text"
            type="button"
            class="h-10! px-2! lg:hidden"
            aria-controls="side-navigation"
            [attr.aria-expanded]="menuOpen()"
            (click)="menuOpen.set(!menuOpen())"
          >
            <span class="flex items-center gap-2"><pz-icon name="menu" /><span class="max-sm:sr-only">Menu</span></span>
          </button>

          @if (tenant.organizations()?.length) {
            <label for="organization-switcher" class="sr-only">Organization</label>
            <nz-select
              nzId="organization-switcher"
              class="w-64 min-w-0 max-sm:max-w-[32vw]"
              [ngModel]="tenant.currentId()"
              (ngModelChange)="switchTo($event)"
              nzShowSearch
              [nzDropdownMatchSelectWidth]="false"
            >
              @for (org of tenant.organizations(); track org.id) {
                <nz-option [nzValue]="org.id" [nzLabel]="org.name" />
              }
            </nz-select>
          }
          <a routerLink="/organizations/new" class="pz-link text-sm max-sm:hidden!">New organization</a>

          <span class="flex-1"></span>
          @if (unread.count() > 0) {
            <a routerLink="/notifications" class="inline-flex min-h-8 items-center gap-1 rounded-full bg-primary-soft px-3 whitespace-nowrap text-sm font-medium text-primary no-underline hover:underline">
              <pz-icon name="alerts" />{{ unread.count() }}<span class="max-sm:sr-only">&ngsp;new {{ unread.count() === 1 ? 'alert' : 'alerts' }}</span>
            </a>
          }
          @if (auth.user(); as user) {
            <button nz-button nzType="text" type="button" class="h-10! px-2!" nz-dropdown [nzDropdownMenu]="userMenu" nzTrigger="click" aria-haspopup="menu">
              <span class="flex items-center gap-2">
                <span class="grid size-8 place-items-center rounded-full bg-(--pz-rail) text-xs font-semibold text-white" aria-hidden="true">{{ initials(user.displayName) }}</span>
                <span class="max-sm:sr-only">{{ user.displayName }}</span>
              </span>
            </button>
            <nz-dropdown-menu #userMenu="nzDropdownMenu">
              <ul nz-menu>
                <li nz-menu-item class="cursor-default text-ink-muted">{{ user.email }}</li>
                <li nz-menu-item><a routerLink="/account/security">Account security</a></li>
                <li nz-menu-item (click)="signOut()">Sign out</li>
              </ul>
            </nz-dropdown-menu>
          }
        </header>

        @if (auth.user()?.mfaEnabled === false) {
          <nz-alert
            nzBanner
            nzType="warning"
            nzMessage="Set up two-step sign-in. Owners, Admins and Analysts cannot work without it."
            [nzAction]="setUp"
          />
          <ng-template #setUp><a routerLink="/account/security" class="pz-link">Set up now</a></ng-template>
        }

        <main id="main" tabindex="-1" class="mx-auto w-full max-w-7xl flex-1 px-4 py-6 outline-none lg:px-8 lg:py-8">
          <router-outlet />
        </main>
      </div>
    </div>
  `,
})
export class ShellLayoutComponent {
  protected readonly auth = inject(AuthService);
  protected readonly tenant = inject(TenantService);
  protected readonly unread = inject(UnreadService);
  protected readonly menuOpen = signal(false);
  /** What the user may open, under its headings. */
  protected readonly groups = computed(() => {
    const allowed = this.tenant.permissions();
    const items = NAVIGATION.filter((item) => !item.permission || allowed.has(item.permission));
    if (this.auth.user()?.platformOperator) items.push(...PLATFORM_NAVIGATION.map((item) => ({ ...item, group: 'Platform' })));
    const groups: { name: string; items: NavItem[] }[] = [];
    for (const item of items) {
      const name = item.group ?? '';
      if (groups.at(-1)?.name !== name) groups.push({ name, items: [] });
      groups.at(-1)!.items.push(item);
    }
    return groups;
  });

  constructor() {
    // On small screens the menu closes after a choice.
    inject(Router).events.pipe(filter((e) => e instanceof NavigationEnd)).subscribe(() => this.menuOpen.set(false));
  }

  protected switchTo(id: string): void {
    void this.tenant.select(id);
  }

  protected initials(name: string): string {
    const words = name.trim().split(/\s+/);
    return ((words[0]?.[0] ?? '') + (words.length > 1 ? (words.at(-1)?.[0] ?? '') : '')).toUpperCase();
  }

  protected signOut(): void {
    void this.auth.logout();
  }
}
