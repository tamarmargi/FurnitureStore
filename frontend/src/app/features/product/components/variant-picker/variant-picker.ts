import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';
import {
  PriceOptionGroup,
  ProductAddon,
  ProductVariant,
  VariantAttribute,
  VariantOption,
} from '../../../../models/product-details.model';
import { ShekelPipe } from '../../../../shared/pipes/shekel.pipe';
import { isCombinable, Selection } from '../../variant-selection';

/**
 * The choices on the product page (F07): variant attributes as colour/material swatches or buttons with the name of
 * the chosen value; price options (handles, legs) with their extra cost; add-ons as tick boxes. A value sold out
 * everywhere is crossed out and cannot be picked; a value that does not exist with the other choices is lighter
 * and picking it moves to a combination that does. Display only: every choice is emitted to the page state.
 */
@Component({
  selector: 'app-variant-picker',
  imports: [ShekelPipe],
  templateUrl: './variant-picker.html',
  styleUrl: './variant-picker.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class VariantPicker {
  readonly attributes = input<VariantAttribute[]>([]);
  readonly variants = input<ProductVariant[]>([]);
  readonly selection = input<Selection>({});
  readonly priceGroups = input<PriceOptionGroup[]>([]);
  readonly priceSelection = input<Selection>({});
  readonly addons = input<ProductAddon[]>([]);
  readonly addonIds = input<number[]>([]);
  /** Hides prices of options and add-ons on "price on request" products. */
  readonly showPrices = input(true);

  readonly chosen = output<{ attributeId: number; optionId: number }>();
  readonly priceChosen = output<{ attributeId: number; optionId: number }>();
  readonly addonToggled = output<number>();

  /** The label of the chosen value per attribute, shown next to its name ("צבע: אפור בהיר"). */
  protected readonly chosenLabels = computed(() => {
    const labels: Record<number, string> = {};
    for (const a of this.attributes()) {
      labels[a.id] = a.options.find((o) => o.id === this.selection()[a.id])?.label ?? '';
    }
    for (const g of this.priceGroups()) {
      labels[g.attributeId] =
        g.options.find((o) => o.id === this.priceSelection()[g.attributeId])?.label ?? '';
    }
    return labels;
  });

  /** האם יש לערכים של המאפיין צבע או תמונת חומר, ואז הם מוצגים כעיגולים. */
  protected isSwatch(
    options: readonly { hexColor: string | null; swatchUrl: string | null }[],
  ): boolean {
    return options.some((o) => o.hexColor || o.swatchUrl);
  }

  /** האם הערך קיים בצירוף זמין עם שאר הבחירות. */
  protected combinable(attribute: VariantAttribute, option: VariantOption): boolean {
    return isCombinable(
      this.variants(),
      this.attributes(),
      this.selection(),
      attribute.id,
      option.id,
    );
  }

  /** שם נגיש לערך: השם, ואם אזל או לא זמין בצירוף הזה, גם זה. */
  protected optionLabel(attribute: VariantAttribute, option: VariantOption): string {
    if (!option.isAvailable) return `${option.label}, אזל מהמלאי`;
    return this.combinable(attribute, option)
      ? option.label
      : `${option.label}, לא זמין עם הבחירה הנוכחית`;
  }
}
