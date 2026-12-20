import { inject, Injectable, signal } from '@angular/core';
import { CartSummary } from '../../models/cart.model';
import { CartApiService } from '../../services/cart-api.service';

/** The cart as the header shows it. Loaded in the browser only (D46); the cart page (T-31) builds on it. */
@Injectable({ providedIn: 'root' })
export class CartState {
  private readonly cartApi = inject(CartApiService);
  private readonly current = signal<CartSummary | null>(null);

  readonly summary = this.current.asReadonly();

  /** מעדכן את התג בכותרת מתשובה שכבר הגיעה מהשרת (למשל אחרי הוספה לסל), בלי קריאה נוספת. */
  update(cart: CartSummary): void {
    this.current.set({ itemCount: cart.itemCount, total: cart.total });
  }

  /** טוען מחדש את סיכום הסל. בכישלון התג פשוט לא מוצג. */
  refresh(): void {
    this.cartApi.getSummary().subscribe({
      next: (cart) => this.current.set({ itemCount: cart.itemCount, total: cart.total }),
      // The badge is not critical: on failure it simply stays hidden.
      error: () => this.current.set(null),
    });
  }
}
