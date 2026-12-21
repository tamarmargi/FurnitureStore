import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { intOf, numberOf, ProductEditState } from '../../product-edit.state';

/**
 * "אספקה והובלה" (T-42 client, F07, D26): the delivery fee per unit (added in the cart, 0 = free) and the lead time
 * in days. A variant without stock is made to order and uses this lead time.
 */
@Component({
  selector: 'app-product-delivery-tab',
  template: `
    @let d = state.draft();
    <div class="grid">
      <label>
        <span>מחיר הובלה ליחידה (₪, 0 = חינם)</span>
        <input
          type="number"
          inputmode="decimal"
          min="0"
          step="0.01"
          data-field="deliveryfee"
          [value]="d.deliveryFee"
          (change)="state.patch({ deliveryFee: numberOf($any($event.target).value) ?? 0 })"
          [attr.aria-invalid]="!!state.problemFor('DeliveryFee')"
        />
        @if (state.problemFor('DeliveryFee'); as e) {
          <span class="error">{{ e }}</span>
        }
      </label>
      <label>
        <span>זמן אספקה מינימלי (ימים)</span>
        <input
          type="number"
          inputmode="numeric"
          min="0"
          step="1"
          data-field="leadtimemindays"
          [value]="d.leadTimeMinDays ?? ''"
          (input)="state.patch({ leadTimeMinDays: intOf($any($event.target).value) })"
          [attr.aria-invalid]="!!state.problemFor('LeadTimeMinDays')"
        />
        @if (state.problemFor('LeadTimeMinDays'); as e) {
          <span class="error">{{ e }}</span>
        }
      </label>
      <label>
        <span>זמן אספקה מקסימלי (ימים)</span>
        <input
          type="number"
          inputmode="numeric"
          min="0"
          step="1"
          data-field="leadtimemaxdays"
          [value]="d.leadTimeMaxDays ?? ''"
          (input)="state.patch({ leadTimeMaxDays: intOf($any($event.target).value) })"
          [attr.aria-invalid]="!!state.problemFor('LeadTimeMaxDays')"
        />
        @if (state.problemFor('LeadTimeMaxDays'); as e) {
          <span class="error">{{ e }}</span>
        }
      </label>
      <p class="hint wide">מחיר ההובלה מחושב לכל יחידה ומצטבר בסל. זמן האספקה מוצג במוצרים בייצור לפי הזמנה.</p>
    </div>
  `,
  styleUrl: '../product-tabs.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DeliveryTab {
  protected readonly state = inject(ProductEditState);
  protected readonly numberOf = numberOf;
  protected readonly intOf = intOf;
}
