import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Meta } from '@angular/platform-browser';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { Observable, of, throwError } from 'rxjs';
import { ApiError } from '../../../../core/api-error';
import { OrderPhase, OrderStatus } from '../../../../models/order.model';
import { OrdersApiService } from '../../../../services/orders-api.service';
import { CartState } from '../../../cart/cart.state';
import {
  OrderStatusPage,
  POLL_FAST_FOR_MS,
  POLL_FAST_MS,
  POLL_SLOW_MS,
  POLL_STOP_AFTER_MS,
} from './order-status-page';

/** מצב הזמנה לבדיקה בשלב שניתן. */
function status(phase: OrderPhase): OrderStatus {
  return {
    orderNumber: 1001,
    phase,
    createdAt: '2026-12-21T08:00:00Z',
    subtotal: 3990,
    deliveryFee: 150,
    total: 4140,
    installments: phase === 'Paid' ? 6 : null,
    maskedEmail: 'a***@b.co',
    items: [{ name: 'ספה דגם ונציה', options: 'צבע: אפור', quantity: 1, lineTotal: 3990 }],
    discount: 0,
    couponCode: null,
  };
}

describe('OrderStatusPage', () => {
  let fixture: ComponentFixture<OrderStatusPage>;
  let calls: number;
  let respond: () => Observable<OrderStatus>;
  let cartRefreshes: number;
  const el = () => fixture.nativeElement as HTMLElement;

  /** פותח את עמוד ההזמנה. */
  async function open(): Promise<void> {
    TestBed.configureTestingModule({
      imports: [OrderStatusPage],
      providers: [
        provideRouter([]),
        { provide: ActivatedRoute, useValue: { paramMap: of(convertToParamMap({ token: 'abc' })) } },
        { provide: CartState, useValue: { refresh: () => cartRefreshes++ } },
        {
          provide: OrdersApiService,
          useValue: {
            getStatus: () => {
              calls++;
              return respond();
            },
          },
        },
      ],
    });
    fixture = TestBed.createComponent(OrderStatusPage);
    // With fake timers whenStable would wait for ever; detectChanges also runs the after-render load.
    fixture.detectChanges();
    await Promise.resolve();
    fixture.detectChanges();
  }

  beforeEach(() => {
    calls = 0;
    cartRefreshes = 0;
    respond = () => of(status('Processing'));
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout', 'Date'] });
  });

  afterEach(() => vi.useRealTimers());

  it('asks again while the payment is being confirmed, and says thank you once paid', async () => {
    await open();
    expect(el().querySelector('h1')?.textContent).toBe('ההזמנה בעיבוד');
    expect(calls).toBe(1);

    respond = () => of(status('Paid'));
    vi.advanceTimersByTime(POLL_FAST_MS);
    fixture.detectChanges();

    expect(calls).toBe(2);
    expect(el().querySelector('h1')?.textContent).toBe('תודה, ההזמנה שולמה!');
    expect(el().textContent).toContain('6 תשלומים');
    expect(cartRefreshes).toBe(1);
    vi.advanceTimersByTime(POLL_FAST_MS * 5);
    expect(calls).toBe(2);
  });

  it('stops asking when the order was cancelled', async () => {
    respond = () => of(status('Cancelled'));

    await open();
    vi.advanceTimersByTime(POLL_FAST_MS * 3);

    expect(el().querySelector('h1')?.textContent).toBe('ההזמנה בוטלה');
    expect(calls).toBe(1);
  });

  it('shows "not found" for an unknown or old link', async () => {
    respond = () => throwError(() => new ApiError(404, 'ההזמנה לא נמצאה.', null, {}, null, null));

    await open();

    expect(el().querySelector('app-not-found-page')).not.toBeNull();
  });

  it('keeps showing the order and tries again when one answer fails', async () => {
    await open();
    respond = () => throwError(() => new ApiError(0, 'אין חיבור', null, {}, null, null));
    vi.advanceTimersByTime(POLL_FAST_MS);
    fixture.detectChanges();

    expect(el().querySelector('h1')?.textContent).toBe('ההזמנה בעיבוד');
    vi.advanceTimersByTime(POLL_FAST_MS);
    expect(calls).toBe(3);
  });

  it('sends no referrer and is not indexed, and stops asking when left', async () => {
    await open();
    const meta = TestBed.inject(Meta);
    expect(meta.getTag('name="referrer"')?.content).toBe('no-referrer');
    expect(meta.getTag('name="robots"')?.content).toBe('noindex');

    fixture.destroy();
    vi.advanceTimersByTime(POLL_FAST_MS * 3);

    expect(calls).toBe(1);
    expect(meta.getTag('name="referrer"')).toBeNull();
  });

  it('asks less often after two minutes, and stops after half an hour with a refresh button', async () => {
    await open();
    vi.advanceTimersByTime(POLL_FAST_FOR_MS);
    const atTwoMinutes = calls;

    vi.advanceTimersByTime(POLL_SLOW_MS - 1);
    expect(calls).toBe(atTwoMinutes);
    vi.advanceTimersByTime(1);
    expect(calls).toBe(atTwoMinutes + 1);

    vi.advanceTimersByTime(POLL_STOP_AFTER_MS);
    const atStop = calls;
    vi.advanceTimersByTime(POLL_SLOW_MS * 4);
    fixture.detectChanges();
    expect(calls).toBe(atStop);
    expect(el().querySelector('.status button')?.textContent?.trim()).toBe('רענון');
  });

  it('does not ask from a hidden tab, and asks again when it becomes visible', async () => {
    await open();
    const hidden = vi.spyOn(document, 'hidden', 'get').mockReturnValue(true);
    vi.advanceTimersByTime(POLL_FAST_MS);
    const whileHidden = calls;
    vi.advanceTimersByTime(POLL_FAST_MS * 5);
    expect(calls).toBe(whileHidden);

    hidden.mockReturnValue(false);
    document.dispatchEvent(new Event('visibilitychange'));

    expect(calls).toBe(whileHidden + 1);
    hidden.mockRestore();
  });
});
