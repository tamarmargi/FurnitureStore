import { DOCUMENT, isPlatformBrowser } from '@angular/common';
import { computed, inject, Injectable, PLATFORM_ID, signal } from '@angular/core';
import { BehaviorSubject, filter, map, Observable, take, tap } from 'rxjs';
import { clearCheckoutDraft, clearPendingCheckout } from '../features/checkout/checkout-draft';
import { CurrentUser } from '../models/user.model';
import { AccountApiService } from '../services/account-api.service';

/**
 * Who is signed in. Loaded in the browser only (D46: the server renders public content), so the header shows
 * "התחברות" until the answer arrives; `known` tells the account pages when it has.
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
  /** The server answered who is signed in (or a sign-in/out happened here): pages can decide on it. */
  readonly known = signal(false);
  /** Bumped by every sign-in or sign-out here, so an older "who is signed in" answer cannot overwrite it. */
  private version = 0;
  /** A "who is signed in" request is on its way. */
  private loading = false;
  /** The same as `known`, for code that waits for it outside an injection context (the admin guard). */
  private readonly knownSubject = new BehaviorSubject(false);

  /** טוען את המשתמש המחובר מהשרת. כשאין התחברות (401) המצב נשאר "לא מחובר". */
  load(): void {
    const started = this.version;
    this.loading = true;
    this.accountApi.me().subscribe({
      next: (user) => {
        this.loading = false;
        if (started === this.version) this.setUser(user);
      },
      error: () => {
        this.loading = false;
        if (started === this.version) this.setUser(null);
      },
    });
  }

  /** נפלט פעם אחת, ברגע שידוע מי מחובר (מיד, אם כבר ידוע), ואז מסתיים. */
  whenKnown(): Observable<void> {
    return this.knownSubject.pipe(
      filter(Boolean),
      take(1),
      map(() => undefined),
    );
  }

  /** טוען את המשתמש רק אם עוד לא ידוע ואין בקשה בדרך (למשל ה-Guard של הניהול, לפני שהמעטפת טענה). */
  ensureLoaded(): void {
    if (!this.known() && !this.loading) this.load();
  }

  /** מנקה את המשתמש המחובר, כשהשרת עונה 401 (העוגייה פגה או שהתנתקו במקום אחר). */
  markSignedOut(): void {
    this.setUser(null);
  }

  /** נכנס עם המשתמש שהשרת החזיר (אחרי התחברות, קוד אימות או הרשמה). */
  signedIn(user: CurrentUser): void {
    this.version++;
    this.setUser(user);
  }

  /** מתנתק בשרת, ואז מנקה את המשתמש ואת פרטי הקופה שנשמרו בלשונית. */
  signOut(): Observable<void> {
    return this.accountApi.logout().pipe(
      tap(() => {
        this.version++;
        this.setUser(null);
      }),
    );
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
    this.known.set(true);
    this.knownSubject.next(true);
  }
}
