import { computed, DestroyRef, inject, Injectable, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, NavigationEnd, Router } from '@angular/router';
import {
  catchError,
  debounceTime,
  filter,
  forkJoin,
  map,
  merge,
  Observable,
  of,
  startWith,
  Subject,
  Subscription,
  switchMap,
} from 'rxjs';
import { ApiError } from '../../core/api-error';
import { TransferCache } from '../../core/transfer-cached';
import { Facet, ProductList } from '../../models/facets.model';
import { ProductQuery, SortKey } from '../../models/product-query.model';
import { MAX_PAGE_SIZE, PAGE_SIZE, ProductsApiService } from '../../services/products-api.service';
import { ShekelPipe } from '../../shared/pipes/shekel.pipe';
import { CatalogResult, CatalogResultCache } from './catalog-result.cache';
import {
  activeFilterCount,
  CatalogContext,
  categoryIsFilter,
  clearFilters,
  filtersKey,
  parseQuery,
  rangeOf,
  setRangeFacet,
  toggleFacetValue,
  toQueryParams,
} from './catalog-query';

export type CatalogStatus = 'loading' | 'ready' | 'error' | 'notFound';

/** A range choice waiting for its 300 ms, applied to the query as it is when it fires. */
type RangeChange = (query: ProductQuery) => ProductQuery;

/** An active filter shown as a removable chip above the list. */
export interface FilterChip {
  /** Unique per filter value (two filters may have a value with the same name). */
  id: string;
  label: string;
  remove: () => void;
}

/** Waiting time before a price or number range is applied, so dragging the slider sends one request (R10). */
export const RANGE_DEBOUNCE_MS = 300;

const EMPTY: CatalogResult = { items: [], total: 0, facets: [], priceRange: null, loadedPages: 0, correctedQuery: null };
const shekel = new ShekelPipe();

/**
 * The state of one product list (category page or sale page, R10). The address is the source of truth: filters,
 * sort and the number of loaded pages live in the query string, so a link can be shared and Back restores the list.
 * A new filter cancels the request in flight (switchMap; the API's CancellationToken stops the query); price and
 * number ranges wait 300 ms (debounceTime) first. Filtering, sorting and paging all run on the server.
 */
