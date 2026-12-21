import { DOCUMENT, isPlatformBrowser } from '@angular/common';
import { computed, inject, Injectable, PLATFORM_ID, signal } from '@angular/core';
import { clearCheckoutDraft, clearPendingCheckout } from '../features/checkout/checkout-draft';
import { CurrentUser } from '../models/user.model';
import { AccountApiService } from '../services/account-api.service';

/**
 * Who is signed in. Loaded in the browser only (D46: the server renders public content), so the header shows
 * "התחברות" until the answer arrives.
 */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly accountApi = inject(AccountApiService);
  private readonly user = signal<CurrentUser | null>(null);
  private readonly storage: Storage | null = isPlatformBrowser(inject(PLATFORM_ID))
    ? (inject(DOCUMENT).defaultView?.sessionStorage ?? null)
    : null;

  readonly currentUser = this.user.asReadonly();
  readonly isSignedIn = computed(() => this.user() !== null);

  /** טוען את המשתמש המחובר מהשרת. כשאין התחברות (401) המצב נשאר "לא מחובר". */
  load(): void {
    this.accountApi.me().subscribe({
      next: (user) => this.setUser(user),
      error: () => this.setUser(null),
    });
  }

  /** מנקה את המשתמש המחובר, כשהשרת עונה 401 (העוגייה פגה או שהתנתקו במקום אחר). */
  markSignedOut(): void {
    this.setUser(null);
  }

  /**
   * קובע מי מחובר. כשמי שהיה מחובר התנתק או שמשתמש אחר נכנס באותה לשונית, מוחק את פרטי הקופה שנשמרו בה, כדי
   * שהפרטים של אחד לא יופיעו לשני (מחשב משותף).
   */
  private setUser(user: CurrentUser | null): void {
    const previous = this.user();
    if (previous && previous.id !== user?.id) {
      clearCheckoutDraft(this.storage);
      clearPendingCheckout(this.storage);
    }
    this.user.set(user);
  }
}
