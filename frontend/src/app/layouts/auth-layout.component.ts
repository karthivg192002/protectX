import { Component } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { BrandComponent } from '../shared/icon.component';

/** Screens before sign-in: what protectZ does on the left, the form on the right. On small screens only the form. */
@Component({
  selector: 'pz-auth-layout',
  imports: [RouterOutlet, BrandComponent],
  template: `
    <a class="pz-skip-link" href="#main">Skip to content</a>
    <div class="grid min-h-dvh lg:grid-cols-[minmax(0,5fr)_minmax(0,6fr)]">
      <aside class="pz-rail hidden flex-col justify-between p-12 lg:flex xl:p-16" aria-label="About protectZ">
        <pz-brand />
        <div class="max-w-lg">
          <p class="mb-3 text-4xl leading-tight font-semibold tracking-tight text-balance text-white">Know what changed on your servers, and who approved it.</p>
          <p class="mb-10 text-base">Every file is compared with the state you approved. A change without an approval raises an alert.</p>
          <div class="overflow-hidden rounded-xl border border-(--pz-rail-line) bg-(--pz-rail-raised)/50 text-sm" aria-hidden="true">
            <div class="grid grid-cols-[1fr_auto] gap-4 border-b border-(--pz-rail-line) px-5 py-3 text-(--pz-rail-muted)"><span>Example: /var/www/html</span><span>Compared with the baseline</span></div>
            @for (row of rows; track row.path) {
              <div class="grid grid-cols-[1fr_auto] items-center gap-4 border-b border-(--pz-rail-line) px-5 py-3.5 last:border-0">
                <span class="font-mono text-white">{{ row.path }}</span>
                <span class="flex items-center gap-2 font-medium" [style.color]="row.ok ? '#6fdca6' : '#ff9a8f'">
                  <svg viewBox="0 0 16 16" width="14" height="14">
                    @if (row.ok) {
                      <path d="M2.5 8.5l3.500 3.500 7.500-8" fill="none" stroke="currentColor" stroke-width="2.200" stroke-linecap="round" stroke-linejoin="round" />
                    } @else {
                      <path d="M8 1.500l7 12.500H1z" fill="currentColor" />
                    }
                  </svg>
                  {{ row.text }}
                </span>
              </div>
            }
          </div>
        </div>
        <p class="m-0 text-sm text-(--pz-rail-muted)">File contents never leave your servers.</p>
      </aside>
      <div class="flex flex-col items-center justify-center px-4 py-10">
        <p class="pz-rail mb-6 rounded-pz px-4 py-3 lg:hidden"><pz-brand /></p>
        <main id="main" tabindex="-1" class="pz-auth w-full max-w-md rounded-xl border border-line bg-surface p-8 outline-none sm:p-10">
          <router-outlet />
        </main>
      </div>
    </div>
  `,
})
export class AuthLayoutComponent {
  protected readonly rows = [
    { path: 'index.php', ok: true, text: 'As approved' },
    { path: 'assets/site.css', ok: true, text: 'Approved change' },
    { path: 'uploads/photo.jpg.php', ok: false, text: 'New script, no approval' },
  ];
}