@Injectable()
export class CatalogListState {
  private readonly api = inject(ProductsApiService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly transfer = inject(TransferCache);
  private readonly cache = inject(CatalogResultCache);

  private readonly result = signal<CatalogResult>(EMPTY);
  private readonly loadedKey = signal<string | null>(null);
  /** Pending range changes; null drops a pending one. */
  private readonly ranges = new Subject<RangeChange | null>();
  private readonly reloads = new Subject<void>();
  private loadMoreSub: Subscription | null = null;

  readonly status = signal<CatalogStatus>('loading');
  readonly error = signal<ApiError | null>(null);
  readonly loadingMore = signal(false);
  readonly loadMoreError = signal<ApiError | null>(null);
  readonly context = signal<CatalogContext>({ category: null, saleMode: false });
  readonly query = signal<ProductQuery>(
    parseQuery(this.route.snapshot.queryParamMap, { category: null, saleMode: false }),
  );
  /** Index of the first product added by the last "טען עוד", so the page can move focus to it. */
  readonly firstNewIndex = signal<number | null>(null);

  readonly items = computed(() => this.result().items);
  readonly total = computed(() => this.result().total);
  readonly facets = computed(() => this.result().facets);
  readonly priceRange = computed(() => this.result().priceRange);
  /** The corrected search the results are for, when the search as typed found nothing (F02). */
  readonly correctedQuery = computed(() => this.result().correctedQuery);
  readonly hasMore = computed(() => this.result().items.length < this.result().total);
  readonly activeCount = computed(() => activeFilterCount(this.query(), this.context()));
  readonly chips = computed(() => this.buildChips());

  /** מחבר את הרשימה לכתובת: כל שינוי בנתיב או בפרמטרים טוען אותה מחדש, ומבטל בקשה קודמת שעוד רצה. */
  constructor() {
    const destroyRef = inject(DestroyRef);

    // The address is read from the route snapshot once per finished navigation (plus once at start, in sync, so the
    // server render and hydration see the list at once). Watching paramMap and queryParamMap separately would fire
    // twice when both change (another category with other filters) and send a wasted request for the old category.
    const fromAddress = this.router.events.pipe(
      filter((event) => event instanceof NavigationEnd),
      startWith(null),
      map(() => {
        const snapshot = this.route.snapshot;
        const saleMode = snapshot.data['saleMode'] === true;
        const searchMode = snapshot.data['searchMode'] === true;
        const context: CatalogContext = {
          category: saleMode || searchMode ? null : snapshot.paramMap.get('path'),
          saleMode,
          searchMode,
        };
        return { context, query: parseQuery(snapshot.queryParamMap, context) };
      }),
      // The address change made by "טען עוד" itself: those products are already on the page.
      filter(
        ({ query }) =>
          !(filtersKey(query) === this.loadedKey() && query.page === this.result().loadedPages),
      ),
    );
    const retries = this.reloads.pipe(
      map(() => ({ context: this.context(), query: this.query() })),
    );

    merge(fromAddress, retries)
      .pipe(
        switchMap(({ context, query }) => {
          // A range still waiting for its 300 ms belongs to the previous category's filters: drop it.
          if (
            context.category !== this.context().category ||
            context.saleMode !== this.context().saleMode ||
            context.searchMode !== this.context().searchMode
          ) {
            this.ranges.next(null);
          }
          this.context.set(context);
          this.query.set(query);
          this.cancelLoadMore();
          this.status.set('loading');
          return this.loadPages(query).pipe(
            map((result) => ({ query, result, error: null as unknown })),
            catchError((error: unknown) => of({ query, result: null, error })),
          );
        }),
        takeUntilDestroyed(destroyRef),
      )
      .subscribe(({ query, result, error }) =>
        result ? this.show(query, result) : this.fail(error),
      );

    // Only the change waits, and it is applied to the query as it is when the 300 ms end, so a filter picked
    // meanwhile is kept; a range equal to what the list already shows sends nothing.
    this.ranges
      .pipe(
        debounceTime(RANGE_DEBOUNCE_MS),
        filter((apply): apply is RangeChange => apply !== null),
        map((apply) => apply(this.query())),
        filter((query) => filtersKey(query) !== filtersKey(this.query())),
        takeUntilDestroyed(destroyRef),
      )
      .subscribe((query) => this.navigate(query));

    destroyRef.onDestroy(() => this.cancelLoadMore());
  }

  /** בוחר או מבטל ערך במסנן (מאפיין, מותג, או קטגוריה בעמוד המבצעים). */
  toggle(facet: Facet, value: string): void {
    this.navigate(toggleFacetValue(this.query(), facet, value));
  }

  /** קובע טווח מחיר, אחרי המתנה של 300ms כדי שגרירת הסליידר תשלח בקשה אחת. */
  setPrice(min: number | null, max: number | null): void {
    this.ranges.next((query) => ({ ...query, priceMin: min, priceMax: max, page: 1 }));
  }

  /** קובע טווח למסנן מספרי (למשל דרגת קושי), גם הוא אחרי המתנה של 300ms. */
  setRange(code: string, min: number | null, max: number | null): void {
    this.ranges.next((query) => setRangeFacet(query, code, min, max));
  }

  /** מדליק או מכבה את "במלאי מיידי" או "במבצע". */
  setFlag(flag: 'inStock' | 'onSale', on: boolean): void {
    this.navigate({ ...this.query(), [flag]: on, page: 1 });
  }

  /** משנה את המיון וחוזר לעמוד הראשון. */
  setSort(sort: SortKey): void {
    this.navigate({ ...this.query(), sort, page: 1 });
  }

  /** מנקה את כל המסננים. */
  clearAll(): void {
    this.navigate(clearFilters(this.query(), this.context()));
  }

  /** טוען שוב את אותה רשימה אחרי שגיאה (אותה כתובת, ולכן בלי ניווט). */
  retry(): void {
    this.reloads.next();
  }

  /** מוסיף את 16 המוצרים הבאים לרשימה ומעדכן את מספר העמודים בכתובת, בלי רשומה חדשה בהיסטוריה. */
  loadMore(): void {
    if (this.loadingMore() || !this.hasMore() || this.status() !== 'ready') return;
    const query = this.query();
    const current = this.result();
    const nextPage = current.loadedPages + 1;
    this.loadingMore.set(true);
    this.loadMoreError.set(null);
    this.loadMoreSub = this.api.getProducts(query, nextPage, PAGE_SIZE).subscribe({
      next: (list) => {
        const result: CatalogResult = {
          ...current,
          items: [...current.items, ...list.items],
          total: list.total,
          loadedPages: nextPage,
        };
        this.firstNewIndex.set(current.items.length);
        this.result.set(result);
        this.cache.set(cacheKey(query, nextPage), result);
        this.loadingMore.set(false);
        this.navigate({ ...query, page: nextPage }, true);
      },
      error: (error: unknown) => {
        this.loadingMore.set(false);
        this.loadMoreError.set(error instanceof ApiError ? error : null);
      },
    });
  }

  /** טוען את כל העמודים שבכתובת: מה-Cache בחזרה אחורה, מהעמוד שהשרת בנה, או מה-API (עד 48 מוצרים בבקשה). */
  private loadPages(query: ProductQuery): Observable<CatalogResult> {
    // The search page without a text asks the visitor to type; it does not list the whole catalog.
    if (this.context().searchMode && !query.q) return of(EMPTY);
    const key = cacheKey(query, query.page);
    const cached = this.cache.get(key);
    if (cached) return of(cached);

    const wanted = query.page * PAGE_SIZE;
    const requests =
      query.page === 1
        ? [this.api.getProducts(query, 1, PAGE_SIZE)]
        : Array.from({ length: Math.ceil(wanted / MAX_PAGE_SIZE) }, (_, i) =>
            this.api.getProducts(query, i + 1, MAX_PAGE_SIZE),
          );
    return this.transfer.wrap(
      `catalog:${key}`,
      forkJoin(requests).pipe(map((lists) => combine(lists, wanted, query.page))),
    );
  }

  /** מציג תוצאה שנטענה ושומר אותה ל-Cache של החזרה אחורה. */
  private show(query: ProductQuery, result: CatalogResult): void {
    this.result.set(result);
    this.loadedKey.set(filtersKey(query));
    this.firstNewIndex.set(null);
    this.error.set(null);
    this.status.set('ready');
    this.cache.set(cacheKey(query, result.loadedPages), result);
  }

  /** מציג שגיאה. קטגוריה שהשרת לא מכיר (400 על Category) מוצגת כעמוד 404. */
  private fail(error: unknown): void {
    const apiError = error instanceof ApiError ? error : null;
    this.error.set(apiError);
    this.result.set(EMPTY);
    this.loadedKey.set(null);
    // On a category page an unknown category is a missing page; on the sale and search pages it is a stale filter.
    const unknownCategory = apiError?.status === 400 && !!apiError.errors['Category'];
    this.status.set(unknownCategory && !categoryIsFilter(this.context()) ? 'notFound' : 'error');
  }

  /** מעדכן את הכתובת לפי השאילתה בלי לגלול את העמוד; הרשימה נטענת מחדש כשהכתובת משתנה. */
  private navigate(query: ProductQuery, replaceUrl = false): void {
    this.router.navigate([], {
      relativeTo: this.route,
      queryParams: toQueryParams(query, this.context()),
      replaceUrl,
      // Stay where the visitor is: picking several filters, sorting or loading more must not jump to the top (D49).
      scroll: 'manual',
    });
  }

  /** מבטל "טען עוד" שעוד רץ, כשהסינון משתנה. */
  private cancelLoadMore(): void {
    this.loadMoreSub?.unsubscribe();
    this.loadMoreSub = null;
    this.loadingMore.set(false);
    this.loadMoreError.set(null);
  }

  /** בונה את תגיות הסינון הפעילות, עם השם של כל ערך מתוך המסננים שהשרת החזיר. */
  private buildChips(): FilterChip[] {
    const query = this.query();
    const chips: FilterChip[] = [];
    for (const facet of this.facets()) {
      if (facet.type === 'range') {
        const range = rangeOf(query, facet.code);
        if (range) {
          const unit = facet.unit ? ` ${facet.unit}` : '';
          chips.push({
            id: `range:${facet.code}`,
            label: `${facet.name}: ${rangeLabel(range.min, range.max, (n) => `${n}${unit}`)}`,
            remove: () => this.navigate(setRangeFacet(this.query(), facet.code, null, null)),
          });
        }
        continue;
      }
      for (const value of facet.values.filter((v) => v.selected)) {
        const label = facet.type === 'boolean' ? facet.name : value.label;
        chips.push({
          id: `${facet.type}:${facet.code}:${value.value}`,
          label,
          remove: () => this.toggle(facet, value.value),
        });
      }
    }
    if (query.priceMin !== null || query.priceMax !== null) {
      chips.push({
        id: 'price',
        label: `מחיר: ${rangeLabel(query.priceMin, query.priceMax, (n) => shekel.transform(n))}`,
        remove: () => this.navigate({ ...this.query(), priceMin: null, priceMax: null, page: 1 }),
      });
    }
    if (query.inStock) {
      chips.push({
        id: 'inStock',
        label: 'במלאי מיידי',
        remove: () => this.setFlag('inStock', false),
      });
    }
    if (query.onSale && !this.context().saleMode) {
      chips.push({ id: 'onSale', label: 'במבצע', remove: () => this.setFlag('onSale', false) });
    }
    return chips;
  }
}

/** טקסט של טווח לתגית: "1,000 ₪–6,000 ₪", "מ-1,000 ₪" או "עד 6,000 ₪". */
export function rangeLabel(
  min: number | null,
  max: number | null,
  format: (n: number) => string,
): string {
  if (min !== null && max !== null) return `${format(min)}–${format(max)}`;
  return min !== null ? `מ-${format(min)}` : `עד ${format(max ?? 0)}`;
}

/** מפתח ל-Cache: הסינון, המיון ומספר העמודים שנטענו. */
function cacheKey(query: ProductQuery, pages: number): string {
  return `${filtersKey(query)}|${pages}`;
}

/** מאחד כמה עמודים של 48 לרשימה אחת באורך המבוקש. המסננים וטווח המחיר מגיעים רק מהעמוד הראשון. */
export function combine(lists: ProductList[], wanted: number, pages: number): CatalogResult {
  const [first] = lists;
  const items = lists.flatMap((l) => l.items).slice(0, wanted);
  return {
    items,
    total: first.total,
    facets: first.facets ?? [],
    priceRange: first.priceRange,
    loadedPages: Math.min(pages, Math.max(1, Math.ceil(items.length / PAGE_SIZE))),
    correctedQuery: first.correctedQuery ?? null,
  };
}
