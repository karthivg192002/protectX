import { Component, computed, input } from '@angular/core';

/** Line icons on a 24 px grid, drawn for protectZ. */
const PATHS = {
  overview: 'M4 4h7v9H4zM13 4h7v5h-7zM13 11h7v9h-7zM4 15h7v5H4z',
  assets: 'M12 3l8 4.5v9L12 21l-8-4.5v-9zM4 7.5l8 4.5 8-4.5M12 12v9',
  servers: 'M4 4h16v6H4zM4 14h16v6H4zM7.5 7h.01M7.5 17h.01M12 7h5M12 17h5',
  changes: 'M13 3H6v18h12V8zM13 3v5h5M9 13h6M12 10v6M9 18.5h6',
  alerts: 'M6 16.5V11a6 6 0 0 1 12 0v5.5l1.5 2h-15zM10 21h4',
  members: 'M9 11.5a3.5 3.5 0 1 0 0-7 3.5 3.5 0 0 0 0 7zM2.5 20c.4-3.6 3-5.5 6.500-5.500s6.100 1.900 6.500 5.500M16 5a3.300 3.300 0 0 1 0 6.200M18 14.800c2 .7 3.200 2.500 3.500 5.200',
  audit: 'M5 3h14v18H5zM8.500 8h7M8.500 12h7M8.500 16h4',
  security: 'M6 11h12v10H6zM8.500 11V7.500a3.500 3.500 0 0 1 7 0V11M12 15v2.500',
  organizations: 'M4 21V6l8-3v18M12 9l8 2.500V21M2.500 21h19M7.500 9.500h1M7.500 13.500h1M7.500 17.500h1M15.500 14.500h1M15.500 18h1',
  activity: 'M3 12h4.500l3-8 4 16 2.500-8h4',
  menu: 'M4 7h16M4 12h16M4 17h16',
} as const;

export type IconName = keyof typeof PATHS;

/** Decoration beside a text; it never stands alone. */
@Component({
  selector: 'pz-icon',
  template: `
    <svg viewBox="0 0 24 24" width="20" height="20" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true" focusable="false">
      <path [attr.d]="path()" />
    </svg>
  `,
  host: { class: 'inline-flex shrink-0' },
})
export class IconComponent {
  readonly name = input.required<IconName>();
  protected readonly path = computed(() => PATHS[this.name()]);
}

/** The mark: a shield cut by the stroke of a Z. */
@Component({
  selector: 'pz-brand',
  template: `
    <svg viewBox="0 0 32 32" width="30" height="30" aria-hidden="true" focusable="false">
      <path d="M16 2l12 4.200v9c0 7.400-4.900 12.400-12 14.800C8.900 27.600 4 22.600 4 15.200v-9z" fill="#3b7cf5" />
      <path d="M10.500 10.500h11l-10 10.500h10.500" fill="none" stroke="#fff" stroke-width="2.800" stroke-linejoin="round" stroke-linecap="round" />
    </svg>
    <span class="text-xl font-semibold tracking-tight text-white">protectZ</span>
  `,
  host: { class: 'inline-flex items-center gap-2.5' },
})
export class BrandComponent {}
