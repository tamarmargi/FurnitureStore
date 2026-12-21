import { computed, inject, Injectable, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, ParamMap, Params, Router } from '@angular/router';
import { catchError, map, merge, Observable, of, Subject, switchMap, tap } from 'rxjs';
import { ApiError } from '../../../core/api-error';
import { BulkUpdateResult, Paged } from '../../../models/admin-common.model';
import {
  AdminProductListItem,
  AdminProductQuery,
  BulkProductAction,
  ProductStatusName,
} from '../../../models/admin-product.model';
import { AdminProductsApiService } from '../../../services/admin-products-api.service';

/** The list's sort columns (the API's names). */
export type ProductSort = NonNullable<AdminProductQuery['sort']>;

const SORTS: readonly ProductSort[] = ['updatedAt', 'createdAt', 'name', 'sku', 'price'];
const STATUSES: readonly ProductStatusName[] = ['Draft', 'Published', 'Hidden'];

/** כיוון ברירת המחדל של מיון: שם ומק"ט מ-א' עד ת', והשאר מהחדש או מהגבוה (כמו בשרת). */
export function defaultDir(sort: ProductSort): 'asc' | 'desc' {
  return sort === 'name' || sort === 'sku' ? 'asc' : 'desc';
}

/**
 * The admin product list (T-41 client, F26, D38, D60). The address is the source of truth (?q=&cat=&status=&stock=
 * &sort=&dir=&page=), so a link or Back restores the list; a new address cancels the request in flight (switchMap).
 * Search, filters, sort and paging run on the server. Ticked products (on one page, up to 100) feed the bulk actions.
 */
