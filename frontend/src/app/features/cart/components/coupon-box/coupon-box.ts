import { ChangeDetectionStrategy, Component, inject, input, signal } from '@angular/core';
import { CartCoupon } from '../../../../models/cart.model';
import { ShekelPipe } from '../../../../shared/pipes/shekel.pipe';
import { CartState } from '../../cart.state';

/**
 * The coupon field (F32, D41): enter a code and apply it; the server says why a code does not fit (unknown, expired,
 * minimum not reached…). An applied coupon shows its discount with "הסרה"; a coupon that stopped applying shows the
 * reason and blocks the checkout until it is removed.
 */
@Component({
  selector: 'app-coupon-box',
  imports: [ShekelPipe],
  templateUrl: './coupon-box.html',
  styleUrl: './coupon-box.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CouponBox {
  private readonly cart = inject(CartState);

  readonly coupon = input<CartCoupon | null>(null);

  protected readonly code = signal('');
  protected readonly applying = signal(false);
  protected readonly error = signal<string | null>(null);

  /** מחיל את הקוד שהוקלד ומציג את הסיבה כשהשרת דוחה אותו. */
  protected apply(): void {
    const code = this.code().trim();
    if (!code || this.applying()) return;
    this.applying.set(true);
    this.error.set(null);
    this.cart.applyCoupon(code).subscribe((error) => {
      this.applying.set(false);
      this.error.set(error);
      if (!error) this.code.set('');
    });
  }

  /** מסיר את הקופון מהסל. */
  protected remove(): void {
    this.cart.removeCoupon();
  }
}
