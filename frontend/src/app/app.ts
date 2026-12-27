import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  computed,
  DestroyRef,
  ElementRef,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterOutlet } from '@angular/router';
import { filter, map, skip } from 'rxjs';
import { AuthService } from './core/auth.service';
import { LoadingBar } from './core/layout/loading-bar/loading-bar';
import { currentPath, isAdminPath } from './core/layout/current-url';
import { DEFAULT_STORE_NAME, LayoutState } from './core/layout/layout.state';
import { MainNav } from './core/layout/main-nav/main-nav';
import { MobileMenu } from './core/layout/mobile-menu/mobile-menu';
import { SiteFooter } from './core/layout/site-footer/site-footer';
import { SiteHeader } from './core/layout/site-header/site-header';
import { TopBar } from './core/layout/top-bar/top-bar';
import { LoadingService } from './core/loading.service';
import { Toast } from './core/toast/toast';
import { CartState } from './features/cart/cart.state';
import { MiniCart } from './features/cart/components/mini-cart/mini-cart';
import { ConfirmHost } from './shared/confirm/confirm-host';

/**
 * The site shell: top bar, header, menu, page content and footer (T-20). Public parts are rendered on the server;
 * the cart badge and the sign-in state load in the browser after hydration (D46).
 */
@Component({
  selector: 'app-root',
  imports: [
    RouterOutlet,
    TopBar,
    SiteHeader,
    MainNav,
    MobileMenu,
    SiteFooter,
    LoadingBar,
    MiniCart,
    ConfirmHost,
    Toast,
  ],
  templateUrl: './app.html',
  styleUrl: './app.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class App {
  protected readonly layout = inject(LayoutState);
  protected readonly cart = inject(CartState);
  protected readonly auth = inject(AuthService);
  protected readonly loading = inject(LoadingService);

  protected readonly storeName = computed(
    () => this.layout.site()?.storeName || DEFAULT_STORE_NAME,
  );
  protected readonly mobileMenuOpen = signal(false);
  protected readonly isAdmin = computed(() => this.auth.currentUser()?.isAdmin === true);
  /** The page is in the admin area (/admin...), which has its own shell. */
  protected readonly adminArea = computed(() => isAdminPath(this.url()));
  private readonly url = currentPath();
  private readonly main = viewChild.required<ElementRef<HTMLElement>>('main');

  /** אחרי ה-hydration טוען את הסל ואת המשתמש, ובמעבר לעמוד חדש (לא בשינוי סינון) מעביר את הפוקוס לתוכן הראשי. */
  constructor() {
    afterNextRender(() => {
      this.cart.refresh();
      this.auth.ensureLoaded();
    });

    // After moving to another page (not the first load), focus goes to the content so a screen reader announces
    // the new page instead of staying on the link that was pressed.
    const router = inject(Router);
    router.events
      .pipe(
        filter((e) => e instanceof NavigationEnd),
        // A filter, sort or "טען עוד" change (scroll: 'manual', D49) stays on the same page, and focus stays on the
        // control that was used, so several filters can be picked one after another.
        map(() => router.currentNavigation()?.extras.scroll !== 'manual'),
        skip(1),
        filter((newPage) => newPage),
        takeUntilDestroyed(inject(DestroyRef)),
      )
      .subscribe(() => this.mainContent().focus({ preventScroll: true }));
  }

  /** מעביר את הפוקוס לתוכן הראשי. קישור "#main" רגיל היה טוען את דף הבית בגלל base href. */
  protected skipToMain(event: Event): void {
    event.preventDefault();
    this.mainContent().focus();
  }

  /** התוכן הראשי: בממשק הניהול — ה-main של המעטפת שלו (בלי התפריט הצדדי), ובאתר — אזור התוכן. */
  private mainContent(): HTMLElement {
    const wrapper = this.main().nativeElement;
    return wrapper.querySelector<HTMLElement>('#admin-main') ?? wrapper;
  }
}
