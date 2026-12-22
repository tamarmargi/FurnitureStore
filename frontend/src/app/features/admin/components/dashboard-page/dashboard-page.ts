import { DOCUMENT } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import {
  catchError,
  distinctUntilChanged,
  EMPTY,
  fromEvent,
  map,
  merge,
  of,
  startWith,
  Subject,
  switchMap,
  tap,
  timer,
} from 'rxjs';
import { DashboardStats } from '../../../../models/admin-dashboard.model';
import { AdminDashboardApiService } from '../../../../services/admin-dashboard-api.service';
import { ShekelPipe } from '../../../../shared/pipes/shekel.pipe';
import { Icon } from '../../../../shared/components/icon/icon';
import { RouterLink } from '@angular/router';

/** How often the open dashboard asks for new numbers (D58); the server caches them for up to a minute (D32). */
export const DASHBOARD_REFRESH_MS = 60_000;

/** One number on the dashboard. */
export interface DashboardCard {
  label: string;
  value: string;
  note?: string;
  /** Something waits for the admin (payments to check, products sold out): the card stands out. */
  alert: boolean;
  /** The admin screen that handles it, when there is one. */
  link?: string;
  /** The address parameters of that screen (a tab). */
  query?: Record<string, string>;
}

const shekel = new ShekelPipe();
const timeFormat = new Intl.DateTimeFormat('he-IL', {
  timeZone: 'Asia/Jerusalem',
  hour: '2-digit',
  minute: '2-digit',
});

/**
 * The admin dashboard, /admin (T-40 client, F29, D32, D58): orders paid today, the month's net revenue, orders
 * waiting for a delivery date, today's deliveries, new leads, payments to check and sold-out products. While the
 * page is open and the tab is visible it asks again every minute, and at once when the tab comes back; "רענון" asks
 * now. A failed refresh keeps the last numbers on screen with a message.
 */
@Component({
  selector: 'app-dashboard-page',
  imports: [Icon, RouterLink],
  templateUrl: './dashboard-page.html',
  styleUrl: './dashboard-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DashboardPage {
  private readonly api = inject(AdminDashboardApiService);
  private readonly refreshes = new Subject<void>();

  protected readonly stats = signal<DashboardStats | null>(null);
  protected readonly loading = signal(true);
  protected readonly failed = signal(false);

  protected readonly cards = computed(() => {
    const s = this.stats();
    return s ? cardsOf(s) : [];
  });

  /** The time the numbers were calculated, in Israel time. */
  protected readonly updatedAt = computed(() => {
    const s = this.stats();
    return s ? timeFormat.format(new Date(s.calculatedAt)) : null;
  });

  /** טוען את המספרים מיד, ושוב כל דקה כל עוד הלשונית גלויה; בחזרה ללשונית — טוען מיד. */
  constructor() {
    const doc = inject(DOCUMENT);
    const visible = fromEvent(doc, 'visibilitychange').pipe(
      startWith(null),
      map(() => doc.visibilityState !== 'hidden'),
      distinctUntilChanged(),
    );
    const ticks = visible.pipe(switchMap((shown) => (shown ? timer(0, DASHBOARD_REFRESH_MS) : EMPTY)));

    merge(ticks, this.refreshes)
      .pipe(
        tap(() => this.loading.set(true)),
        switchMap(() =>
          this.api.get().pipe(
            map((stats) => ({ stats })),
            catchError(() => of({ stats: null })),
          ),
        ),
        takeUntilDestroyed(),
      )
      .subscribe(({ stats }) => {
        this.loading.set(false);
        this.failed.set(stats === null);
        if (stats) this.stats.set(stats);
      });
  }

  /** טוען עכשיו, בלי לחכות לדקה. */
  protected refresh(): void {
    this.refreshes.next();
  }
}

/** הכרטיסים של לוח הבקרה, לפי הסדר: מכירות, הובלות, ומה שמחכה לטיפול. */
export function cardsOf(s: DashboardStats): DashboardCard[] {
  return [
    { label: 'הזמנות ששולמו היום', value: count(s.paidToday), alert: false },
    { label: 'הכנסות החודש', value: shekel.transform(s.monthRevenue), note: 'אחרי החזרים', alert: false },
    {
      label: 'ממתינות לתיאום הובלה',
      value: count(s.awaitingScheduling),
      alert: false,
      link: '/admin/orders',
      query: { tab: 'waiting' },
    },
    { label: 'הובלות היום', value: count(s.deliveriesToday), alert: false },
    // The count leaves out suspected spam, and so does the list it opens.
    { label: 'פניות חדשות', value: count(s.newLeads), alert: false, link: '/admin/leads', query: { spam: 'false' } },
    {
      label: 'תשלומים לבדיקה',
      value: count(s.paymentsNeedingAttention),
      alert: s.paymentsNeedingAttention > 0,
      link: '/admin/payments',
    },
    { label: 'מוצרים שאזלו', value: count(s.outOfStockProducts), alert: s.outOfStockProducts > 0 },
  ];
}

/** מספר עם מפריד אלפים. */
function count(n: number): string {
  return n.toLocaleString('he-IL');
}
