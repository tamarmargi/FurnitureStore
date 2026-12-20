import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { ShekelPipe } from '../../../../shared/pipes/shekel.pipe';

/**
 * The price on the product page (F08): the exact price of the current choice, the original price struck through and
 * "חיסכון" when on sale; the range when no combination is chosen; "מחיר לפי הצעה" for quote products.
 */
@Component({
  selector: 'app-price-box',
  imports: [ShekelPipe],
  template: `
    <div class="prices" aria-live="polite">
      @if (priceOnRequest()) {
        <span class="price">מחיר לפי הצעה</span>
      } @else if (price() !== null) {
        <span class="price">{{ price() | shekel }}</span>
        @if (regularPrice()) {
          <span class="old"
            ><span class="visually-hidden">במקום </span>{{ regularPrice() | shekel }}</span
          >
          <span class="save">חיסכון {{ regularPrice()! - price()! | shekel }}</span>
        }
      } @else if (minPrice() !== null) {
        <span class="price">
          {{ minPrice() | shekel }}
          @if (maxPrice() !== null && maxPrice()! > minPrice()!) {
            – {{ maxPrice() | shekel }}
          }
        </span>
      }
    </div>
  `,
  styles: `
    .prices {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      gap: 6px 12px;
    }
    .price {
      font-weight: 800;
      font-size: 30px;
      color: var(--g8);
    }
    .old {
      text-decoration: line-through;
      color: var(--mut);
      font-size: 18px;
    }
    .save {
      font-size: 13px;
      font-weight: 800;
      padding: 3px 12px;
      border-radius: 99px;
      background: var(--au1);
      color: var(--au7);
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PriceBox {
  readonly priceOnRequest = input(false);
  /** The price of the chosen combination, or null when none is chosen. */
  readonly price = input<number | null>(null);
  readonly regularPrice = input<number | null>(null);
  readonly minPrice = input<number | null>(null);
  readonly maxPrice = input<number | null>(null);
}
