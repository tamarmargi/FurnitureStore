import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, ParamMap, Router } from '@angular/router';
import { BehaviorSubject, of } from 'rxjs';
import { BulkUpdateResult, Paged } from '../../../models/admin-common.model';
import { AdminProductListItem, AdminProductQuery, BulkProductRequest } from '../../../models/admin-product.model';
import { AdminProductsApiService, toProductParams } from '../../../services/admin-products-api.service';
import { productRow } from './admin-product.fixtures';
import { parseProductAddress, ProductsListState, toProductAddress } from './products-list.state';

describe('product address', () => {
  it('reads the filters and ignores what is not valid', () => {
    expect(
      parseProductAddress(
        convertToParamMap({ q: ' ספה ', cat: '12', status: 'Hidden', stock: 'outOfStock', sort: 'price', dir: 'asc', page: '2' }),
      ),
    ).toEqual({ q: 'ספה', categoryId: 12, status: ['Hidden'], stock: 'outOfStock', sort: 'price', dir: 'asc', page: 2 });
    expect(parseProductAddress(convertToParamMap({ cat: 'x', status: 'Gone', stock: 'some', sort: 'color' }))).toEqual({
      q: null,
      categoryId: null,
      status: [],
      stock: null,
      sort: null,
      dir: null,
      page: 1,
    });
  });

  it('writes only what is not the default, and sends the API what it expects', () => {
    const query: AdminProductQuery = {
      q: 'ספה',
      categoryId: 12,
      status: ['Draft'],
      stock: 'inStock',
      sort: null,
      dir: null,
      page: 1,
    };

    expect(toProductAddress(query)).toEqual({ q: 'ספה', cat: 12, status: 'Draft', stock: 'inStock' });
    expect(toProductParams(query).toString()).toBe(
      'page=1&q=%D7%A1%D7%A4%D7%94&categoryId=12&status=Draft&stock=inStock',
    );
  });
});

describe('ProductsListState', () => {
  let state: ProductsListState;
  let address: BehaviorSubject<ParamMap>;
  let queries: AdminProductQuery[];
  let bulks: BulkProductRequest[];
  let navigations: { queryParams: unknown }[];
  let respondWith: Paged<AdminProductListItem> | null;

  beforeEach(() => {
    address = new BehaviorSubject(convertToParamMap({}));
    queries = [];
    bulks = [];
    navigations = [];
    respondWith = null;
    TestBed.configureTestingModule({
      providers: [
        ProductsListState,
        { provide: ActivatedRoute, useValue: { queryParamMap: address } },
        {
          provide: Router,
          useValue: {
            navigate: (_c: unknown, extras: { queryParams: unknown }) => {
              navigations.push(extras);
              return Promise.resolve(true);
            },
          },
        },
        {
          provide: AdminProductsApiService,
          useValue: {
            list: (q: AdminProductQuery) => {
              queries.push(q);
              return of(
                respondWith ?? { items: [productRow(1), productRow(2), productRow(3)], page: 1, pageSize: 25, total: 3, hasMore: false },
              );
            },
            bulk: (r: BulkProductRequest) => {
              bulks.push(r);
              return of<BulkUpdateResult>({ updated: r.items.length, failed: 0, results: [] });
            },
          },
        },
      ],
    });
    state = TestBed.inject(ProductsListState);
  });

  it('loads every product at first, and again on a new address', () => {
    expect(queries[0]).toEqual({ q: null, categoryId: null, status: [], stock: null, sort: null, dir: null, page: 1 });

    address.next(convertToParamMap({ status: 'Draft' }));

    expect(queries.at(-1)?.status).toEqual(['Draft']);
  });

  it('sorts names A→Z and prices high→low first, and turns the direction on a second click', async () => {
    await state.sortBy('name');
    expect(navigations.at(-1)?.queryParams).toEqual({ sort: 'name', dir: 'asc' });

    await state.sortBy('price');
    expect(navigations.at(-1)?.queryParams).toEqual({ sort: 'price', dir: 'desc' });

    address.next(convertToParamMap({ sort: 'price', dir: 'desc' }));
    await state.sortBy('price');
    expect(navigations.at(-1)?.queryParams).toEqual({ sort: 'price', dir: 'asc' });
  });

  it('moves to the last page when the page is empty (its products were deleted)', () => {
    respondWith = { items: [], page: 3, pageSize: 25, total: 30, hasMore: false };

    address.next(convertToParamMap({ status: 'Hidden', page: '3' }));

    expect(navigations.at(-1)).toEqual(
      expect.objectContaining({ queryParams: { status: 'Hidden', page: 2 }, replaceUrl: true }),
    );
  });

  it('runs an action on the ticked products with the row versions shown, then reloads', () => {
    state.toggle(2);
    state.toggle(3);

    state.bulk('setSale', 15, null).subscribe();

    expect(bulks).toEqual([
      { action: 'setSale', items: [{ id: 2, rowVersion: 'rv2' }, { id: 3, rowVersion: 'rv3' }], percent: 15, categoryId: null },
    ]);
    expect(state.selected().size).toBe(0);
    expect(queries.length).toBe(2);
  });
});
