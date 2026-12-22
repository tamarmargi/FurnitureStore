import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

// Each icon is a list of SVG path "d" strings (circles written as two arcs), drawn by the template with
// [attr.d]. No innerHTML: it does not work inside <svg> on the SSR server and would need a sanitizer bypass.
const PATHS = {
  search: ['M4 11a7 7 0 1 0 14 0a7 7 0 1 0 -14 0', 'M20 20l-3.5-3.5'],
  user: ['M8 8a4 4 0 1 0 8 0a4 4 0 1 0 -8 0', 'M4 21c1.5-4 4.5-6 8-6s6.5 2 8 6'],
  cart: [
    'M3 4h2l2.4 11.2a2 2 0 0 0 2 1.6h7.7a2 2 0 0 0 2-1.5L21 8H6.2',
    'M8.7 20a1.3 1.3 0 1 0 2.6 0a1.3 1.3 0 1 0 -2.6 0',
    'M15.7 20a1.3 1.3 0 1 0 2.6 0a1.3 1.3 0 1 0 -2.6 0',
  ],
  phone: [
    'M5 4h4l2 5-2.5 1.5a11 11 0 0 0 5 5L15 13l5 2v4a2 2 0 0 1-2 2A16 16 0 0 1 3 6a2 2 0 0 1 2-2',
  ],
  pin: [
    'M12 21s-7-6.2-7-12a7 7 0 0 1 14 0c0 5.8-7 12-7 12z',
    'M9.5 9a2.5 2.5 0 1 0 5 0a2.5 2.5 0 1 0 -5 0',
  ],
  clock: ['M3 12a9 9 0 1 0 18 0a9 9 0 1 0 -18 0', 'M12 7v5l3 2'],
  menu: ['M4 7h16M4 12h16M4 17h16'],
  close: ['M6 6l12 12M18 6 6 18'],
  down: ['m6 9 6 6 6-6'],
  chevronRight: ['m9 6 6 6-6 6'],
  chevronLeft: ['m15 6-6 6 6 6'],
  pause: ['M9 6v12M15 6v12'],
  play: ['M8 5v14l11-7z'],
  dashboard: ['M4 4h7v7H4z', 'M13 4h7v4h-7z', 'M13 10h7v10h-7z', 'M4 13h7v7H4z'],
  refresh: ['M20 11a8 8 0 1 0-2.3 5.7', 'M20 4v7h-7'],
  logout: ['M10 5H5v14h5', 'M14 8l4 4-4 4', 'M18 12H9'],
  store: ['M4 10v10h16V10', 'M3 10l2-6h14l2 6z', 'M10 20v-5h4v5'],
  card: ['M3 5h18v14H3z', 'M3 10h18', 'M7 15h4'],
  history: ['M3 12a9 9 0 1 0 3-6.7', 'M3 4v4h4', 'M12 8v4l3 2'],
  users: ['M6 8a3 3 0 1 0 6 0a3 3 0 1 0 -6 0', 'M2 20c.8-3.5 3.5-5.5 7-5.5s6.2 2 7 5.5', 'M15 5.5a3 3 0 0 1 0 5.6', 'M17.5 14.8c2.2.6 3.7 2.5 4.3 5.2'],
  inbox: ['M4 13l2.5-8h11L20 13v6H4z', 'M4 13h5l1 2h4l1-2h5'],
  tag: ['M3 12V4h8l10 10-8 8z', 'M7.5 8a.5.5 0 1 0 1 0a.5.5 0 1 0 -1 0'],
  doc: ['M6 3h9l4 4v14H6z', 'M14 3v5h5', 'M9 13h7', 'M9 17h7'],
  box: ['M3 7l9-4 9 4v10l-9 4-9-4z', 'M3 7l9 4 9-4', 'M12 11v10'],
} as const satisfies Record<string, readonly string[]>;

export type IconName = keyof typeof PATHS;

/** A decorative line icon. The text next to it (or an aria-label on the button) carries the meaning. */
@Component({
  selector: 'app-icon',
  template: `
    <svg class="ico" viewBox="0 0 24 24" aria-hidden="true" focusable="false">
      @for (d of paths(); track $index) {
        <path [attr.d]="d" />
      }
    </svg>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { style: 'display:contents' },
})
export class Icon {
  readonly name = input.required<IconName>();

  protected readonly paths = computed(() => PATHS[this.name()]);
}
