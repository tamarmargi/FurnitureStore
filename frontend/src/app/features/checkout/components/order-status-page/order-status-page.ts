import { DOCUMENT } from '@angular/common';
import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  inject,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Meta, Title } from '@angular/platform-browser';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { map, Subscription } from 'rxjs';
import { ApiError } from '../../../../core/api-error';
import { SITE_LINKS } from '../../../../core/layout/site-links';
import { OrderStatus } from '../../../../models/order.model';
import { OrdersApiService } from '../../../../services/orders-api.service';
import { ShekelPipe } from '../../../../shared/pipes/shekel.pipe';
import { CartState } from '../../../cart/cart.state';
import { NotFoundPage } from '../../../errors/components/not-found-page/not-found-page';

/** How often the page asks again while the payment is being confirmed: often at first, then less. */
export const POLL_FAST_MS = 3000;
export const POLL_SLOW_MS = 15000;
/** After this long of fast asking, the page slows down (the confirmation usually arrives within seconds). */
export const POLL_FAST_FOR_MS = 2 * 60 * 1000;
/** After this long the page stops asking by itself and offers a refresh button (an unpaid order waits 24 hours). */
export const POLL_STOP_AFTER_MS = 30 * 60 * 1000;

type PageState = 'loading' | 'ready' | 'notFound' | 'error';

/**
 * The order page, /order/{token} (T-36 client, F18, D30, D55): "ההזמנה בעיבוד" while the payment is being confirmed —
 * asking the server again every few seconds while the tab is visible, for up to 30 minutes — then "תודה, ההזמנה
 * שולמה" (and the cart badge empties, since the server emptied the cart), or "ההזמנה בוטלה". A summary only: no
 * name, address or phone, and the email masked. The secret link must not leak, so the page sends no referrer and is
 * not indexed; it is personal, so it loads in the browser only.
 */
@Component({
  selector: 'app-order-status-page',
  imports: [RouterLink, ShekelPipe, NotFoundPage],
  templateUrl: './order-status-page.html',
  styleUrl: './order-status-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class OrderStatusPage {
  private readonly api = inject(OrdersApiService);
  private readonly cart = inject(CartState);
  private readonly document = inject(DOCUMENT);
  private token = '';
  private timer: ReturnType<typeof setTimeout> | null = null;
  private request: Subscription | null = null;
  private startedAt = 0;
  private browser = false;

  protected readonly links = SITE_LINKS;
  protected readonly state = signal<PageState>('loading');
  protected readonly order = signal<OrderStatus | null>(null);
  /** Stopped asking after 30 minutes: the visitor refreshes by hand. */
  protected readonly stopped = signal(false);

  /**
   * בלי referrer ובלי אינדוקס (הקישור סודי). בדפדפן טוען את ההזמנה לפי הטוקן שבכתובת (גם כשהוא משתנה), חוזר
   * לשאול כשהלשונית חוזרת להיות גלויה, ומפסיק לשאול כשעוזבים את העמוד.
   */
  constructor() {
    const meta = inject(Meta);
    meta.updateTag({ name: 'referrer', content: 'no-referrer' });
    meta.updateTag({ name: 'robots', content: 'noindex' });
    inject(Title).setTitle('מצב ההזמנה · פיניש');
    const destroyRef = inject(DestroyRef);
    const onVisible = () => {
      if (!this.document.hidden && this.waiting() && !this.timer && !this.request) this.load();
    };
    destroyRef.onDestroy(() => {
      this.stop();
      this.document.removeEventListener('visibilitychange', onVisible);
      meta.removeTag('name="referrer"');
      meta.removeTag('name="robots"');
    });
    inject(ActivatedRoute)
      .paramMap.pipe(
        map((params) => params.get('token') ?? ''),
        takeUntilDestroyed(destroyRef),
      )
      .subscribe((token) => {
        this.token = token;
        if (this.browser) this.restart();
      });
    afterNextRender(() => {
      this.browser = true;
      this.document.addEventListener('visibilitychange', onVisible);
      this.restart();
    });
  }

  /** טוען שוב מיד ומתחיל לשאול מחדש (כפתורי "נסו שוב" ו"רענון"). */
  protected retry(): void {
    if (!this.order()) this.state.set('loading');
    this.restart();
  }

  /** מתחיל לטעון את ההזמנה מההתחלה (טוקן חדש או רענון). */
  private restart(): void {
    this.startedAt = Date.now();
    this.stopped.set(false);
    this.load();
  }

  /** שואל את השרת; כל עוד ההזמנה בעיבוד שואל שוב אחרי כמה שניות. */
  private load(): void {
    this.stop();
    const request = this.api.getStatus(this.token).subscribe({
      next: (order) => {
        this.request = null;
        const wasPaid = this.order()?.phase === 'Paid';
        this.order.set(order);
        this.state.set('ready');
        // The server emptied the cart once the payment was confirmed: refresh the header badge.
        if (order.phase === 'Paid' && !wasPaid) this.cart.refresh();
        if (order.phase === 'Processing') this.schedule();
      },
      error: (error: unknown) => {
        this.request = null;
        if (error instanceof ApiError && error.status === 404) {
          this.state.set('notFound');
          return;
        }
        // Already showing the order: keep it and try again quietly; otherwise say it could not load.
        if (this.order()) this.schedule();
        else this.state.set('error');
      },
    });
    // An answer that already arrived (from the cache, in tests) leaves nothing on its way.
    this.request = request.closed ? null : request;
  }

  /**
   * קובע את השאלה הבאה: כל 3 שניות בהתחלה ואחרי 2 דקות כל 15 שניות; לא בזמן שהלשונית מוסתרת (חוזרים כשהיא גלויה),
   * ואחרי 30 דקות מפסיקים ומציעים רענון.
   */
  private schedule(): void {
    const elapsed = Date.now() - this.startedAt;
    if (elapsed >= POLL_STOP_AFTER_MS) {
      this.stopped.set(true);
      return;
    }
    if (this.document.hidden) return;
    this.timer = setTimeout(
      () => {
        this.timer = null;
        this.load();
      },
      elapsed < POLL_FAST_FOR_MS ? POLL_FAST_MS : POLL_SLOW_MS,
    );
  }

  /** ההזמנה עוד ממתינה לאישור, והעמוד עוד שואל. */
  private waiting(): boolean {
    return this.order()?.phase === 'Processing' && !this.stopped();
  }

  /** מבטל שאלה שממתינה ובקשה שבדרך. */
  private stop(): void {
    if (this.timer) clearTimeout(this.timer);
    this.timer = null;
    this.request?.unsubscribe();
    this.request = null;
  }
}
