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
import { isSitePath, SITE_LINKS } from '../../../../core/layout/site-links';
import { Banner } from '../../../../models/site.model';
import { Icon } from '../../../../shared/components/icon/icon';
import { srcsetOf } from '../../../../shared/image';

/** How long each banner stays before the next one (D54). */
export const SLIDE_MS = 6000;

/**
 * The banners at the top of the home page (F28, D54): the owner's active banners in her order, changing by
 * themselves every 6 seconds, with dots and arrows. It stops while the mouse or the keyboard focus is on it, with the
 * pause button, and from the start when the system asks for less motion. One banner shows still; with none yet, a
 * fixed welcome picture shows instead.
 */
@Component({
  selector: 'app-hero-carousel',
  imports: [RouterLink, Icon],
  templateUrl: './hero-carousel.html',
  styleUrl: './hero-carousel.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class HeroCarousel {
  private readonly router = inject(Router);

  readonly banners = input<Banner[]>([]);

  protected readonly links = SITE_LINKS;
  protected readonly isSitePath = isSitePath;
  protected readonly srcsetOf = srcsetOf;
  protected readonly index = signal(0);
  protected readonly paused = signal(false);
  protected readonly hovering = signal(false);
  protected readonly focused = signal(false);
  protected readonly canRotate = computed(() => this.banners().length > 1);
  /** Changing by itself right now: screen readers are not told about every change, only about the visitor's own. */
  protected readonly rotating = computed(
    () => this.canRotate() && !this.paused() && !this.hovering() && !this.focused(),
  );
  /** The banner on screen; the index wraps if the list became shorter. */
  protected readonly current = computed(() => {
    const list = this.banners();
    return list.length ? this.index() % list.length : 0;
  });

  /** בדפדפן בלבד מפעיל את ההחלפה האוטומטית, ועוצר מראש כשהמערכת מבקשת להפחית תנועה. */
  constructor() {
    const destroyRef = inject(DestroyRef);
    afterNextRender(() => {
      if (window.matchMedia?.('(prefers-reduced-motion: reduce)').matches) {
        this.paused.set(true);
      }
      const timer = setInterval(() => this.tick(), SLIDE_MS);
      destroyRef.onDestroy(() => clearInterval(timer));
    });
  }

  /** עובר לבאנר הבא, אלא אם יש אחד, המבקר עצר, או שהעכבר או הפוקוס עליו. */
  protected tick(): void {
    if (this.rotating()) {
      this.show(this.current() + 1);
    }
  }

  /** מציג באנר לפי המיקום שלו (מסתובב בסוף ובהתחלה). */
  protected show(position: number): void {
    const count = this.banners().length;
    if (count) this.index.set((position + count) % count);
  }

  /** כתובת באתר כ-UrlTree, כדי שפרמטרים (?sort=price) ועוגן (#) יישמרו כמו שהם ולא יקודדו לתוך הנתיב. */
  protected siteUrl(url: string): UrlTree {
    return this.router.parseUrl(url);
  }

  /** עוצר או מחדש את ההחלפה האוטומטית. */
  protected togglePause(): void {
    this.paused.update((p) => !p);
  }

  /** הפוקוס יצא מהבאנרים לגמרי (לא רק עבר בין הכפתורים שבתוכם). */
  protected onFocusOut(event: FocusEvent): void {
    const next = event.relatedTarget as Node | null;
    if (!next || !(event.currentTarget as HTMLElement).contains(next)) this.focused.set(false);
  }
}
