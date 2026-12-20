import { afterNextRender, ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { SITE_LINKS } from '../../../../core/layout/site-links';
import { CartState } from '../../cart.state';
import { CartLine } from '../cart-line/cart-line';
import { CartSummary } from '../cart-summary/cart-summary';
import { CouponBox } from '../coupon-box/coupon-box';

/**
 * The cart page, /cart (T-31, F15): the order steps, the lines with quantity and removal, the coupon and the
 * summary. The cart is personal, so the server renders only a placeholder and the browser loads it (D46), again on
 * every visit so prices and stock are current.
 */
@Component({
  selector: 'app-cart-page',
  imports: [RouterLink, CartLine, CartSummary, CouponBox],
  templateUrl: './cart-page.html',
  styleUrl: './cart-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CartPage {
  protected readonly cart = inject(CartState);
  protected readonly links = SITE_LINKS;

  /** בכל כניסה לעמוד טוען את הסל מחדש בדפדפן, כדי שהמחירים והמלאי יהיו עדכניים. */
  constructor() {
    afterNextRender(() => this.cart.refresh());
  }
}
