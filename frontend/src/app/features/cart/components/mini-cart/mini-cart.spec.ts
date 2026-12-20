import { Component } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Observable, of, throwError } from 'rxjs';
import { Cart } from '../../../../models/cart.model';
import { CartApiService } from '../../../../services/cart-api.service';
import { cartLine, cartOf } from '../../cart.fixtures';
import { CartState } from '../../cart.state';
import { MiniCart } from './mini-cart';

/** A page for any link followed in the tests. */
@Component({ template: '' })
class Blank {}

describe('MiniCart', () => {
  let fixture: ComponentFixture<MiniCart>;
  let state: CartState;
  const el = () => fixture.nativeElement as HTMLElement;
  const dialog = () => el().querySelector('dialog')!;

  const original = {
    showModal: HTMLDialogElement.prototype.showModal,
    close: HTMLDialogElement.prototype.close,
  };
  let getCart: () => Observable<Cart>;

  beforeEach(async () => {
    // jsdom has no showModal/close: a minimal stand-in that toggles "open" and fires "close".
    HTMLDialogElement.prototype.showModal = function (this: HTMLDialogElement) {
      this.open = true;
    };
    HTMLDialogElement.prototype.close = function (this: HTMLDialogElement) {
      this.open = false;
      this.dispatchEvent(new Event('close'));
    };
    getCart = () => throwError(() => new Error('down'));
    TestBed.configureTestingModule({
      imports: [MiniCart],
      providers: [
        provideRouter([{ path: '**', component: Blank }]),
        { provide: CartApiService, useValue: { getCart: () => getCart() } },
      ],
    });
    state = TestBed.inject(CartState);
    fixture = TestBed.createComponent(MiniCart);
    await fixture.whenStable();
  });

  afterEach(() => Object.assign(HTMLDialogElement.prototype, original));

  it('opens when the cart asks for it, and says when a product was just added', async () => {
    state.update(cartOf([cartLine()]));
    state.openDrawer(true);
    await fixture.whenStable();

    expect(dialog().open).toBe(true);
    expect(el().querySelector('h2')?.textContent).toContain('נוסף לסל');
    expect(el().querySelectorAll('app-cart-line').length).toBe(1);
  });

  it('closes on the backdrop but not on its content', async () => {
    state.update(cartOf([cartLine()]));
    state.openDrawer();
    await fixture.whenStable();

    el().querySelector<HTMLElement>('.panel')!.click();
    expect(state.drawerOpen()).toBe(true);

    dialog().click();
    await fixture.whenStable();
    expect(state.drawerOpen()).toBe(false);
    expect(dialog().open).toBe(false);
  });

  it('closes when a link inside it is followed', async () => {
    state.update(cartOf([cartLine()]));
    state.openDrawer();
    await fixture.whenStable();

    el().querySelector<HTMLAnchorElement>('a.name')!.click();
    await fixture.whenStable();

    expect(state.drawerOpen()).toBe(false);
  });

  it('stays open when the blocked "להמשך הזמנה" is clicked', async () => {
    state.update(cartOf([cartLine({ issue: 'OutOfStock', issueMessage: 'אזל' })]));
    state.openDrawer();
    await fixture.whenStable();

    el().querySelector<HTMLAnchorElement>('a.go')!.click();

    expect(state.drawerOpen()).toBe(true);
  });

  it('shows an empty cart', async () => {
    state.update(cartOf([]));
    state.openDrawer();
    await fixture.whenStable();

    expect(el().querySelector('.empty')?.textContent).toContain('הסל ריק.');
  });

  it('offers to try again when the cart could not be loaded', async () => {
    state.openDrawer();
    await fixture.whenStable();
    expect(el().textContent).toContain('לא הצלחנו לטעון את הסל.');

    getCart = () => of(cartOf([cartLine()]));
    el().querySelector<HTMLButtonElement>('.empty button')!.click();
    await fixture.whenStable();

    expect(el().querySelectorAll('app-cart-line').length).toBe(1);
  });

  it('is named by its heading', () => {
    expect(dialog().getAttribute('aria-labelledby')).toBe('mini-cart-title');
    expect(el().querySelector('#mini-cart-title')).not.toBeNull();
  });
});
