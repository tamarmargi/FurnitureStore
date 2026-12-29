import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Observable, of, throwError } from 'rxjs';
import { ApiError } from '../../../../core/api-error';
import { Checkout, PaymentRequest } from '../../../../models/order.model';
import { OrdersApiService } from '../../../../services/orders-api.service';
import { NEDARIM_ORIGIN, PaymentStep } from './payment-step';

const FRAME = `${NEDARIM_ORIGIN}/nedarimplus/iframe/v3/?language=he&TransactionId=55&Key=abc&MaxPayments=12`;
const CHECKOUT: Checkout = {
  orderNumber: 1001,
  publicToken: 'abc',
  total: 4141,
  payment: { frameUrl: FRAME, maxInstallments: 12 },
};

describe('PaymentStep', () => {
  let fixture: ComponentFixture<PaymentStep>;
  let events: string[];
  let openPayment: () => Observable<PaymentRequest>;
  const el = () => fixture.nativeElement as HTMLElement;
  const frame = () => el().querySelector<HTMLIFrameElement>('iframe');

  /** פותח את שלב התשלום עם ההזמנה. */
  async function open(checkout: Checkout = CHECKOUT): Promise<void> {
    TestBed.configureTestingModule({
      imports: [PaymentStep],
      providers: [
        provideRouter([]),
        {
          provide: OrdersApiService,
          useValue: {
            openPayment: (token: string) => {
              events.push(`open ${token}`);
              return openPayment();
            },
          },
        },
      ],
    });
    fixture = TestBed.createComponent(PaymentStep);
    fixture.componentRef.setInput('checkout', checkout);
    fixture.componentInstance.back.subscribe(() => events.push('back'));
    fixture.componentInstance.paid.subscribe(() => events.push('paid'));
    fixture.componentInstance.opened.subscribe((p) => events.push(`opened ${p.frameUrl}`));
    await fixture.whenStable();
  }

  /** הודעה כאילו נשלחה מחלון התשלום (או מכתובת/חלון אחרים). */
  async function message(data: unknown, origin = NEDARIM_ORIGIN, source: unknown = frame()?.contentWindow): Promise<void> {
    window.dispatchEvent(new MessageEvent('message', { data, origin, source: source as Window }));
    await fixture.whenStable();
  }

  beforeEach(() => {
    events = [];
    openPayment = () => of({ frameUrl: FRAME, maxInstallments: 12 });
  });

  it('shows the order number, the locked total and 12 installments rounded up', async () => {
    await open();
    expect(el().textContent).toContain('1001');
    // 4,141 ÷ 12 = 345.08 → 346.
    expect(el().querySelector('.amount')?.textContent).toContain('346');
    expect(el().querySelector<HTMLAnchorElement>('.note a')?.getAttribute('href')).toBe('/order/abc');
  });

  it('loads the Nedarim Plus window with payments allowed, and only that address', async () => {
    await open();
    expect(frame()?.getAttribute('src')).toBe(FRAME);
    expect(frame()?.getAttribute('allow')).toBe('payment');
    expect(frame()?.getAttribute('title')).toContain('נדרים פלוס');

    fixture.destroy();
    TestBed.resetTestingModule();
    await open({ ...CHECKOUT, payment: { frameUrl: 'https://evil.example/pay', maxInstallments: 12 } });
    expect(frame()).toBeNull();
    expect(el().textContent).toContain('לא הצלחנו לפתוח את טופס התשלום');
  });

  it('follows the window height, "חזרה" and a successful result, ignoring other origins and windows', async () => {
    await open();
    expect(el().querySelector('.wait')).not.toBeNull();

    await message({ Name: 'Height', Value: '612' });
    expect(frame()?.style.height).toBe('627px');
    expect(el().querySelector('.wait')).toBeNull();

    await message({ Name: 'TransactionResponse', Value: { Status: 'OK' } }, 'https://evil.example');
    await message({ Name: 'TransactionResponse', Value: { Status: 'OK' } }, NEDARIM_ORIGIN, window);
    await message({ Name: 'TransactionResponse', Value: { Status: 'Error', Message: 'סורב' } });
    expect(events).toEqual([]);

    await message({ Name: 'Back' });
    await message({ Name: 'TransactionResponse', Value: { Status: 'OK', ID: '9' } });
    expect(events).toEqual(['back', 'paid']);
    expect(el().querySelector('.confirming')?.textContent).toContain('מאשרים את ההזמנה');
  });

  it('opens the payment again when Nedarim Plus was not available, and shows why it still cannot', async () => {
    await open({ ...CHECKOUT, payment: { frameUrl: null, maxInstallments: 12 } });
    expect(frame()).toBeNull();

    openPayment = () => throwError(() => new ApiError(503, 'התשלום לא זמין כרגע. נסו שוב בעוד כמה דקות.', null, {}, null, null));
    el().querySelector<HTMLButtonElement>('.unavailable button')!.click();
    await fixture.whenStable();
    expect(el().querySelector('.unavailable .error')?.textContent).toContain('לא זמין כרגע');

    openPayment = () => of({ frameUrl: FRAME, maxInstallments: 12 });
    el().querySelector<HTMLButtonElement>('.unavailable button')!.click();
    await fixture.whenStable();
    expect(events).toEqual(['open abc', 'open abc', `opened ${FRAME}`]);
    expect(frame()?.getAttribute('src')).toBe(FRAME);
  });

  it('says when the total changed, and goes back to the details on request', async () => {
    await open();
    expect(el().querySelector('.changed')).toBeNull();
    fixture.componentRef.setInput('priceChanged', true);
    await fixture.whenStable();
    expect(el().querySelector('.changed')?.textContent).toContain('הסכום עודכן');

    el().querySelector<HTMLButtonElement>('.back')!.click();
    expect(events).toEqual(['back']);
  });
});
