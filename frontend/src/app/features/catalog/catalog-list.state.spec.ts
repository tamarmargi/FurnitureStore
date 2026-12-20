import { provideHttpClient } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import {
  ActivatedRoute,
  convertToParamMap,
  NavigationEnd,
  ParamMap,
  Router,
} from '@angular/router';
import { of, Subject, throwError } from 'rxjs';
import { ApiError } from '../../core/api-error';
import { ProductList } from '../../models/facets.model';
import { ProductCard } from '../../models/product.model';
import { ProductQuery } from '../../models/product-query.model';
import { ProductsApiService } from '../../services/products-api.service';
import { CatalogListState, RANGE_DEBOUNCE_MS } from './catalog-list.state';

/** יוצר כרטיס מוצר לבדיקה עם מחיר קבוע. */
function card(id: number): ProductCard {
  return {
    id,
    name: `p${id}`,
    slug: `p${id}`,
    imageUrl: null,
    isPriceOnRequest: false,
    minPrice: 100,
    maxPrice: 100,
    price: 100,
    compareAtPrice: null,
    savings: null,
    isOnSale: false,
    isInStock: true,
    labels: [],
    swatches: [],
  };
}

/** מדמה תשובת API לעמוד אחד מתוך total מוצרים; המסננים וטווח המחיר רק בעמוד הראשון. */
function list(page: number, pageSize: number, total: number): ProductList {
  const start = (page - 1) * pageSize;
  const count = Math.max(0, Math.min(pageSize, total - start));
  return {
    items: Array.from({ length: count }, (_, i) => card(start + i + 1)),
    page,
    pageSize,
    total,
    hasMore: start + count < total,
    facets: page === 1 ? [] : null,
    priceRange: page === 1 ? { min: 100, max: 900 } : null,
  };
}

