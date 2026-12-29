import { signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { provideRouter, Router } from '@angular/router';
import { Observable, of, Subject, throwError } from 'rxjs';
import { ApiError } from '../../../../core/api-error';
import { LayoutState } from '../../../../core/layout/layout.state';
import { AuthService } from '../../../../core/auth.service';
import { Cart } from '../../../../models/cart.model';
import { AccountProfile, Checkout, CreateOrderRequest } from '../../../../models/order.model';
import { AccountApiService } from '../../../../services/account-api.service';
import { CartApiService } from '../../../../services/cart-api.service';
import { OrdersApiService } from '../../../../services/orders-api.service';
import { cartLine, cartOf } from '../../../cart/cart.fixtures';
import { CartState } from '../../../cart/cart.state';
import { PaymentStep } from '../payment-step/payment-step';
import { CheckoutPage } from './checkout-page';

const CHECKOUT: Checkout = {
  orderNumber: 1001,
  publicToken: '11111111-2222-3333-4444-555555555555',
  total: 4140,
  payment: { frameUrl: null, maxInstallments: 12 },
};

describe('CheckoutPage', () => {
  let fixture: ComponentFixture<CheckoutPage>;
  let requests: CreateOrderRequest[];
  let respond: () => Observable<Checkout>;
  let serverCart: Cart;
  let profile: () => Observable<AccountProfile>;
  let orderPhase: 'Processing' | 'Paid' | 'Cancelled';
  const signedIn = signal(false);
  /** The content pages that have content (D73). */
  const pages = signal<string[]>([]);
  const el = () => fixture.nativeElement as HTMLElement;
  const input = (id: string) => el().querySelector<HTMLInputElement>(`#${id}`)!;
  const errors = () => [...el().querySelectorAll('form .error')].map((e) => e.textContent?.trim());

  /** פותח את הקופה ומחכה לטעינת הסל. */
  async function open(): Promise<void> {
    TestBed.configureTestingModule({
      imports: [CheckoutPage],
      providers: [
        provideRouter([]),
        { provide: CartApiService, useValue: { getCart: () => of(serverCart) } },
        {
          provide: OrdersApiService,
          useValue: {
            create: (r: CreateOrderRequest) => {
              requests.push(r);
              return respond();
            },
            getStatus: () => of({ phase: orderPhase }),
          },
        },
        { provide: AccountApiService, useValue: { profile: () => profile() } },
        { provide: AuthService, useValue: { isSignedIn: signedIn, known: signal(true) } },
        {
          provide: LayoutState,
          useValue: { pageLink: (slug: string) => (pages().includes(slug) ? `/page/${slug}` : null) },
        },
      ],
    });
    fixture = TestBed.createComponent(CheckoutPage);
    await fixture.whenStable();
  }

  /** ממלא שדה כמו הקלדה. */
  function type(id: string, value: string): void {
    input(id).value = value;
    input(id).dispatchEvent(new Event('input'));
  }

  /** ממלא את כל השדות שחובה ומסמן את התקנון. */
  function fillRequired(): void {
    type('co-first', ' ישראל ');
    type('co-last', 'ישראלי');
    type('co-phone', '050-1234567');
    type('co-email', 'a@b.co');
    type('co-city', 'בית שמש');
    type('co-street', 'הגפן 1');
    el().querySelector<HTMLInputElement>('input[type="checkbox"]')!.click();
  }

  /** שולח את הטופס ומחכה לעדכון המסך. */
  async function submit(): Promise<void> {
    el().querySelector('main form, form.form')!.dispatchEvent(new Event('submit', { cancelable: true }));
    await fixture.whenStable();
  }

  beforeEach(() => {
    sessionStorage.clear();
    requests = [];
    respond = () => of(CHECKOUT);
    serverCart = cartOf([cartLine()]);
    profile = () => throwError(() => new Error('not signed in'));
    signedIn.set(false);
    orderPhase = 'Processing';
  });

  it('shows the order summary and asks for what is missing', async () => {
    await open();

    expect(el().querySelector('.summary')?.textContent).toContain('ספה דגם ונציה');
    await submit();

    expect(errors()).toEqual([
      'יש להזין שם פרטי.',
      'יש להזין שם משפחה.',
      'יש להזין טלפון נייד.',
      'יש להזין כתובת מייל.',
      'יש להזין עיר.',
      'יש להזין רחוב ומספר.',
      'יש לאשר את התקנון ומדיניות הביטולים.',
    ]);
    expect(requests).toEqual([]);
  });

  it('sends the details without any amount, then shows the payment step and forgets the draft', async () => {
    await open();
    fillRequired();
    el().querySelector<HTMLInputElement>('input[type="radio"]')!.click();

    await submit();

    expect(requests).toEqual([
      {
        firstName: 'ישראל',
        lastName: 'ישראלי',
        phone: '050-1234567',
        email: 'a@b.co',
        city: 'בית שמש',
        street: 'הגפן 1',
        floor: null,
        hasElevator: true,
        deliveryNotes: null,
        acceptTerms: true,
      },
    ]);
    expect(el().querySelector('app-payment-step')?.textContent).toContain('1001');
    expect(sessionStorage.getItem('checkout-draft')).toBeNull();
  });

  it('brings back what was typed in this tab', async () => {
    sessionStorage.setItem('checkout-draft', JSON.stringify({ firstName: 'שרה', city: 'ירושלים' }));

    await open();

    expect(input('co-first').value).toBe('שרה');
    expect(input('co-city').value).toBe('ירושלים');
  });

  it('fills the empty details from the account, but never mixes its address with a typed one', async () => {
    sessionStorage.setItem('checkout-draft', JSON.stringify({ city: 'ירושלים', hasElevator: false }));
    profile = () =>
      of({
        fullName: 'רחל בת שבע',
        email: 'r@b.co',
        phone: '0521234567',
        address: { city: 'בני ברק', street: 'רבי עקיבא 5', floor: '3', hasElevator: true, notes: null },
      });
    signedIn.set(true);

    await open();

    expect(input('co-first').value).toBe('רחל');
    expect(input('co-last').value).toBe('בת שבע');
    expect(input('co-city').value).toBe('ירושלים');
    expect(input('co-street').value).toBe('');
    expect(el().querySelectorAll<HTMLInputElement>('input[type="radio"]')[1].checked).toBe(true);
  });

  it('fills the whole saved address when none was typed, without saving the account details as a draft', async () => {
    profile = () =>
      of({
        fullName: 'רחל כהן',
        email: 'r@b.co',
        phone: null,
        address: { city: 'בני ברק', street: 'רבי עקיבא 5', floor: '3', hasElevator: true, notes: null },
      });
    signedIn.set(true);

    await open();
    // Longer than the draft's 300 ms wait, so a save would have happened by now.
    await new Promise((resolve) => setTimeout(resolve, 400));

    expect(input('co-city').value).toBe('בני ברק');
    expect(input('co-street').value).toBe('רבי עקיבא 5');
    expect(input('co-floor').value).toBe('3');
    expect(sessionStorage.getItem('checkout-draft')).toBeNull();
  });

  it('shows the server message per field', async () => {
    await open();
    fillRequired();
    respond = () =>
      throwError(() => new ApiError(400, 'שגיאה', null, { Phone: ['יש להזין מספר טלפון תקין.'] }, null, null));

    await submit();

    expect(errors()).toContain('יש להזין מספר טלפון תקין.');
    expect(input('co-phone').getAttribute('aria-invalid')).toBe('true');
  });

  it('shows the updated cart when it changed (409), and blocks until it is checked', async () => {
    await open();
    fillRequired();
    const changed = cartOf([cartLine({ issue: 'OutOfStock', issueMessage: 'אזל' })]);
    respond = () =>
      throwError(
        () => new ApiError(409, 'יש בסל פריט שאינו זמין.', null, {}, null, { cart: changed }),
      );

    await submit();

    expect(TestBed.inject(CartState).cart()).toEqual(changed);
    expect(el().querySelector('.form-error')?.textContent).toContain('יש בסל פריט שאינו זמין.');
    expect(el().querySelector<HTMLButtonElement>('button[type="submit"]')!.disabled).toBe(true);
  });

  it('says the cart is empty instead of showing the form', async () => {
    serverCart = cartOf([]);

    await open();

    expect(el().textContent).toContain('הסל ריק');
    expect(el().querySelector('form')).toBeNull();
  });

  it('sends once even when the button is pressed twice', async () => {
    await open();
    fillRequired();
    const pending = new Subject<Checkout>();
    respond = () => pending;

    await submit();
    await submit();

    expect(requests.length).toBe(1);
  });

  it('waits until the customer checked a cart that was merged with the account (409)', async () => {
    await open();
    fillRequired();
    const merged = cartOf([cartLine(), cartLine({ id: 2, productName: 'שולחן' })]);
    respond = () =>
      throwError(() => new ApiError(409, 'הסל עודכן עם פריטים שהיו שמורים בחשבון שלך.', null, {}, null, { cart: merged }));

    await submit();
    const button = () => el().querySelector<HTMLButtonElement>('button[type="submit"]')!;
    expect(button().disabled).toBe(true);

    respond = () => of(CHECKOUT);
    [...el().querySelectorAll<HTMLButtonElement>('.form-error button')][0].click();
    await fixture.whenStable();
    expect(button().disabled).toBe(false);
  });

  it('says so when the locked total differs from the one shown', async () => {
    await open();
    fillRequired();
    respond = () => of({ ...CHECKOUT, total: CHECKOUT.total + 100 });

    await submit();

    expect(el().querySelector('app-payment-step')?.textContent).toContain('הסכום עודכן');
  });

  it('shows the order waiting for payment again after a reload', async () => {
    sessionStorage.setItem(
      'checkout-order',
      JSON.stringify({ checkout: CHECKOUT, cartKey: '1x1' }),
    );

    await open();

    expect(el().querySelector('app-payment-step')?.textContent).toContain('1001');
  });

  it('keeps a payment window opened by a retry, and goes to the order page after a successful payment', async () => {
    sessionStorage.setItem('checkout-order', JSON.stringify({ checkout: CHECKOUT, cartKey: '1x1' }));
    await open();
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    const step = fixture.debugElement.query(By.directive(PaymentStep)).componentInstance as PaymentStep;
    const frameUrl = 'https://www.matara.pro/nedarimplus/iframe/v3/?TransactionId=5&Key=k';

    step.opened.emit({ frameUrl, maxInstallments: 12 });
    expect(JSON.parse(sessionStorage.getItem('checkout-order')!).checkout.payment.frameUrl).toBe(frameUrl);

    step.paid.emit();
    expect(navigate).toHaveBeenCalledWith(['/order', CHECKOUT.publicToken]);
    expect(sessionStorage.getItem('checkout-order')).toBeNull();
  });

  it('goes back to the details when the order was paid or cancelled meanwhile', async () => {
    sessionStorage.setItem('checkout-order', JSON.stringify({ checkout: CHECKOUT, cartKey: '1x1' }));
    orderPhase = 'Cancelled';

    await open();

    expect(el().querySelector('app-payment-step')).toBeNull();
    expect(sessionStorage.getItem('checkout-order')).toBeNull();
  });

  it('goes back to the details when the cart changed after the order was made', async () => {
    sessionStorage.setItem('checkout-order', JSON.stringify({ checkout: CHECKOUT, cartKey: '1x1' }));
    serverCart = cartOf([cartLine({ quantity: 2 })]);

    await open();

    expect(el().querySelector('app-payment-step')).toBeNull();
    expect(el().querySelector('.form-error')?.textContent).toContain('הסל השתנה');
  });

  it('links to the terms and the cancellation policy only when those pages have content (D73)', async () => {
    pages.set([]);
    await open();
    const consent = () => el().querySelector('label:has([formcontrolname="acceptTerms"])')!;
    expect(consent().textContent).toContain('התקנון');
    expect(consent().textContent).toContain('מדיניות הביטולים');
    expect(consent().querySelectorAll('a').length).toBe(0);

    pages.set(['terms', 'shipping-returns']);
    await fixture.whenStable();
    expect([...consent().querySelectorAll('a')].map((a) => a.getAttribute('href'))).toEqual([
      '/page/terms',
      '/page/shipping-returns',
    ]);
  });
});
