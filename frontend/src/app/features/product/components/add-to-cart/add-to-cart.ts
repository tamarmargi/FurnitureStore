import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';
import { RouterLink } from '@angular/router';
import { SITE_LINKS } from '../../../../core/layout/site-links';
import { ShekelPipe } from '../../../../shared/pipes/shekel.pipe';
import { AddStatus, MAX_QUANTITY } from '../../product-page.state';

/**
 * Quantity and "הוספה לסל" (T-23, D51). The button shows the total for the chosen quantity; after adding, a short
 * confirmation with "למעבר לסל" and "להמשך קנייה" appears and is announced to screen readers. A server refusal
 * (for example not enough stock, 409) is shown as the server's message.
 */
@Component({
  selector: 'app-add-to-cart',
  imports: [RouterLink, ShekelPipe],
  templateUrl: './add-to-cart.html',
  styleUrl: './add-to-cart.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AddToCart {
  readonly canBuy = input(false);
  readonly soldOut = input(false);
  readonly price = input<number | null>(null);
  readonly quantity = input(1);
  readonly status = input<AddStatus>('idle');
  readonly error = input<string | null>(null);

  readonly quantityChanged = output<number>();
  readonly add = output<void>();
  readonly continueShopping = output<void>();

  protected readonly max = MAX_QUANTITY;
  protected readonly cartLink = SITE_LINKS.cart;

  /**
   * שולח כמות שהוקלדה, ומחזיר לשדה את הכמות החוקית (1 עד 99): כשהערך המתוקן שווה לקיים, האות לא משתנה ולכן
   * השדה לא היה מתעדכן לבד.
   */
  protected setQuantity(input: HTMLInputElement): void {
    const typed = Math.round(Number(input.value)) || 1;
    const quantity = Math.min(Math.max(typed, 1), MAX_QUANTITY);
    this.quantityChanged.emit(quantity);
    input.value = String(quantity);
  }
}
