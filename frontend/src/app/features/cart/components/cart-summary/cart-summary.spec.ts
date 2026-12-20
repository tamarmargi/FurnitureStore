import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { cartLine, cartOf } from '../../cart.fixtures';
import { CartSummary } from './cart-summary';

describe('CartSummary', () => {
  let fixture: ComponentFixture<CartSummary>;
  let navigated: string[];
  const el = () => fixture.nativeElement as HTMLElement;
  const checkout = () => el().querySelector<HTMLAnchorElement>('a.go')!;

  beforeEach(async () => {
    TestBed.configureTestingModule({ imports: [CartSummary], providers: [provideRouter([])] });
    navigated = [];
    vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockImplementation(async (url) => {
      navigated.push(String(url));
      return true;
    });
    fixture = TestBed.createComponent(CartSummary);
    fixture.componentRef.setInput('cart', cartOf([cartLine({ lineTotal: 3990, deliveryFee: 150 })]));
    await fixture.whenStable();
  });

  it('shows 12 installments rounded up to a whole shekel', () => {
    // 4,140 ÷ 12 = 345 exactly; 4,141 ÷ 12 = 345.08 → 346.
    expect(el().querySelector('.installments')?.textContent).toContain('345');
  });

  it('rounds an installment up', async () => {
    fixture.componentRef.setInput('cart', cartOf([cartLine({ lineTotal: 3991, deliveryFee: 150 })]));
    await fixture.whenStable();

    expect(el().querySelector('.installments')?.textContent).toContain('346');
  });

  it('goes to checkout when nothing blocks it', () => {
    checkout().click();

    expect(navigated).toEqual(['/checkout']);
  });

  it('stays a focusable link but does nothing while a change is being saved', async () => {
    fixture.componentRef.setInput('busy', true);
    await fixture.whenStable();

    checkout().click();

    expect(checkout().getAttribute('href')).toBeNull();
    expect(checkout().tabIndex).toBe(0);
    expect(checkout().getAttribute('aria-disabled')).toBe('true');
    expect(navigated).toEqual([]);
  });

  it('is blocked with a reason while a line has a problem', async () => {
    fixture.componentRef.setInput(
      'cart',
      cartOf([cartLine({ issue: 'OutOfStock', issueMessage: 'אזל' })]),
    );
    await fixture.whenStable();

    checkout().click();

    const note = el().querySelector('.blocked-note')!;
    expect(note.textContent).toContain('יש לטפל בפריטים');
    expect(checkout().getAttribute('aria-describedby')).toBe(note.id);
    expect(navigated).toEqual([]);
  });

  it('links to the cart page only in the side window', async () => {
    expect(el().textContent).not.toContain('לסל הקניות');

    fixture.componentRef.setInput('compact', true);
    await fixture.whenStable();

    expect(el().textContent).toContain('לסל הקניות');
  });
});
