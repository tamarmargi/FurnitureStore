import { CUSTOM_ELEMENTS_SCHEMA, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router, RouterOutlet } from '@angular/router';
import { App } from './app';
import { AuthService } from './core/auth.service';
import { LayoutState } from './core/layout/layout.state';
import { LoadingService } from './core/loading.service';
import { CartState } from './features/cart/cart.state';

/**
 * The shell's choice between the site's chrome and the admin area (D58). The child components are left as plain
 * elements (they have tests of their own).
 */
describe('App', () => {
  /** פותח את המעטפת בכתובת הנתונה. */
  async function openAt(url: string): Promise<HTMLElement> {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([{ path: '**', children: [] }]),
        { provide: LayoutState, useValue: { site: signal(null), menu: signal([]) } },
        {
          provide: CartState,
          useValue: { summary: signal(null), refresh: () => {}, openDrawer: () => {} },
        },
        {
          provide: AuthService,
          useValue: { isSignedIn: signal(false), currentUser: signal(null), ensureLoaded: () => {} },
        },
        { provide: LoadingService, useValue: { isLoading: signal(false) } },
      ],
    });
    TestBed.overrideComponent(App, {
      set: { imports: [RouterOutlet], schemas: [CUSTOM_ELEMENTS_SCHEMA] },
    });
    const fixture = TestBed.createComponent(App);
    await TestBed.inject(Router).navigateByUrl(url);
    await fixture.whenStable();
    return fixture.nativeElement as HTMLElement;
  }

  it('shows the site header, menu, footer and cart on a site page, with the content as the main landmark', async () => {
    const el = await openAt('/category/bedroom');

    for (const tag of ['app-top-bar', 'app-site-header', 'app-main-nav', 'app-site-footer', 'app-mini-cart']) {
      expect(el.querySelector(tag)).not.toBeNull();
    }
    expect(el.querySelector('#main')?.getAttribute('role')).toBe('main');
  });

  it('leaves the site chrome out of the admin area, which has its own main landmark', async () => {
    const el = await openAt('/admin/orders');

    for (const tag of ['app-top-bar', 'app-site-header', 'app-main-nav', 'app-site-footer', 'app-mini-cart']) {
      expect(el.querySelector(tag)).toBeNull();
    }
    expect(el.querySelector('#main')?.hasAttribute('role')).toBe(false);
    expect(el.querySelector('app-toast')).not.toBeNull();
  });
});
