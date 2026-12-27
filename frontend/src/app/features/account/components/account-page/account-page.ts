import {
  ChangeDetectionStrategy,
  Component,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import { Router } from '@angular/router';
import { AuthService } from '../../../../core/auth.service';
import { ToastService } from '../../../../core/toast/toast.service';
import { SITE_LINKS } from '../../../../core/layout/site-links';
import { AccountProfile } from '../../../../models/order.model';
import { AccountApiService } from '../../../../services/account-api.service';
import { CartState } from '../../../cart/cart.state';
import { AddressForm } from '../address-form/address-form';
import { DeleteAccountForm } from '../delete-account-form/delete-account-form';
import { DetailsForm } from '../details-form/details-form';
import { EmailChangeForm } from '../email-change-form/email-change-form';

type PageState = 'loading' | 'ready' | 'error';

/**
 * The account area, /account (F21, D44, D56): "הפרטים שלי" (name and phone), "כתובת להובלה" (the one saved address
 * that fills the checkout), "כתובת המייל" (changed through a confirmation link), sign-out and "מחיקת החשבון" (D81).
 * A visitor who is not
 * signed in is sent to sign in and comes back here. "ההזמנות שלי" (F20) is out of scope. Personal: browser only.
 */
@Component({
  selector: 'app-account-page',
  imports: [DetailsForm, AddressForm, EmailChangeForm, DeleteAccountForm],
  templateUrl: './account-page.html',
  styleUrl: './account-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AccountPage {
  private readonly api = inject(AccountApiService);
  private readonly auth = inject(AuthService);
  private readonly cart = inject(CartState);
  private readonly router = inject(Router);
  private readonly toast = inject(ToastService);
  private loaded = false;

  protected readonly user = this.auth.currentUser;
  protected readonly state = signal<PageState>('loading');
  protected readonly profile = signal<AccountProfile | null>(null);
  protected readonly signingOut = signal(false);
  protected readonly signOutError = signal<string | null>(null);

  /** כשידוע מי מחובר: טוען את הפרטים, או שולח להתחברות ומשם חזרה לכאן. */
  constructor() {
    effect(() => {
      // Signing out (or deleting the account) navigates home by itself; the "not signed in" redirect must not race it.
      if (!this.auth.known() || this.signingOut()) return;
      const signedIn = this.auth.isSignedIn();
      untracked(() => {
        if (!signedIn) {
          void this.router.navigate([SITE_LINKS.login], {
            queryParams: { returnUrl: SITE_LINKS.account },
            replaceUrl: true,
          });
        } else if (!this.loaded) {
          this.loaded = true;
          this.load();
        }
      });
    });
  }

  /** טוען את הפרטים והכתובת. */
  protected load(): void {
    this.state.set('loading');
    this.api.profile().subscribe({
      next: (profile) => {
        this.profile.set(profile);
        this.state.set('ready');
      },
      error: () => this.state.set('error'),
    });
  }

  /** הפרטים נשמרו: מעדכן גם את השם והטלפון של המשתמש המחובר (הכותרת ו"שלום, …"). */
  protected detailsChanged(profile: AccountProfile): void {
    this.profile.set(profile);
    const user = this.auth.currentUser();
    if (user) this.auth.signedIn({ ...user, fullName: profile.fullName, phone: profile.phone });
  }

  /** החשבון נמחק והשרת כבר ניתק: מנקה את המשתמש, טוען סל אורח ריק, מודיע שהחשבון נמחק וחוזר לדף הבית. */
  protected accountDeleted(): void {
    this.signingOut.set(true);
    this.auth.markSignedOut();
    this.cart.refresh();
    this.toast.show('החשבון נמחק.');
    void this.router.navigateByUrl(SITE_LINKS.home);
  }

  /** מתנתק, טוען את הסל של האורח (ריק), וחוזר לדף הבית. */
  protected signOut(): void {
    if (this.signingOut()) return;
    this.signingOut.set(true);
    this.signOutError.set(null);
    this.auth.signOut().subscribe({
      next: () => {
        this.cart.refresh();
        void this.router.navigateByUrl(SITE_LINKS.home);
      },
      error: () => {
        this.signingOut.set(false);
        this.signOutError.set('לא הצלחנו להתנתק. נסו שוב.');
      },
    });
  }
}
