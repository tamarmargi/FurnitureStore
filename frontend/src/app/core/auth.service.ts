import { computed, inject, Injectable, signal } from '@angular/core';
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

  readonly currentUser = this.user.asReadonly();
  readonly isSignedIn = computed(() => this.user() !== null);

  /** טוען את המשתמש המחובר מהשרת. כשאין התחברות (401) המצב נשאר "לא מחובר". */
  load(): void {
    this.accountApi.me().subscribe({
      next: (user) => this.user.set(user),
      error: () => this.user.set(null),
    });
  }

  /** מנקה את המשתמש המחובר, כשהשרת עונה 401 (העוגייה פגה או שהתנתקו במקום אחר). */
  markSignedOut(): void {
    this.user.set(null);
  }
}
