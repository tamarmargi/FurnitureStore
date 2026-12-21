import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Observable, of, throwError } from 'rxjs';
import { BulkUpdateResult, OrderStatusName } from '../../../../../models/admin-order.model';
import { ApiError } from '../../../../../core/api-error';
import { orderRow, pageOf } from '../../admin-order.fixtures';
import { OrderFilters, OrdersListState } from '../../orders-list.state';
import { OrdersPage, SEARCH_DEBOUNCE_MS } from './orders-page';
import { signal } from '@angular/core';

describe('OrdersPage', () => {
  let fixture: ComponentFixture<OrdersPage>;
  let updates: unknown[];
  let bulk: () => Observable<BulkUpdateResult>;
  let bulkStatuses: OrderStatusName[];
  const selected = signal<ReadonlySet<number>>(new Set());
  const filters = signal<OrderFilters>({ q: null, from: null, to: null, sort: null, dir: null, page: 1 });
  const status = signal<'loading' | 'ready' | 'error'>('ready');
  const error = signal<ApiError | null>(null);
  const el = () => fixture.nativeElement as HTMLElement;

  beforeEach(async () => {
    updates = [];
    bulkStatuses = [];
    selected.set(new Set());
    bulk = () => of({ updated: 1, failed: 1, results: [
      { id: 1, result: 'updated', rowVersion: 'x', currentStatus: null, error: null },
      { id: 2, result: 'invalidTransition', rowVersion: null, currentStatus: 'Cancelled', error: 'ההזמנה בוטלה.' },
    ] });
    const result = pageOf([orderRow(1), orderRow(2, { needsAttention: true, paymentState: 'NeedsAttention' })], 60);
    filters.set({ q: null, from: null, to: null, sort: null, dir: null, page: 1 });
    status.set('ready');
    error.set(null);
    const list = {
      tab: signal({ key: 'todo', label: 'לטיפול', status: [] }),
      filters,
      status,
      error,
      result: signal(result),
      items: signal(result.items),
      selected,
      pageCount: signal(3),
      allSelected: signal(false),
      update: (changes: unknown) => {
        updates.push(changes);
        return Promise.resolve(true);
      },
      sortBy: () => Promise.resolve(true),
      toggle: (id: number) => selected.set(new Set([...selected(), id])),
      toggleAll: () => {},
      reload: () => {},
      bulkUpdate: (status: OrderStatusName) => {
        bulkStatuses.push(status);
        return bulk();
      },
    };
    TestBed.configureTestingModule({ imports: [OrdersPage], providers: [provideRouter([])] });
    TestBed.overrideComponent(OrdersPage, { set: { providers: [{ provide: OrdersListState, useValue: list }] } });
    fixture = TestBed.createComponent(OrdersPage);
    await fixture.whenStable();
  });

  it('shows the tabs, the orders and the pages', () => {
    expect(el().querySelectorAll('.tabs a').length).toBe(10);
    expect(el().querySelector('.tabs a.on')?.textContent?.trim()).toBe('לטיפול');
    expect(el().querySelectorAll('tbody tr').length).toBe(2);
    expect(el().querySelector('tbody tr.attention .pay')?.textContent).toBe('לבדיקה');
    expect(el().querySelector('.pager span')?.textContent).toBe('עמוד 1 מתוך 3');
  });

  it('searches after a short pause in typing', () => {
    vi.useFakeTimers();
    const search = el().querySelector<HTMLInputElement>('input[type="search"]')!;
    search.value = 'כה';
    search.dispatchEvent(new Event('input'));
    search.value = 'כהן ';
    search.dispatchEvent(new Event('input'));

    vi.advanceTimersByTime(SEARCH_DEBOUNCE_MS);
    vi.useRealTimers();

    expect(updates).toEqual([{ q: 'כהן' }]);
  });

  it('searches the same text again after the search was cleared', () => {
    vi.useFakeTimers();
    const search = el().querySelector<HTMLInputElement>('input[type="search"]')!;
    search.value = 'כהן';
    search.dispatchEvent(new Event('input'));
    vi.advanceTimersByTime(SEARCH_DEBOUNCE_MS);
    filters.set({ ...filters(), q: 'כהן' });
    filters.set({ ...filters(), q: null });

    search.value = 'כהן';
    search.dispatchEvent(new Event('input'));
    vi.advanceTimersByTime(SEARCH_DEBOUNCE_MS);
    vi.useRealTimers();

    expect(updates).toEqual([{ q: 'כהן' }, { q: 'כהן' }]);
  });

  it('sorts from the phone menu', () => {
    const select = el().querySelector<HTMLSelectElement>('.sort-choice select')!;
    select.value = 'delivery';
    select.dispatchEvent(new Event('change'));

    expect(updates).toEqual([{ sort: 'deliveryDate', dir: 'asc' }]);
  });

  it('shows a refused date range next to the filters and keeps the last list', async () => {
    status.set('error');
    error.set(new ApiError(400, 'הקלט אינו תקין.', null, { '': ['"מתאריך" חייב להיות לפני "עד תאריך".'] }, null, null));
    await fixture.whenStable();

    expect(el().querySelector('.notice.warn')?.textContent).toContain('"מתאריך" חייב להיות לפני "עד תאריך".');
    expect(el().querySelectorAll('tbody tr').length).toBe(2);
  });

  it('moves the ticked orders and names the ones that were not moved', async () => {
    el().querySelector<HTMLInputElement>('tbody input[type="checkbox"]')!.click();
    await fixture.whenStable();
    expect(el().querySelector('.bulk')?.textContent).toContain('נבחרו 1');

    el().querySelector<HTMLButtonElement>('.bulk .btn')!.click();
    await fixture.whenStable();

    expect(bulkStatuses).toEqual(['InProduction']);
    expect(el().querySelector('.notice')?.textContent).toContain('עודכנו 1 הזמנות, ו-1 לא עודכנו');
    expect(el().querySelector('.notice li')?.textContent).toBe('הזמנה 177002: ההזמנה בוטלה.');
  });

  it('says so when the bulk request was refused', async () => {
    bulk = () => throwError(() => new ApiError(400, 'אפשר לעדכן בין 1 ל-100 הזמנות.', null, {}, null, null));
    el().querySelector<HTMLInputElement>('tbody input[type="checkbox"]')!.click();
    await fixture.whenStable();

    el().querySelector<HTMLButtonElement>('.bulk .btn')!.click();
    await fixture.whenStable();

    expect(el().querySelector('[role="alert"]')?.textContent).toContain('אפשר לעדכן בין 1 ל-100 הזמנות.');
  });
});
