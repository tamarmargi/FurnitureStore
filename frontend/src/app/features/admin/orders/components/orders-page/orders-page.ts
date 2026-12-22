import { ChangeDetectionStrategy, Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { debounceTime, filter, map, Subject } from 'rxjs';
import { ApiError } from '../../../../../core/api-error';
import { AdminOrderListItem, BulkUpdateResult, OrderStatusName } from '../../../../../models/admin-order.model';
import { ShekelPipe } from '../../../../../shared/pipes/shekel.pipe';
import { searchBox } from '../../../admin-forms';
import {
  BULK_STATUSES,
  formatDate,
  formatDateTime,
  ORDER_STATUS_LABELS,
  ORDER_TABS,
  PAYMENT_STATE_LABELS,
} from '../../order-labels';
import { OrderSort, OrdersListState, SORT_CHOICES, toAddress } from '../../orders-list.state';

/** Waiting time before the search box searches, so typing a name sends one request. */
export const SEARCH_DEBOUNCE_MS = 400;

/** A column header that sorts. */
interface SortColumn {
  key: OrderSort;
  label: string;
}

/**
 * The admin orders screen, /admin/orders (T-44 client, F29, D59): tabs by status ("לטיפול" first), search by order
 * number, phone or name, a date range, sortable columns and paging, all on the server. Ticked orders can be moved
 * together to production, ready or delivered. An order opens in a side panel over the list (a child route), so the
 * list and its filters stay as they were. On a phone the table turns into cards.
 */
@Component({
  selector: 'app-orders-page',
  imports: [RouterLink, RouterLinkActive, RouterOutlet, ShekelPipe],
  templateUrl: './orders-page.html',
  styleUrl: './orders-page.scss',
  providers: [OrdersListState],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class OrdersPage {
  protected readonly list = inject(OrdersListState);
  protected readonly tabs = ORDER_TABS;
  protected readonly statusLabels = ORDER_STATUS_LABELS;
  protected readonly paymentLabels = PAYMENT_STATE_LABELS;
  protected readonly bulkStatuses = BULK_STATUSES;
  protected readonly sortChoices = SORT_CHOICES;
  protected readonly formatDate = formatDate;
  protected readonly formatDateTime = formatDateTime;
  protected readonly columns: readonly SortColumn[] = [
    { key: 'orderNumber', label: 'מס׳ הזמנה' },
    { key: 'createdAt', label: 'תאריך' },
    { key: 'total', label: 'סכום' },
    { key: 'deliveryDate', label: 'הובלה' },
  ];

  private readonly searches = new Subject<string>();
  /** The search box's text as typed (the address updates it only when they differ). */
  protected readonly searchText = searchBox(() => this.list.filters().q);
  protected readonly bulkStatus = signal<OrderStatusName>(BULK_STATUSES[0]);
  protected readonly bulkBusy = signal(false);
  protected readonly bulkResult = signal<BulkUpdateResult | null>(null);
  protected readonly bulkError = signal<string | null>(null);
  /** The order numbers of the last bulk action, to name the ones that failed. */
  private bulkNumbers = new Map<number, number>();

  protected readonly selectedCount = computed(() => this.list.selected().size);
  protected readonly bulkFailures = computed(() =>
    (this.bulkResult()?.results ?? [])
      .filter((r) => r.result !== 'updated')
      .map((r) => ({ number: this.bulkNumbers.get(r.id) ?? r.id, error: r.error ?? 'לא עודכנה.' })),
  );

  /** The phone sort choice that matches the address (the first one when the sort is the default). */
  protected readonly sortChoice = computed(() => {
    const { sort, dir } = this.list.filters();
    return SORT_CHOICES.find((c) => c.sort === sort && c.dir === dir)?.key ?? SORT_CHOICES[0].key;
  });

  /** A 400 from the server (an invalid date range): shown next to the filters, and the last list stays. */
  protected readonly filterError = computed(() => {
    const error = this.list.error();
    if (this.list.status() !== 'error' || error?.status !== 400) return null;
    return Object.values(error.errors)[0]?.[0] ?? error.title;
  });

  /**
   * מחבר את שדה החיפוש לכתובת, עם המתנה קצרה בין הקשות, ושולח רק טקסט ששונה ממה שבכתובת (כך שחיפוש חוזר אחרי
   * "ניקוי" עובד). הודעת התוצאה של פעולה מרובה נעלמת כשעוברים ללשונית או לסינון אחרים.
   */
  constructor() {
    this.searches
      .pipe(
        debounceTime(SEARCH_DEBOUNCE_MS),
        map((q) => q.trim() || null),
        filter((q) => q !== this.list.filters().q),
        takeUntilDestroyed(),
      )
      .subscribe((q) => void this.list.update({ q }));

    effect(() => {
      this.list.tab();
      this.list.filters();
      untracked(() => {
        this.bulkResult.set(null);
        this.bulkError.set(null);
      });
    });
  }

  /** מיון מהרשימה הנפתחת בטלפון (שם כותרות העמודות מוסתרות). */
  protected onSortChoice(key: string): void {
    const choice = SORT_CHOICES.find((c) => c.key === key) ?? SORT_CHOICES[0];
    void this.list.update({ sort: choice.sort, dir: choice.dir });
  }

  /** הפרמטרים של הכתובת לקישור ללשונית (בלי שאר הסינון, כדי שלשונית תתחיל נקייה). */
  protected tabParams(key: string) {
    return toAddress(key, { q: null, from: null, to: null, sort: null, dir: null, page: 1 });
  }

  /** שולח את טקסט החיפוש (אחרי ההמתנה). */
  protected onSearch(value: string): void {
    this.searchText.set(value);
    this.searches.next(value);
  }

  /** קובע תאריך התחלה או סוף לטווח. */
  protected onDate(key: 'from' | 'to', value: string): void {
    void this.list.update({ [key]: value || null });
  }

  /** מנקה חיפוש ותאריכים. */
  protected clearFilters(): void {
    void this.list.update({ q: null, from: null, to: null });
  }

  /** הכיוון של עמודת המיון הנוכחית, ל-aria-sort. */
  protected ariaSort(column: OrderSort): 'ascending' | 'descending' | null {
    const { sort, dir } = this.list.filters();
    const current = sort ?? 'createdAt';
    if (current !== column) return null;
    const direction = dir ?? (current === 'deliveryDate' ? 'asc' : 'desc');
    return direction === 'asc' ? 'ascending' : 'descending';
  }

  /** מעביר לעמוד אחר ברשימה. */
  protected goToPage(page: number): void {
    void this.list.update({ page });
  }

  /** מעביר את ההזמנות המסומנות לסטטוס שנבחר, ומציג כמה עודכנו ואילו לא. */
  protected applyBulk(): void {
    if (this.bulkBusy() || !this.selectedCount()) return;
    this.bulkNumbers = new Map(this.list.items().map((o) => [o.id, o.orderNumber]));
    this.bulkBusy.set(true);
    this.bulkResult.set(null);
    this.bulkError.set(null);
    this.list.bulkUpdate(this.bulkStatus()).subscribe({
      next: (result) => {
        this.bulkBusy.set(false);
        this.bulkResult.set(result);
      },
      error: (error: unknown) => {
        this.bulkBusy.set(false);
        this.bulkError.set(error instanceof ApiError ? error.title : 'העדכון נכשל. נסו שוב.');
      },
    });
  }

  /** שם הלקוח לתיאור תיבת הסימון של שורה. */
  protected rowLabel(order: AdminOrderListItem): string {
    return `סימון הזמנה ${order.orderNumber}, ${order.customerName}`;
  }
}
