import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { SITE_LINKS } from '../../../../core/layout/site-links';
import { Cart } from '../../../../models/cart.model';
import { ShekelPipe } from '../../../../shared/pipes/shekel.pipe';

/** Every order can be paid in up to 12 installments (D11). */
export const MAX_INSTALLMENTS = 12;

/** Numbers the summaries on the page (the side window and the cart page each have one), for unique ids. */
let nextSummaryId = 0;

/**
 * The order summary (F15, F30): subtotal, sale savings, coupon, delivery and the total with VAT, all as the server
 * computed them, plus "או עד 12 תשלומים של X ₪" (D52) and "להמשך הזמנה" — blocked while a line or the coupon has a
 * problem (canCheckout), or while a change is still being saved. It stays one focusable link (aria-disabled, and no
 * href so a middle click cannot open it either) so the keyboard focus is not lost when it gets blocked for a moment.
 */
@Component({
  selector: 'app-cart-summary',
  imports: [RouterLink, ShekelPipe],
  templateUrl: './cart-summary.html',
  styleUrl: './cart-summary.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CartSummary {
  readonly cart = input.required<Cart>();
  /** A change is still being saved: totals may be out of date. */
  readonly busy = input(false);
  readonly compact = input(false);

  private readonly router = inject(Router);
  protected readonly links = SITE_LINKS;
  protected readonly blockedId = `cart-blocked-${nextSummaryId++}`;
  protected readonly blocked = computed(() => !this.cart().canCheckout || this.busy());
  /** The monthly amount in 12 installments, rounded up to a whole shekel (the exact split is set at payment). */
  protected readonly perInstallment = computed(() =>
    Math.ceil(this.cart().total / MAX_INSTALLMENTS),
  );
  protected readonly maxInstallments = MAX_INSTALLMENTS;

  /** עובר לתשלום, אלא אם ההמשך חסום. לחיצה עם Ctrl/Cmd/Shift פותחת כרגיל לשונית או חלון חדש. */
  protected goToCheckout(event: MouseEvent): void {
    if (!this.blocked() && (event.ctrlKey || event.metaKey || event.shiftKey || event.altKey)) return;
    event.preventDefault();
    if (!this.blocked()) void this.router.navigateByUrl(this.links.checkout);
  }
}
