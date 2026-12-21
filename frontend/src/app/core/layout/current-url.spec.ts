import { TestBed } from '@angular/core/testing';
import { NavigationEnd, Router } from '@angular/router';
import { Subject } from 'rxjs';
import { injectLoginReturn } from './current-url';

describe('injectLoginReturn', () => {
  const events = new Subject<unknown>();

  /** יוצר את ה-signal בעמוד שניתן. */
  function at(url: string) {
    TestBed.configureTestingModule({
      providers: [{ provide: Router, useValue: { events, url } }],
    });
    return TestBed.runInInjectionContext(() => injectLoginReturn());
  }

  it('returns to the page the visitor is on, and follows later pages', () => {
    const value = at('/category/sofas?sort=price');
    expect(value()).toEqual({ returnUrl: '/category/sofas?sort=price' });

    events.next(new NavigationEnd(1, '/checkout', '/checkout'));
    expect(value()).toEqual({ returnUrl: '/checkout' });
  });

  it('adds nothing on the home page, the account pages, or the order page with its secret token', () => {
    const value = at('/');
    expect(value()).toBeNull();

    events.next(new NavigationEnd(1, '/account/login', '/account/login'));
    expect(value()).toBeNull();

    events.next(new NavigationEnd(2, '/order/abc', '/order/abc'));
    expect(value()).toBeNull();
  });
});