@Injectable()
export class ProductsListState {
  private readonly api = inject(AdminProductsApiService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly reloads = new Subject<void>();

  readonly query = signal<AdminProductQuery>(emptyQuery());
  readonly status = signal<'loading' | 'ready' | 'error'>('loading');
  readonly error = signal<ApiError | null>(null);
  readonly result = signal<Paged<AdminProductListItem> | null>(null);
  readonly selected = signal<ReadonlySet<number>>(new Set());

  readonly items = computed(() => this.result()?.items ?? []);
  readonly selectedItems = computed(() => this.items().filter((p) => this.selected().has(p.id)));
  readonly pageCount = computed(() => {
    const r = this.result();
    return r ? Math.max(1, Math.ceil(r.total / r.pageSize)) : 1;
  });
  readonly allSelected = computed(
    () => this.items().length > 0 && this.items().every((p) => this.selected().has(p.id)),
  );

  /** טוען את הרשימה מחדש בכל שינוי בכתובת (ובבקשה לרענון), ומבטל טעינה קודמת שעוד רצה. */
  constructor() {
    const fromAddress = this.route.queryParamMap.pipe(
      map(parseProductAddress),
      tap((query) => this.query.set(query)),
    );
    merge(fromAddress, this.reloads)
      .pipe(
        switchMap(() => {
          this.status.set('loading');
          return this.api.list(this.query()).pipe(
            map((result) => ({ result, error: null as unknown })),
            catchError((error: unknown) => of({ result: null, error })),
          );
        }),
        takeUntilDestroyed(),
      )
      .subscribe(({ result, error }) => {
        if (result) {
          // The page emptied (its products were deleted or filtered out) or an old link went too far: show the last.
          const last = Math.max(1, Math.ceil(result.total / result.pageSize));
          if (!result.items.length && result.total > 0 && this.query().page > last) {
            void this.router.navigate([], {
              relativeTo: this.route,
              queryParams: toProductAddress({ ...this.query(), page: last }),
              replaceUrl: true,
              scroll: 'manual',
            });
            return;
          }
          this.result.set(result);
          this.error.set(null);
          this.status.set('ready');
          // Ticks live on one page: those not on the page that loaded are dropped.
          const ids = new Set(result.items.map((p) => p.id));
          this.selected.update((s) => new Set([...s].filter((id) => ids.has(id))));
        } else {
          this.error.set(error instanceof ApiError ? error : null);
          this.status.set('error');
        }
      });
  }

  /** טוען שוב את העמוד הנוכחי. */
  reload(): void {
    this.reloads.next();
  }

  /** משנה סינון בכתובת, ותמיד חוזר לעמוד 1 (חוץ ממעבר עמוד). */
  update(changes: Partial<AdminProductQuery>): Promise<boolean> {
    const next: AdminProductQuery = { ...this.query(), page: 1, ...changes };
    return this.router.navigate([], {
      relativeTo: this.route,
      queryParams: toProductAddress(next),
      scroll: 'manual',
    });
  }

  /** ממיין לפי עמודה; לחיצה נוספת על אותה עמודה הופכת את הכיוון. */
  sortBy(column: ProductSort): Promise<boolean> {
    const { sort, dir } = this.query();
    const current = sort ?? 'updatedAt';
    const currentDir = dir ?? defaultDir(current);
    const nextDir = current === column ? (currentDir === 'asc' ? 'desc' : 'asc') : defaultDir(column);
    return this.update({ sort: column, dir: nextDir });
  }

  /** מסמן מוצר לפעולה מרובה, או מבטל את הסימון. */
  toggle(id: number): void {
    this.selected.update((s) => {
      const next = new Set(s);
      if (!next.delete(id)) next.add(id);
      return next;
    });
  }

  /** מסמן את כל המוצרים בעמוד, או מבטל את כולם כשכולם כבר מסומנים. */
  toggleAll(): void {
    this.selected.set(this.allSelected() ? new Set() : new Set(this.items().map((p) => p.id)));
  }

  /** מריץ פעולה על המוצרים המסומנים עם ה-rowVersion שהוצג; אחר כך מנקה את הסימון וטוען שוב. */
  bulk(action: BulkProductAction, percent: number | null, categoryId: number | null): Observable<BulkUpdateResult> {
    const items = this.selectedItems().map((p) => ({ id: p.id, rowVersion: p.rowVersion }));
    return this.api.bulk({ action, items, percent, categoryId }).pipe(
      tap(() => {
        this.selected.set(new Set());
        this.reload();
      }),
    );
  }
}

/** סינון ריק: כל המוצרים, מיון ברירת המחדל של השרת, עמוד 1. */
function emptyQuery(): AdminProductQuery {
  return { q: null, categoryId: null, status: [], stock: null, sort: null, dir: null, page: 1 };
}

/** קורא את הסינון מהכתובת, ומתעלם מערכים לא תקינים. */
export function parseProductAddress(params: ParamMap): AdminProductQuery {
  const category = Number(params.get('cat'));
  const status = params.get('status') as ProductStatusName | null;
  const stock = params.get('stock');
  const sort = params.get('sort') as ProductSort | null;
  const dir = params.get('dir');
  const page = Number(params.get('page'));
  return {
    q: params.get('q')?.trim().slice(0, 100) || null,
    categoryId: Number.isInteger(category) && category > 0 ? category : null,
    status: status && STATUSES.includes(status) ? [status] : [],
    stock: stock === 'inStock' || stock === 'outOfStock' ? stock : null,
    sort: sort && SORTS.includes(sort) ? sort : null,
    dir: dir === 'asc' || dir === 'desc' ? dir : null,
    page: Number.isInteger(page) && page > 1 ? page : 1,
  };
}

/** הכתובת של הסינון: רק מה שאינו ברירת מחדל. */
export function toProductAddress(query: AdminProductQuery): Params {
  const params: Params = {};
  if (query.q) params['q'] = query.q;
  if (query.categoryId !== null) params['cat'] = query.categoryId;
  if (query.status.length) params['status'] = query.status[0];
  if (query.stock) params['stock'] = query.stock;
  if (query.sort) params['sort'] = query.sort;
  if (query.dir) params['dir'] = query.dir;
  if (query.page > 1) params['page'] = query.page;
  return params;
}
