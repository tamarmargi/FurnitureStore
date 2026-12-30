import { DOCUMENT } from '@angular/common';
import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  effect,
  ElementRef,
  inject,
  Injector,
  signal,
  untracked,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NavigationStart, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { filter } from 'rxjs';
import { ApiError } from '../../../../core/api-error';
import { AuthService } from '../../../../core/auth.service';
import { DEVELOPER_CREDIT, DEVELOPER_EMAIL } from '../../../../core/layout/developer-credit';
import { SITE_LINKS } from '../../../../core/layout/site-links';
import { ToastService } from '../../../../core/toast/toast.service';
import { Icon, IconName } from '../../../../shared/components/icon/icon';

/** A link in the admin sidebar. */
interface AdminNavItem {
  label: string;
  link: string;
  icon: IconName;
  /** Active only on this exact address (the dashboard), not on the pages under it. */
  exact?: boolean;
}

/** The admin screens, in the sidebar's order. Each screen adds its link when its task is built (D58). */
export const ADMIN_NAV: readonly AdminNavItem[] = [
  { label: 'לוח בקרה', link: SITE_LINKS.admin, icon: 'dashboard', exact: true },
  { label: 'הזמנות', link: '/admin/orders', icon: 'cart' },
  { label: 'תשלומים לבדיקה', link: '/admin/payments', icon: 'card' },
  { label: 'מוצרים', link: '/admin/products', icon: 'box' },
  { label: 'קטגוריות', link: '/admin/categories', icon: 'menu' },
  { label: 'ספריית מאפיינים', link: '/admin/attributes', icon: 'dashboard' },
  { label: 'תוכן האתר', link: '/admin/content', icon: 'doc' },
  { label: 'קופונים', link: '/admin/coupons', icon: 'tag' },
  { label: 'פניות', link: '/admin/leads', icon: 'inbox' },
  { label: 'משתמשי ניהול', link: '/admin/users', icon: 'users' },
  { label: 'יומן שינויים', link: '/admin/change-log', icon: 'history' },
];

/**
 * The admin shell (T-40 client, D58): a deep-green sidebar with the logo, the screens, the admin's name, a link back
 * to the site and sign-out; on narrow screens the sidebar opens from a menu button, takes the focus, closes with
 * Escape or its close button and leaves the rest of the page inert while open. The screen content is the page's
 * <main>. If the session ends while working (a 401 from the server), the admin is sent to sign in and back to the
 * same screen.
 */
@Component({
  selector: 'app-admin-layout',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, Icon],
  templateUrl: './admin-layout.html',
  styleUrl: './admin-layout.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AdminLayout {
  protected readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly toast = inject(ToastService);
  protected readonly nav = ADMIN_NAV;
  protected readonly links = SITE_LINKS;
  protected readonly developerCredit = DEVELOPER_CREDIT;
  protected readonly developerEmail = DEVELOPER_EMAIL;
  /** The sidebar is open on a narrow screen. */
  protected readonly menuOpen = signal(false);
  protected readonly signingOut = signal(false);
  private readonly burger = viewChild<ElementRef<HTMLButtonElement>>('burger');
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly injector = inject(Injector);

  /**
   * סוגר את התפריט במעבר מסך ובמעבר למסך רחב (שבו הוא תמיד גלוי), ושולח להתחברות כשההתחברות פגה באמצע העבודה.
   */
  constructor() {
    this.router.events
      .pipe(
        filter((e) => e instanceof NavigationStart),
        takeUntilDestroyed(),
      )
      .subscribe(() => this.menuOpen.set(false));

    const wide = inject(DOCUMENT).defaultView?.matchMedia?.('(min-width: 1024px)');
    if (wide) {
      const onChange = (e: MediaQueryListEvent) => {
        if (e.matches) this.menuOpen.set(false);
      };
      wide.addEventListener('change', onChange);
      inject(DestroyRef).onDestroy(() => wide.removeEventListener('change', onChange));
    }

    effect(() => {
      if (!this.auth.known() || this.auth.currentUser()?.isAdmin || this.signingOut()) return;
      untracked(() => {
        const returnUrl = this.router.url;
        void this.router.navigate([SITE_LINKS.login], { queryParams: { returnUrl }, replaceUrl: true });
      });
    });
  }

  /** פותח את התפריט במסך צר ומעביר את הפוקוס לקישור הראשון בו. */
  protected openMenu(): void {
    this.menuOpen.set(true);
    afterNextRender(() => this.host.nativeElement.querySelector<HTMLElement>('#admin-side nav a')?.focus(), {
      injector: this.injector,
    });
  }

  /** סוגר את התפריט ומחזיר את הפוקוס לכפתור שפתח אותו. */
  protected closeMenu(): void {
    if (!this.menuOpen()) return;
    this.menuOpen.set(false);
    afterNextRender(() => this.burger()?.nativeElement.focus(), { injector: this.injector });
  }

  /**
   * מתנתקת ועוברת לדף הבית של האתר. 401 פירושו שההתחברות כבר פגה, כלומר המנהלת כבר מנותקת — גם זו הצלחה.
   */
  protected signOut(): void {
    if (this.signingOut()) return;
    this.signingOut.set(true);
    const home = () => void this.router.navigateByUrl(SITE_LINKS.home);
    this.auth.signOut().subscribe({
      next: home,
      error: (error: unknown) => {
        if (error instanceof ApiError && error.status === 401) {
          home();
          return;
        }
        this.signingOut.set(false);
        this.toast.show('לא הצלחנו להתנתק. נסו שוב.');
      },
    });
  }
}