describe('CatalogListState', () => {
  let snapshot: { paramMap: ParamMap; queryParamMap: ParamMap; data: Record<string, unknown> };
  let events: Subject<unknown>;
  let calls: { query: ProductQuery; page: number; pageSize: number }[];
  let respond: (
    query: ProductQuery,
    page: number,
    pageSize: number,
  ) => ReturnType<ProductsApiService['getProducts']>;
  let navigate: ReturnType<typeof vi.fn>;

  /** מעביר לכתובת חדשה כמו שהנתב עושה: קודם ה-snapshot משתנה ואז נשלח NavigationEnd. */
  function go(
    params: Record<string, string | string[]>,
    path = 'bedroom',
    data: Record<string, unknown> = {},
  ) {
    snapshot = {
      paramMap: convertToParamMap({ path }),
      queryParamMap: convertToParamMap(params),
      data,
    };
    events.next(new NavigationEnd(1, '/', '/'));
  }

  /** יוצר את ה-state מול API מדומה, נתב מדומה וכתובת התחלתית. */
  function create(
    params: Record<string, string> = {},
    data: Record<string, unknown> = {},
  ): CatalogListState {
    events = new Subject();
    snapshot = {
      paramMap: convertToParamMap({ path: 'bedroom' }),
      queryParamMap: convertToParamMap(params),
      data,
    };
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        CatalogListState,
        {
          provide: ProductsApiService,
          useValue: {
            getProducts: (query: ProductQuery, page: number, pageSize: number) => {
              calls.push({ query, page, pageSize });
              return respond(query, page, pageSize);
            },
          },
        },
        {
          provide: ActivatedRoute,
          useValue: {
            /** מחזיר את מצב הכתובת הנוכחי של הבדיקה. */
            get snapshot() {
              return snapshot;
            },
          },
        },
        { provide: Router, useValue: { navigate, events } },
      ],
    });
    return TestBed.inject(CatalogListState);
  }

  beforeEach(() => {
    calls = [];
    navigate = vi.fn();
    respond = (_q, page, pageSize) => of(list(page, pageSize, 40));
  });

  it('loads the first 16 products of the category from the server', () => {
    const state = create();

    expect(calls).toEqual([
      { query: expect.objectContaining({ category: 'bedroom' }), page: 1, pageSize: 16 },
    ]);
    expect(state.status()).toBe('ready');
    expect(state.items().length).toBe(16);
    expect(state.total()).toBe(40);
    expect(state.hasMore()).toBe(true);
  });

  it('restores three loaded pages from the address with one request of 48', () => {
    const state = create({ page: '3' });

    expect(calls.map((c) => [c.page, c.pageSize])).toEqual([[1, 48]]);
    expect(state.items().length).toBe(40);
    expect(state.hasMore()).toBe(false);
  });

  it('appends the next page on "load more" and records it in the address without a history entry', () => {
    const state = create();

    state.loadMore();

    expect(calls.at(-1)).toMatchObject({ page: 2, pageSize: 16 });
    expect(state.items().length).toBe(32);
    expect(state.firstNewIndex()).toBe(16);
    expect(navigate).toHaveBeenCalledWith(
      [],
      expect.objectContaining({ queryParams: { page: 2 }, replaceUrl: true, scroll: 'manual' }),
    );

    // The router then reports the new address: the products are already there, so nothing is fetched again.
    go({ page: '2' });
    expect(calls.length).toBe(2);
  });

  it('cancels the request in flight when the filters change (switchMap)', () => {
    const first = new Subject<ProductList>();
    respond = (q) => (q.attr.length ? of(list(1, 16, 5)) : first);
    const state = create();

    go({ attr: 'color:12' });
    first.next(list(1, 16, 40));

    expect(first.observed).toBe(false);
    expect(state.total()).toBe(5);
  });

  it('waits 300 ms before applying a price range, and sends only the last value', () => {
    vi.useFakeTimers();
    try {
      const state = create();

      state.setPrice(200, null);
      state.setPrice(300, null);
      vi.advanceTimersByTime(RANGE_DEBOUNCE_MS - 1);
      expect(navigate).not.toHaveBeenCalled();

      vi.advanceTimersByTime(1);
      expect(navigate).toHaveBeenCalledTimes(1);
      expect(navigate).toHaveBeenCalledWith(
        [],
        expect.objectContaining({ queryParams: { priceMin: 300 } }),
      );
    } finally {
      vi.useRealTimers();
    }
  });

  it('shows the 404 page when the server does not know the category', () => {
    respond = () =>
      throwError(
        () =>
          new ApiError(
            400,
            'הקלט אינו תקין.',
            null,
            { Category: ['הקטגוריה לא נמצאה.'] },
            null,
            null,
          ),
      );

    expect(create().status()).toBe('notFound');
  });

  it('shows an error that can be retried', () => {
    let fail = true;
    respond = (_q, page, pageSize) =>
      fail
        ? throwError(() => new ApiError(0, 'אין חיבור', null, {}, null, null))
        : of(list(page, pageSize, 40));
    const state = create();
    expect(state.status()).toBe('error');

    fail = false;
    state.retry();

    expect(state.status()).toBe('ready');
    expect(state.items().length).toBe(16);
  });

  it('redraws a list it showed in the last minutes without asking the server (Back)', () => {
    create();
    go({ attr: 'color:12' });
    const before = calls.length;

    go({});

    expect(calls.length).toBe(before);
  });

  it('on the sale page treats an unknown category as a stale filter, not a missing page', () => {
    respond = () =>
      throwError(
        () =>
          new ApiError(
            400,
            'הקלט אינו תקין.',
            null,
            { Category: ['הקטגוריה לא נמצאה.'] },
            null,
            null,
          ),
      );

    expect(create({ category: 'old-cat' }, { saleMode: true }).status()).toBe('error');
  });

  it('applies a waiting price range to the latest query, keeping a filter picked meanwhile', () => {
    vi.useFakeTimers();
    try {
      const state = create();

      state.setPrice(300, null);
      go({ inStock: 'true' });
      vi.advanceTimersByTime(RANGE_DEBOUNCE_MS);

      expect(navigate).toHaveBeenLastCalledWith(
        [],
        expect.objectContaining({ queryParams: { inStock: 'true', priceMin: 300 } }),
      );
    } finally {
      vi.useRealTimers();
    }
  });

  it('applies the same range again after it was removed from a chip', () => {
    vi.useFakeTimers();
    try {
      const state = create();
      state.setPrice(300, null);
      vi.advanceTimersByTime(RANGE_DEBOUNCE_MS);
      go({ priceMin: '300' });
      go({});

      state.setPrice(300, null);
      vi.advanceTimersByTime(RANGE_DEBOUNCE_MS);

      expect(navigate).toHaveBeenCalledTimes(2);
    } finally {
      vi.useRealTimers();
    }
  });

  it('drops a waiting range when the visitor moves to another category', () => {
    vi.useFakeTimers();
    try {
      const state = create();

      state.setRange('firmness', 3, null);
      go({}, 'dining');
      vi.advanceTimersByTime(RANGE_DEBOUNCE_MS);

      expect(navigate).not.toHaveBeenCalled();
    } finally {
      vi.useRealTimers();
    }
  });
});
