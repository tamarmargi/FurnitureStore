import { computed, inject, Injectable, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, ParamMap, Params, Router } from '@angular/router';
import { catchError, map, merge, Observable, of, Subject, switchMap, tap } from 'rxjs';
import { ApiError } from '../../../core/api-error';
import {
  AdminOrderListItem,
  AdminOrderQuery,
  BulkUpdateResult,
  OrderStatusName,
  Paged,
} from '../../../models/admin-order.model';
import { AdminOrdersApiService } from '../../../services/admin-orders-api.service';
import { ORDER_TABS, OrderTab } from './order-labels';

/** The list's sort columns (the API's names). */
export type OrderSort = NonNullable<AdminOrderQuery['sort']>;

/** What the address holds besides the tab: search, dates, sort and page. */
export interface OrderFilters {
  q: string | null;
  from: string | null;
  to: string | null;
  sort: OrderSort | null;
  dir: 'asc' | 'desc' | null;
  page: number;
}

const SORTS: readonly OrderSort[] = ['createdAt', 'orderNumber', 'total', 'deliveryDate'];
const DATE = /^\d{4}-\d{2}-\d{2}$/;

/** The most orders one bulk action may update (R8). */
export const MAX_BULK = 100;

/** Phone sort choices (the column headers are hidden there): each sets the sort and its direction. */
export const SORT_CHOICES: readonly { key: string; label: string; sort: OrderSort | null; dir: 'asc' | 'desc' | null }[] = [
  { key: 'newest', label: 'חדשות קודם', sort: null, dir: null },
  { key: 'oldest', label: 'ישנות קודם', sort: 'createdAt', dir: 'asc' },
  { key: 'delivery', label: 'לפי תאריך הובלה', sort: 'deliveryDate', dir: 'asc' },
  { key: 'total', label: 'סכום מהגבוה', sort: 'total', dir: 'desc' },
  { key: 'number', label: 'מספר הזמנה', sort: 'orderNumber', dir: 'desc' },
];

/**
 * The admin order list (T-44 client, F29, D59). The address is the source of truth (?tab=&q=&from=&to=&sort=&dir=
 * &page=), so a link or Back restores the list, and the order panel (/admin/orders/{id}) keeps it underneath. A new
 * address cancels the request in flight (switchMap). Filtering, sorting and paging run on the server. Selected
 * orders feed the bulk status change (up to 100, a result per order).
 */
