import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { SITE_LINKS } from '../../../../core/layout/site-links';
import { Cart } from '../../../../models/cart.model';
import { ShekelPipe } from '../../../../shared/pipes/shekel.pipe';
import { MAX_INSTALLMENTS } from '../../../cart/components/cart-summary/cart-summary';

/**
 * The order summary next to the checkout form (F16, D55): the lines, the totals as the server priced the cart, up to
 * 12 installments, and a link back to the cart. Display only.
 */
@Component({
  selector: 'app-checkout-summary',
  imports: [RouterLink, ShekelPipe],
  templateUrl: './checkout-summary.html',
  styleUrl: './checkout-summary.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CheckoutSummary {
  readonly cart = input.required<Cart>();

  protected readonly links = SITE_LINKS;
  protected readonly maxInstallments = MAX_INSTALLMENTS;
  /** The monthly amount in 12 installments, rounded up to a whole shekel (the exact split is set at payment). */
  protected readonly perInstallment = computed(() =>
    Math.ceil(this.cart().total / MAX_INSTALLMENTS),
  );
}
