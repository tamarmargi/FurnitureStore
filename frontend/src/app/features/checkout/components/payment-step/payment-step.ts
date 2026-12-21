import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Checkout } from '../../../../models/order.model';
import { ShekelPipe } from '../../../../shared/pipes/shekel.pipe';

/**
 * Checkout step 3 "תשלום" (D55): the order number and the total the server locked, with up to 12 installments, and
 * the place of the Nedarim Plus payment window (T-33 puts the window there with checkout.payment). Until then it says
 * the payment is coming, and links to the order page. Says so when the locked total differs from the one shown.
 */
@Component({
  selector: 'app-payment-step',
  imports: [RouterLink, ShekelPipe],
  templateUrl: './payment-step.html',
  styleUrl: './payment-step.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PaymentStep {
  readonly checkout = input.required<Checkout>();
  /** The locked total differs from the one shown at step 2 (a price changed just before sending). */
  readonly priceChanged = input(false);
  /** "לשינוי הפרטים": back to step 2; sending again replaces this order (D27). */
  readonly back = output<void>();

  /** The monthly amount in the most installments, rounded up to a whole shekel (the exact split is set at payment). */
  protected readonly perInstallment = computed(() => {
    const { total, payment } = this.checkout();
    return Math.ceil(total / Math.max(payment.maxInstallments, 1));
  });
}
