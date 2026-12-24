import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { SiteHeader } from './site-header';

describe('SiteHeader', () => {
  let fixture: ComponentFixture<SiteHeader>;
  let opened: number;
  let navigations: number;
  const cart = () => (fixture.nativeElement as HTMLElement).querySelector<HTMLAnchorElement>('a.cart')!;

  /** לוחץ על אייקון הסל ומחזיר אם הדפדפן היה ממשיך לקישור. */
  function clickCart(init: MouseEventInit = {}): boolean {
    return cart().dispatchEvent(
      new MouseEvent('click', { bubbles: true, cancelable: true, button: 0, ...init }),
    );
  }

  beforeEach(async () => {
    TestBed.configureTestingModule({
      imports: [SiteHeader],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    navigations = 0;
    TestBed.inject(Router).events.subscribe(() => navigations++);
    fixture = TestBed.createComponent(SiteHeader);
    fixture.componentRef.setInput('storeName', 'פיניש');
    fixture.componentRef.setInput('cartCount', 2);
    fixture.componentRef.setInput('cartTotal', 4000);
    opened = 0;
    fixture.componentInstance.openCart.subscribe(() => opened++);
    await fixture.whenStable();
  });

  it('opens the side window on a plain click, without leaving the page', () => {
    const followed = clickCart();

    expect(opened).toBe(1);
    expect(followed).toBe(false);
    expect(navigations).toBe(0);
  });

  it('follows the link to the cart page with Ctrl (new tab)', () => {
    const followed = clickCart({ ctrlKey: true });

    expect(opened).toBe(0);
    expect(followed).toBe(true);
    expect(cart().getAttribute('href')).toBe('/cart');
  });

  it('says how many items are in the cart', () => {
    expect(cart().getAttribute('aria-label')).toBe('סל הקניות, 2 פריטים');
  });

  it('is the site banner, and its links keep their names when only the icons show (IS 5568)', async () => {
    fixture.componentRef.setInput('isAdmin', true);
    await fixture.whenStable();
    const host = fixture.nativeElement as HTMLElement;

    expect(host.getAttribute('role')).toBe('banner');
    expect(host.querySelector('a.account .label')?.textContent?.trim()).toBe('התחברות');
    expect(host.querySelector('a.admin .label')?.textContent?.trim()).toBe('ממשק ניהול');
  });
});
