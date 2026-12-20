import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  computed,
  ElementRef,
  input,
  signal,
  viewChild,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { ProductCard as ProductCardModel } from '../../../../models/product.model';
import { srcsetOf } from '../../../../shared/image';
import { mainLabel, PRODUCT_LABELS } from '../../../../shared/labels';
import { ShekelPipe } from '../../../../shared/pipes/shekel.pipe';

const MAX_SWATCHES = 5;

/**
 * A product card in a list (F04, F08): image, one label, name, colour swatches and the price as the server computed
 * it. A price range is shown until the customer picks a size on the product page; a sale shows the original price
 * struck through; an out-of-stock product stays visible in a lighter tone.
 */
@Component({
  selector: 'app-product-card',
  imports: [RouterLink, ShekelPipe],
  templateUrl: './product-card.html',
  styleUrl: './product-card.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ProductCard {
  readonly product = input.required<ProductCardModel>();
  /** The first cards on the page load the image at once; the rest lazily. */
  readonly eager = input(false);

  protected readonly imageFailed = signal(false);
  private readonly image = viewChild<ElementRef<HTMLImageElement>>('image');
  protected readonly label = computed(() => mainLabel(this.product().labels));
  protected readonly labelText = computed(() => {
    const label = this.label();
    return label ? PRODUCT_LABELS[label] : '';
  });
  protected readonly srcset = computed(() => srcsetOf(this.product().imageUrl));
  protected readonly swatches = computed(() => this.product().swatches.slice(0, MAX_SWATCHES));
  protected readonly moreSwatches = computed(() =>
    Math.max(0, this.product().swatches.length - MAX_SWATCHES),
  );
  protected readonly swatchesLabel = computed(
    () =>
      `צבעים: ${this.product()
        .swatches.map((s) => s.label)
        .join(', ')}`,
  );
  protected readonly isRange = computed(() => {
    const p = this.product();
    return !p.isOnSale && p.minPrice !== null && p.maxPrice !== null && p.maxPrice > p.minPrice;
  });

  /**
   * תמונה שנכשלה עוד לפני שהדף "התעורר" בדפדפן (בעמוד שנבנה בשרת) לא מפעילה את אירוע error, ולכן בודקים אותה
   * פעם אחת אחרי הטעינה ומציגים במקומה את הרקע הריק.
   */
  constructor() {
    afterNextRender(() => {
      const img = this.image()?.nativeElement;
      if (img?.complete && img.naturalWidth === 0) this.imageFailed.set(true);
    });
  }
}
