import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, ParamMap, Router } from '@angular/router';
import { BehaviorSubject, Observable, of, throwError } from 'rxjs';
import { AdminOrderListItem, AdminOrderQuery, BulkUpdateResult, Paged } from '../../../models/admin-order.model';
import { orderRow, pageOf } from './admin-order.fixtures';
import { AdminOrdersApiService } from '../../../services/admin-orders-api.service';
import { ORDER_TABS } from './order-labels';
import { OrdersListState, parseOrderAddress, toAddress, toApiQuery } from './orders-list.state';

describe('order address', () => {
  it('reads the tab and filters, and ignores what is not valid', () => {
    const { tab, filters } = parseOrderAddress(
      convertToParamMap({ tab: 'ready', q: ' כהן ', from: '2026-12-01', to: 'nope', sort: 'total', dir: 'up', page: '3' }),
    );

    expect(tab.key).toBe('ready');
    expect(filters).toEqual({ q: 'כהן', from: '2026-12-01', to: null, sort: 'total', dir: null, page: 3 });
  });

  it('starts at "לטיפול" on page 1', () => {
    const { tab, filters } = parseOrderAddress(convertToParamMap({ tab: 'other', page: '-2' }));

    expect(tab.key).toBe('todo');
    expect(filters.page).toBe(1);
  });

  it('writes only what is not the default', () => {
    expect(toAddress('todo', { q: null, from: null, to: null, sort: null, dir: null, page: 1 })).toEqual({});
    expect(toAddress('closed', { q: 'כהן', from: null, to: '2026-12-31', sort: 'total', dir: 'asc', page: 2 })).toEqual({
      tab: 'closed',
      q: 'כהן',
      to: '2026-12-31',
      sort: 'total',
      dir: 'asc',
      page: 2,
    });
  });

  it("asks the API for the tab's statuses", () => {
    const closed = ORDER_TABS.find((t) => t.key === 'closed')!;

    expect(toApiQuery(closed, { q: null, from: null, to: null, sort: null, dir: null, page: 1 }).status).toEqual([
      'Cancelled',
      'Returned',
    ]);
  });
});

describe('OrdersListState', () => {
  let state: OrdersListState;
  let address: BehaviorSubject<ParamMap>;
  let queries: AdminOrderQuery[];
  let respond: () => Observable<Paged<AdminOrderListItem>>;
  let bulkRequests: { status: string; items: { id: number; rowVersion: string }[] }[];
  let navigations: unknown[];

  beforeEach(() => {
    address = new BehaviorSubject(convertToParamMap({}));
    queries = [];
    bulkRequests = [];
    navigations = [];
    respond = () => of(pageOf([orderRow(1), orderRow(2), orderRow(3)]));
    TestBed.configureTestingModule({
      providers: [
        OrdersListState,
        { provide: ActivatedRoute, useValue: { queryParamMap: address } },
        {
          provide: Router,
          useValue: {
            navigate: (_c: unknown, extras: unknown) => {
              navigations.push(extras);
              return Promise.resolve(true);
            },
          },
        },
        {
          provide: AdminOrdersApiService,
          useValue: {
            list: (q: AdminOrderQuery) => {
              queries.push(q);
              return respond();
            },
            bulkStatus: (status: string, items: { id: number; rowVersion: string }[]) => {
              bulkRequests.push({ status, items });
              return of<BulkUpdateResult>({ updated: items.length, failed: 0, results: [] });
            },
          },
        },
      ],
    });
    state = TestBed.inject(OrdersListState);
  });

  it('loads the orders to handle at first', () => {
    expect(queries).toEqual([{ status: [], q: null, from: null, to: null, sort: null, dir: null, page: 1 }]);
    expect(state.items().length).toBe(3);
    expect(state.status()).toBe('ready');
  });

  it('loads again when the address changes, with the filters from it', () => {
    address.next(convertToParamMap({ tab: 'all', q: '1770', page: '2' }));

    expect(queries.at(-1)).toEqual({ status: ['all'], q: '1770', from: null, to: null, sort: null, dir: null, page: 2 });
  });

  it('keeps the last list and says so when loading failed', () => {
    respond = () => throwError(() => new Error('down'));

    state.reload();

    expect(state.status()).toBe('error');
    expect(state.items().length).toBe(3);
  });

  it('goes back to page 1 on a new filter', async () => {
    address.next(convertToParamMap({ page: '3' }));

    await state.update({ q: 'כהן' });

    expect(navigations.at(-1)).toEqual(expect.objectContaining({ queryParams: { q: 'כהן' }, scroll: 'manual' }));
  });

  it('sorts by a column, and turns the direction on a second click', async () => {
    await state.sortBy('total');
    expect(navigations.at(-1)).toEqual(expect.objectContaining({ queryParams: { sort: 'total', dir: 'desc' } }));

    address.next(convertToParamMap({ sort: 'total', dir: 'desc' }));
    await state.sortBy('total');
    expect(navigations.at(-1)).toEqual(expect.objectContaining({ queryParams: { sort: 'total', dir: 'asc' } }));

    await state.sortBy('deliveryDate');
    expect(navigations.at(-1)).toEqual(
      expect.objectContaining({ queryParams: { sort: 'deliveryDate', dir: 'asc' } }),
    );
  });

  it('ticks orders and all of the page', () => {
    state.toggle(2);
    expect([...state.selected()]).toEqual([2]);

    state.toggleAll();
    expect(state.allSelected()).toBe(true);

    state.toggleAll();
    expect(state.selected().size).toBe(0);
  });

  it('forgets the ticks when the filter changes', () => {
    state.toggle(1);

    address.next(convertToParamMap({ tab: 'paid' }));

    expect(state.selected().size).toBe(0);
  });

  it('moves the ticked orders with the row versions shown, then clears the ticks and reloads', () => {
    state.toggle(1);
    state.toggle(3);

    state.bulkUpdate('InProduction').subscribe();

    expect(bulkRequests).toEqual([
      { status: 'InProduction', items: [{ id: 1, rowVersion: 'rv1' }, { id: 3, rowVersion: 'rv3' }] },
    ]);
    expect(state.selected().size).toBe(0);
    expect(queries.length).toBe(2);
  });
});
