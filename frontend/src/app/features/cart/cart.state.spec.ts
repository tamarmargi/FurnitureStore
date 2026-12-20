import { TestBed } from '@angular/core/testing';
import { NavigationStart, Router } from '@angular/router';
import { Observable, of, Subject, throwError } from 'rxjs';
import { ApiError } from '../../core/api-error';
import { Cart } from '../../models/cart.model';
import { CartApiService } from '../../services/cart-api.service';
import { cartLine, cartOf } from './cart.fixtures';
import { CartState, MAX_LINE_QUANTITY, QUANTITY_DEBOUNCE_MS } from './cart.state';

const SOFA = cartLine({ id: 1, productName: 'ספה' });
const TABLE = cartLine({ id: 2, productName: 'שולחן', productId: 20 });

const refusal = (status: number, title: string) => new ApiError(status, title, null, {}, null, null);

describe('CartState', () => {
  let calls: string[];
  let server: Cart;
  let respond: (call: string) => Observable<Cart>;
  let routerEvents: Subject<unknown>;
  let state: CartState;

  beforeEach(() => {
    vi.useFakeTimers();
    calls = [];
    server = cartOf([SOFA, TABLE]);
    respond = () => of(server);
    routerEvents = new Subject();
    const call = (name: string) => {
      calls.push(name);
      return respond(name);
    };
    TestBed.configureTestingModule({
      providers: [
        { provide: Router, useValue: { events: routerEvents } },
        {
          provide: CartApiService,
          useValue: {
            getCart: () => call('get'),
            addItem: () => call('add'),
            updateQuantity: (id: number, q: number) => call(`patch ${id}=${q}`),
            removeItem: (id: number) => call(`delete ${id}`),
            applyCoupon: (code: string) => call(`coupon ${code}`),
            removeCoupon: () => call('delete coupon'),
          },
        },
      ],
    });
    state = TestBed.inject(CartState);
  });

  afterEach(() => vi.useRealTimers());

  it('loads the cart and exposes the header summary', () => {
    state.refresh();

    expect(state.status()).toBe('ready');
    expect(state.summary()).toEqual({ itemCount: 2, total: server.total });
  });

  it('shows an error only when there is no cart yet', () => {
    respond = () => throwError(() => refusal(0, 'אין חיבור'));
    state.refresh();
    expect(state.status()).toBe('error');

    state.update(server);
    state.refresh();
    expect(state.status()).toBe('ready');
  });

  it('shows the chosen quantity at once and sends one request 400 ms after the last click', () => {
    state.update(server);

    state.setQuantity(1, 2);
    state.setQuantity(1, 3);
    expect(state.quantityOf(1)).toBe(3);
    expect(state.busy()).toBe(true);
    vi.advanceTimersByTime(QUANTITY_DEBOUNCE_MS - 1);
    expect(calls).toEqual([]);

    server = cartOf([{ ...SOFA, quantity: 3 }, TABLE]);
    vi.advanceTimersByTime(1);

    expect(calls).toEqual(['patch 1=3']);
    expect(state.busy()).toBe(false);
    expect(state.quantityOf(1)).toBe(3);
    expect(state.cart()?.itemCount).toBe(4);
  });

  it('waits separately for each line', () => {
    state.update(server);

    state.setQuantity(1, 2);
    vi.advanceTimersByTime(200);
    state.setQuantity(2, 5);
    vi.advanceTimersByTime(200);
    expect(calls).toEqual(['patch 1=2']);

    vi.advanceTimersByTime(200);
    expect(calls).toEqual(['patch 1=2', 'patch 2=5']);
  });

  it('keeps the quantity between 1 and 99', () => {
    state.update(server);

    state.setQuantity(1, 0);
    expect(state.quantityOf(1)).toBe(1);
    state.setQuantity(1, 500);
    expect(state.quantityOf(1)).toBe(MAX_LINE_QUANTITY);
  });

  it('shows the stock refusal, reloads the cart and drops the chosen quantity', () => {
    state.update(server);
    respond = (call) =>
      call.startsWith('patch') ? throwError(() => refusal(409, 'יש במלאי רק 2 יחידות.')) : of(server);

    state.setQuantity(1, 9);
    vi.advanceTimersByTime(QUANTITY_DEBOUNCE_MS);

    expect(calls).toEqual(['patch 1=9', 'get']);
    expect(state.message()).toBe('יש במלאי רק 2 יחידות.');
    expect(state.busy()).toBe(false);
    expect(state.quantityOf(1)).toBe(1);
  });

  it('keeps a newer quantity while the answer for an older one arrives, and stays busy', () => {
    state.update(server);
    const slow = new Subject<Cart>();
    respond = (call) => (call === 'patch 1=3' ? slow : of(server));

    state.setQuantity(1, 3);
    vi.advanceTimersByTime(QUANTITY_DEBOUNCE_MS);
    state.setQuantity(1, 4);
    slow.next(cartOf([{ ...SOFA, quantity: 3 }, TABLE]));
    slow.complete();

    expect(state.quantityOf(1)).toBe(4);
    expect(state.busy()).toBe(true);

    vi.advanceTimersByTime(QUANTITY_DEBOUNCE_MS);
    expect(calls).toEqual(['patch 1=3', 'patch 1=4']);
    expect(state.busy()).toBe(false);
  });

  it('sends one change at a time, so a late answer never replaces a newer cart', () => {
    state.update(server);
    const first = new Subject<Cart>();
    respond = (call) => (call === 'patch 1=2' ? first : of(server));

    state.setQuantity(1, 2);
    vi.advanceTimersByTime(QUANTITY_DEBOUNCE_MS);
    state.setQuantity(2, 5);
    vi.advanceTimersByTime(QUANTITY_DEBOUNCE_MS);
    state.refresh();
    expect(calls).toEqual(['patch 1=2']);

    server = cartOf([{ ...SOFA, quantity: 2 }, { ...TABLE, quantity: 5 }]);
    first.next(cartOf([{ ...SOFA, quantity: 2 }, TABLE]));
    first.complete();

    expect(calls).toEqual(['patch 1=2', 'patch 2=5', 'get']);
    expect(state.cart()?.lines.map((l) => l.quantity)).toEqual([2, 5]);
  });

  it('removes a line at once, says so, and drops a quantity change still waiting for it', () => {
    state.update(server);
    server = cartOf([TABLE]);

    state.setQuantity(1, 5);
    state.remove(1);
    vi.advanceTimersByTime(QUANTITY_DEBOUNCE_MS);

    expect(calls).toEqual(['delete 1']);
    expect(state.cart()?.lines.map((l) => l.id)).toEqual([2]);
    expect(state.message()).toBe('ספה הוסר מהסל.');
    expect(state.busy()).toBe(false);
  });

  it('does not remove the same line twice on a double click', () => {
    state.update(server);
    const slow = new Subject<Cart>();
    respond = () => slow;

    state.remove(1);
    state.remove(1);

    expect(calls).toEqual(['delete 1']);
  });

  it('is busy while a removal is on its way', () => {
    state.update(server);
    const slow = new Subject<Cart>();
    respond = () => slow;

    state.remove(1);
    expect(state.busy()).toBe(true);

    slow.next(cartOf([TABLE]));
    slow.complete();
    expect(state.busy()).toBe(false);
  });

  it('lets the quantity change again after a removal failed', () => {
    state.update(server);
    respond = (call) =>
      call.startsWith('delete') ? throwError(() => refusal(0, 'אין חיבור')) : of(server);

    state.remove(1);
    state.setQuantity(1, 2);
    vi.advanceTimersByTime(QUANTITY_DEBOUNCE_MS);

    expect(calls).toEqual(['delete 1', 'get', 'patch 1=2']);
    expect(state.busy()).toBe(false);
  });

  it('returns the reason a coupon was refused, without its own message or a reload', () => {
    state.update(server);
    respond = () => throwError(() => refusal(429, 'יותר מדי ניסיונות.'));
    let result: string | null | undefined;

    state.applyCoupon('  NOPE ').subscribe((r) => (result = r));

    expect(calls).toEqual(['coupon NOPE']);
    expect(result).toBe('יותר מדי ניסיונות.');
    expect(state.message()).toBeNull();
  });

  it('returns null and shows the new cart when a coupon applies', () => {
    state.update(server);
    server = cartOf([SOFA, TABLE], { discount: 100 });
    let result: string | null | undefined;

    state.applyCoupon('SAVE').subscribe((r) => (result = r));

    expect(result).toBeNull();
    expect(state.cart()?.discount).toBe(100);
  });

  it('adds a product and shows the cart that came back', () => {
    server = cartOf([SOFA]);
    let added: Cart | undefined;

    state.add({ variantId: 100, quantity: 1, priceOptionIds: [], addonIds: [] }).subscribe((c) => (added = c));

    expect(added).toEqual(server);
    expect(state.summary()?.itemCount).toBe(1);
  });

  it('asks for the cart once even when several screens want it', () => {
    const slow = new Subject<Cart>();
    respond = () => slow;

    state.refresh();
    state.refresh();
    slow.next(server);
    slow.complete();

    expect(calls).toEqual(['get']);
  });

  it('opens the side window, remembering whether it follows "הוספה לסל"', () => {
    state.update(server);
    state.openDrawer(true);
    expect(state.drawerOpen()).toBe(true);
    expect(state.justAdded()).toBe(true);

    state.closeDrawer();
    state.openDrawer();
    expect(state.justAdded()).toBe(false);
    expect(calls).toEqual([]);
  });

  it('loads the cart when the side window opens without one', () => {
    state.openDrawer();

    expect(calls).toEqual(['get']);
  });

  it('closes the side window on any page change (also Back)', () => {
    state.openDrawer();

    routerEvents.next(new NavigationStart(1, '/sale', 'popstate'));

    expect(state.drawerOpen()).toBe(false);
  });

  it('forgets an old message on a page change', () => {
    state.update(server);
    state.remove(1);
    expect(state.message()).not.toBeNull();

    routerEvents.next(new NavigationStart(1, '/sale'));

    expect(state.message()).toBeNull();
  });
});
