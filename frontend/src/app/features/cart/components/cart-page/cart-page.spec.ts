import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Observable, of, throwError } from 'rxjs';
import { Cart } from '../../../../models/cart.model';
import { CartApiService } from '../../../../services/cart-api.service';
import { cartLine, cartOf } from '../../cart.fixtures';
import { CartPage } from './cart-page';

describe('CartPage', () => {
  let fixture: ComponentFixture<CartPage>;
  let loads: number;
  let getCart: () => Observable<Cart>;
  const el = () => fixture.nativeElement as HTMLElement;

  /** פותח את העמוד ומחכה לטעינת הסל בדפדפן. */
  async function open(): Promise<void> {
    fixture = TestBed.createComponent(CartPage);
    await fixture.whenStable();
  }

  beforeEach(() => {
    loads = 0;
    getCart = () => of(cartOf([cartLine(), cartLine({ id: 2, quantity: 2 })]));
    TestBed.configureTestingModule({
      imports: [CartPage],
      providers: [
        provideRouter([]),
        {
          provide: CartApiService,
          useValue: {
            getCart: () => {
              loads++;
              return getCart();
            },
          },
        },
      ],
    });
  });

  it('loads the cart on entry and shows its lines and summary', async () => {
    await open();

    expect(loads).toBe(1);
    expect(el().querySelector('h1')?.textContent).toContain('3 מוצרים');
    expect(el().querySelectorAll('app-cart-line').length).toBe(2);
    expect(el().querySelector('app-cart-summary')).not.toBeNull();
  });

  it('shows an empty cart with links onward', async () => {
    getCart = () => of(cartOf([]));

    await open();

    expect(el().textContent).toContain('הסל שלך ריק כרגע.');
  });

  it('offers to try again when the cart could not be loaded', async () => {
    getCart = () => throwError(() => new Error('down'));
    await open();
    expect(el().querySelector('[role="alert"]')?.textContent).toContain('לא הצלחנו לטעון את הסל');

    getCart = () => of(cartOf([cartLine()]));
    el().querySelector<HTMLButtonElement>('[role="alert"] button')!.click();
    await fixture.whenStable();

    expect(el().querySelectorAll('app-cart-line').length).toBe(1);
  });
});
