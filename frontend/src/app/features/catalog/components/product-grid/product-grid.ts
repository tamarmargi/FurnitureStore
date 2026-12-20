import {
  afterRenderEffect,
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  inject,
  input,
} from '@angular/core';
import { ProductCard as ProductCardModel } from '../../../../models/product.model';
import { ProductCard } from '../product-card/product-card';

/** Cards that load their image at once (the first row or two on screen). */
const EAGER_CARDS = 4;
const SKELETONS = 8;

/**
 * The product grid: skeleton cards while the first page loads, then the cards. After "טען עוד" the keyboard focus
 * moves to the first new card, so keyboard and screen-reader users continue from where the new products start.
 */
@Component({
  selector: 'app-product-grid',
  imports: [ProductCard],
  templateUrl: './product-grid.html',
  styleUrl: './product-grid.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ProductGrid {
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  readonly items = input<ProductCardModel[]>([]);
  /** Shows skeleton cards instead of the list. */
  readonly skeleton = input(false);
  /** Index of the first card added by "טען עוד", or null. */
  readonly firstNewIndex = input<number | null>(null);

  protected readonly eagerCards = EAGER_CARDS;
  protected readonly skeletons = Array.from({ length: SKELETONS }, (_, i) => i);

  /** אחרי "טען עוד" מעביר את הפוקוס לקישור של הכרטיס החדש הראשון. */
  constructor() {
    afterRenderEffect(() => {
      const index = this.firstNewIndex();
      if (index === null) return;
      this.host.nativeElement
        .querySelectorAll<HTMLAnchorElement>('app-product-card a.link')
        .item(index)
        ?.focus({ preventScroll: false });
    });
  }
}