@Injectable()
export class OrdersListState {
  private readonly api = inject(AdminOrdersApiService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly reloads = new Subject<void>();

  readonly tab = signal<OrderTab>(ORDER_TABS[0]);
  readonly filters = signal<OrderFilters>(emptyFilters());
  readonly status = signal<'loading' | 'ready' | 'error'>('loading');
  readonly error = signal<ApiError | null>(null);
  readonly result = signal<Paged<AdminOrderListItem> | null>(null);
  readonly selected = signal<ReadonlySet<number>>(new Set());

  readonly items = computed(() => this.result()?.items ?? []);
  readonly pageCount = computed(() => {
    const r = this.result();
    return r ? Math.max(1, Math.ceil(r.total / r.pageSize)) : 1;
  });
  readonly allSelected = computed(
    () => this.items().length > 0 && this.items().every((o) => this.selected().has(o.id)),
  );

  /** טוען את הרשימה מחדש בכל שינוי בכתובת (ובקשה לרענון), ומבטל טעינה קודמת שעוד רצה. */
  constructor() {
    const fromAddress = this.route.queryParamMap.pipe(
      map(parseOrderAddress),
      tap(({ tab, filters }) => {
        const changed = tab.key !== this.tab().key || !sameFilters(filters, this.filters());
        this.tab.set(tab);
        this.filters.set(filters);
        if (changed) this.selected.set(new Set());
      }),
    );
    merge(fromAddress, this.reloads)
      .pipe(
        switchMap(() => {
          this.status.set('loading');
          return this.api.list(toApiQuery(this.tab(), this.filters())).pipe(
            map((result) => ({ result, error: null })),
            catchError((error: unknown) => of({ result: null, error })),
          );
        }),
        takeUntilDestroyed(),
      )
      .subscribe(({ result, error }) => {
        if (result) {
          this.result.set(result);
          this.error.set(null);
          this.status.set('ready');
          // Ticks live on one page: those not on the page that loaded are dropped (so another page starts clean).
          const ids = new Set(result.items.map((o) => o.id));
          this.selected.update((s) => new Set([...s].filter((id) => ids.has(id))));
        } else {
          this.error.set(error instanceof ApiError ? error : null);
          this.status.set('error');
        }
      });
  }

  /** טוען שוב את העמוד הנוכחי (אחרי עדכון הזמנה בחלון הצד, או בלחיצה על "נסו שוב"). */
  reload(): void {
    this.reloads.next();
  }

  /** משנה סינון בכתובת (ותמיד חוזר לעמוד 1, חוץ ממעבר עמוד). */
  update(changes: Partial<OrderFilters> & { tab?: string }): Promise<boolean> {
    const { tab, ...filters } = changes;
    const next: OrderFilters = { ...this.filters(), page: 1, ...filters };
    return this.router.navigate([], {
      relativeTo: this.route,
      queryParams: toAddress(tab ?? this.tab().key, next),
      scroll: 'manual',
    });
  }

  /** ממיין לפי עמודה; לחיצה נוספת על אותה עמודה הופכת את הכיוון. */
  sortBy(column: OrderSort): Promise<boolean> {
    const { sort, dir } = this.filters();
    const current = sort ?? 'createdAt';
    const currentDir = dir ?? (current === 'deliveryDate' ? 'asc' : 'desc');
    const nextDir = current === column ? (currentDir === 'asc' ? 'desc' : 'asc') : column === 'deliveryDate' ? 'asc' : 'desc';
    return this.update({ sort: column, dir: nextDir });
  }

  /** מסמן הזמנה לפעולה מרובה, או מבטל את הסימון. */
  toggle(id: number): void {
    this.selected.update((s) => {
      const next = new Set(s);
      if (!next.delete(id)) next.add(id);
      return next;
    });
  }

  /** מסמן את כל ההזמנות בעמוד, או מבטל את כולן כשכולן כבר מסומנות. */
  toggleAll(): void {
    this.selected.set(this.allSelected() ? new Set() : new Set(this.items().map((o) => o.id)));
  }

  /** מעביר את ההזמנות המסומנות לסטטוס אחד; כל הזמנה מקבלת תוצאה משלה, ואז הרשימה נטענת שוב. */
  bulkUpdate(status: OrderStatusName): Observable<BulkUpdateResult> {
    const items = this.items()
      .filter((o) => this.selected().has(o.id))
      .slice(0, MAX_BULK)
      .map((o) => ({ id: o.id, rowVersion: o.rowVersion }));
    return this.api.bulkStatus(status, items).pipe(
      tap(() => {
        this.selected.set(new Set());
        this.reload();
      }),
    );
  }
}

/** סינון ריק: בלי חיפוש ותאריכים, מיון ברירת המחדל של השרת, עמוד 1. */
function emptyFilters(): OrderFilters {
  return { q: null, from: null, to: null, sort: null, dir: null, page: 1 };
}

/** קורא את הלשונית והסינון מהכתובת, ומתעלם מערכים לא תקינים. */
export function parseOrderAddress(params: ParamMap): { tab: OrderTab; filters: OrderFilters } {
  const tab = ORDER_TABS.find((t) => t.key === params.get('tab')) ?? ORDER_TABS[0];
  const q = params.get('q')?.trim().slice(0, 100) || null;
  const date = (key: string) => {
    const value = params.get(key);
    return value && DATE.test(value) ? value : null;
  };
  const sort = params.get('sort');
  const dir = params.get('dir');
  const page = Number(params.get('page'));
  return {
    tab,
    filters: {
      q,
      from: date('from'),
      to: date('to'),
      sort: SORTS.includes(sort as OrderSort) ? (sort as OrderSort) : null,
      dir: dir === 'asc' || dir === 'desc' ? dir : null,
      page: Number.isInteger(page) && page > 1 ? page : 1,
    },
  };
}

/** הכתובת של הלשונית והסינון: רק מה שאינו ברירת מחדל. */
export function toAddress(tab: string, filters: OrderFilters): Params {
  const params: Params = {};
  if (tab !== ORDER_TABS[0].key) params['tab'] = tab;
  if (filters.q) params['q'] = filters.q;
  if (filters.from) params['from'] = filters.from;
  if (filters.to) params['to'] = filters.to;
  if (filters.sort) params['sort'] = filters.sort;
  if (filters.dir) params['dir'] = filters.dir;
  if (filters.page > 1) params['page'] = filters.page;
  return params;
}

/** הבקשה ל-API: הסטטוסים של הלשונית, והסינון כמו שהוא. */
export function toApiQuery(tab: OrderTab, filters: OrderFilters): AdminOrderQuery {
  return { status: tab.status, ...filters };
}

/** האם שני סינונים זהים בלי להתחשב בעמוד (מעבר עמוד מנקה את הבחירה בטעינה עצמה). */
function sameFilters(a: OrderFilters, b: OrderFilters): boolean {
  return a.q === b.q && a.from === b.from && a.to === b.to && a.sort === b.sort && a.dir === b.dir;
}
