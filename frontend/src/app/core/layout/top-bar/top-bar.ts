import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  computed,
  DestroyRef,
  inject,
  input,
  signal,
} from '@angular/core';
import { Router, RouterLink, UrlTree } from '@angular/router';
import { TopBarMessage } from '../../../models/site.model';
import { Icon } from '../../../shared/components/icon/icon';
import { SITE_LINKS, telLink } from '../site-links';

export const ROTATE_MS = 6000;

/**
 * The message strip above the header (F28, D46). Several messages rotate every 6 seconds in the browser; rotation
 * stops while the pointer or keyboard focus is on the strip, when the visitor presses pause, and never starts when
 * the system asks for reduced motion (WCAG 2.2.2).
 */
@Component({
  selector: 'app-top-bar',
  imports: [RouterLink, Icon],
  templateUrl: './top-bar.html',
  styleUrl: './top-bar.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {
    // A landmark of its own, so the message and its pause button are reachable by landmark (IS 5568).
    role: 'region',
    'aria-label': 'הודעות החנות',
    '[class.empty]': '!current()',
    '(mouseenter)': 'hovering.set(true)',
    '(mouseleave)': 'hovering.set(false)',
    '(focusin)': 'hovering.set(true)',
    '(focusout)': 'hovering.set(false)',
  },
})
export class TopBar {
  readonly messages = input<TopBarMessage[]>([]);
  readonly phone = input('');

  private readonly router = inject(Router);
  protected readonly links = SITE_LINKS;
  protected readonly index = signal(0);
  protected readonly hovering = signal(false);
  protected readonly paused = signal(false);
  protected readonly current = computed(() => {
    const list = this.messages();
    return list.length ? list[this.index() % list.length] : null;
  });
  protected readonly canRotate = computed(() => this.messages().length > 1);
  protected readonly phoneLink = computed(() => (this.phone() ? telLink(this.phone()) : ''));

  /** בדפדפן בלבד מפעיל את טיימר ההחלפה, ועוצר מראש כשהמערכת מבקשת להפחית תנועה. */
  constructor() {
    const destroyRef = inject(DestroyRef);
    afterNextRender(() => {
      if (window.matchMedia?.('(prefers-reduced-motion: reduce)').matches) {
        this.paused.set(true);
      }
      const timer = setInterval(() => this.tick(), ROTATE_MS);
      destroyRef.onDestroy(() => clearInterval(timer));
    });
  }

  /** עובר להודעה הבאה, אלא אם יש הודעה אחת, המבקר עצר, או שהעכבר או הפוקוס על הפס. */
  protected tick(): void {
    if (this.canRotate() && !this.paused() && !this.hovering()) {
      this.index.update((i) => (i + 1) % this.messages().length);
    }
  }

  /** עוצר או מחדש את החלפת ההודעות לפי כפתור העצירה. */
  protected togglePause(): void {
    this.paused.update((p) => !p);
  }

  /** כתובת באתר כ-UrlTree, כדי שפרמטרים (?sort=price) ועוגן (#) יישמרו כמו שהם ולא יקודדו לתוך הנתיב. */
  protected siteUrl(url: string): UrlTree {
    return this.router.parseUrl(url);
  }

  /** האם הקישור הוא עמוד באתר (מתחיל ב-/ ולא ב-//), כדי לנווט בלי טעינה מחדש. */
  protected isInternal(url: string): boolean {
    return url.startsWith('/') && !url.startsWith('//');
  }
}
