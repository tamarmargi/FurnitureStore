import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  ElementRef,
  inject,
  Injector,
  untracked,
} from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { Title } from '@angular/platform-browser';
import { ActivatedRoute, Router } from '@angular/router';
import { map } from 'rxjs';
import { AuthService } from '../../../../core/auth.service';
import { safeReturnUrl, SITE_LINKS } from '../../../../core/layout/site-links';
import { CurrentUser } from '../../../../models/user.model';
import { CartState } from '../../../cart/cart.state';
import { LoginForm } from '../login-form/login-form';
import { RegisterForm } from '../register-form/register-form';

export type AuthTab = 'login' | 'register';

/**
 * Sign-in and registration on one page with two tabs (D56): /account/login and /account/register, so each tab has
 * its own address (one route, authTabMatcher, so switching keeps the page and the keyboard focus). After either, the customer returns to the page they came from (?returnUrl=, site pages only) or
 * goes to the account area; a guest cart is merged by the server, so the cart reloads. A visitor who is already
 * signed in moves on at once.
 */
@Component({
  selector: 'app-auth-page',
  imports: [LoginForm, RegisterForm],
  templateUrl: './auth-page.html',
  styleUrls: ['../../account-forms.scss', './auth-page.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AuthPage {
  private readonly router = inject(Router);
  private readonly auth = inject(AuthService);
  private readonly cart = inject(CartState);
  private readonly route = inject(ActivatedRoute);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly injector = inject(Injector);

  protected readonly tab = toSignal(
    this.route.paramMap.pipe(map((params) => (params.get('tab') === 'register' ? 'register' : 'login'))),
    { initialValue: 'login' as AuthTab },
  );
  private readonly returnUrl = toSignal(
    this.route.queryParamMap.pipe(map((params) => safeReturnUrl(params.get('returnUrl')))),
    { initialValue: SITE_LINKS.account as string },
  );
  /** The return address passed on when switching tabs. */
  protected readonly query = computed(() => {
    const url = this.returnUrl();
    return url === SITE_LINKS.account ? {} : { returnUrl: url };
  });

  /** קובע את כותרת הלשונית לפי הלשונית, וממשיך מיד הלאה כשהמבקר כבר מחובר (מנהלת — לממשק הניהול). */
  constructor() {
    const title = inject(Title);
    effect(() => title.setTitle(this.tab() === 'login' ? 'התחברות · פיניש' : 'הרשמה · פיניש'));
    effect(() => {
      if (this.auth.known() && this.auth.isSignedIn()) {
        // An admin with no page to return to goes straight to the admin area (D58).
        const url = this.returnUrl();
        const target =
          url === SITE_LINKS.account && this.auth.currentUser()?.isAdmin ? SITE_LINKS.admin : url;
        untracked(() => void this.router.navigateByUrl(target, { replaceUrl: true }));
      }
    });
  }

  /**
   * עובר ללשונית אחרת (כתובת משלה) ושומר את כתובת החזרה. בלי גלילה ובלי העברת הפוקוס לתוכן הראשי (כמו בסינון,
   * D49), כך שהפוקוס נשאר על הלשונית.
   */
  protected switchTo(tab: AuthTab): Promise<boolean> {
    if (tab === this.tab()) return Promise.resolve(true);
    return this.router.navigate([tab === 'login' ? SITE_LINKS.login : SITE_LINKS.register], {
      queryParams: this.query(),
      replaceUrl: true,
      scroll: 'manual',
    });
  }

  /** מקשי החיצים עוברים בין הלשוניות (תבנית tabs של WAI-ARIA), והפוקוס עובר ללשונית החדשה אחרי המעבר. */
  protected onTabKey(event: KeyboardEvent): void {
    if (event.key !== 'ArrowLeft' && event.key !== 'ArrowRight') return;
    event.preventDefault();
    const next: AuthTab = this.tab() === 'login' ? 'register' : 'login';
    void this.switchTo(next).then(() =>
      afterNextRender(() => this.host.nativeElement.querySelector<HTMLElement>(`#tab-${next}`)?.focus(), {
        injector: this.injector,
      }),
    );
  }

  /**
   * נכנס עם המשתמש וטוען את הסל מחדש (השרת מאחד את סל האורח עם הסל של החשבון); המעבר לעמוד הבא קורה מה-effect
   * שבודק אם מחובר.
   */
  protected done(user: CurrentUser): void {
    this.auth.signedIn(user);
    this.cart.refresh();
  }
}
