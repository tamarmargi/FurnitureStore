import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Checkout } from '../../../../models/order.model';
import { PaymentStep } from './payment-step';

const CHECKOUT: Checkout = {
  orderNumber: 1001,
  publicToken: 'abc',
  total: 4141,
  payment: { amount: 4141, param1: '1001', param2: 'x', maxInstallments: 12 },
};

describe('PaymentStep', () => {
  let fixture: ComponentFixture<PaymentStep>;
  let backs: number;
  const el = () => fixture.nativeElement as HTMLElement;

  beforeEach(async () => {
    TestBed.configureTestingModule({ imports: [PaymentStep], providers: [provideRouter([])] });
    fixture = TestBed.createComponent(PaymentStep);
    fixture.componentRef.setInput('checkout', CHECKOUT);
    backs = 0;
    fixture.componentInstance.back.subscribe(() => backs++);
    await fixture.whenStable();
  });

  it('shows the order number, the locked total and 12 installments rounded up', () => {
    expect(el().textContent).toContain('1001');
    // 4,141 ÷ 12 = 345.08 → 346.
    expect(el().querySelector('.amount')?.textContent).toContain('346');
    expect(el().querySelector<HTMLAnchorElement>('.note a')?.getAttribute('href')).toBe('/order/abc');
  });

  it('says when the total changed, and goes back to the details on request', async () => {
    expect(el().querySelector('.changed')).toBeNull();
    fixture.componentRef.setInput('priceChanged', true);
    await fixture.whenStable();
    expect(el().querySelector('.changed')?.textContent).toContain('הסכום עודכן');

    el().querySelector<HTMLButtonElement>('.back')!.click();
    expect(backs).toBe(1);
  });
});
