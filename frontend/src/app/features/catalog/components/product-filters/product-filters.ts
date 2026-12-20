import { ChangeDetectionStrategy, Component, input, output, signal } from '@angular/core';
import { Facet, FacetValue, PriceRange } from '../../../../models/facets.model';
import { ProductQuery } from '../../../../models/product-query.model';
import { rangeOf } from '../../catalog-query';
import { RangeFilter, RangeValue } from '../range-filter/range-filter';

/** Values shown before "הצג עוד" (D48). */
export const VISIBLE_VALUES = 6;

/**
 * The filters beside the list (F03): price, then the filters the category defines (colour swatches, lists with a
 * product count, yes/no, number ranges), brand, and in-stock / on-sale. The counts come from the server for the
 * current filters; a value with no products is greyed out but stays in place (D48). Display only: every choice is
 * emitted to the list state.
 */
@Component({
  selector: 'app-product-filters',
  imports: [RangeFilter],
  templateUrl: './product-filters.html',
  styleUrl: './product-filters.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ProductFilters {
  readonly facets = input<Facet[]>([]);
  readonly priceRange = input<PriceRange | null>(null);
  readonly query = input.required<ProductQuery>();
  readonly saleMode = input(false);

  readonly toggled = output<{ facet: Facet; value: string }>();
  readonly priceChanged = output<RangeValue>();
  readonly rangeChanged = output<{ code: string; value: RangeValue }>();
  readonly flagChanged = output<{ flag: 'inStock' | 'onSale'; on: boolean }>();

  /** Codes of the filters whose full list is open. */
  protected readonly expanded = signal<ReadonlySet<string>>(new Set());

  /** הערכים שמוצגים במסנן: 6 הראשונים, ועוד כל ערך שנבחר; הכול כשהרשימה פתוחה. */
  protected visibleValues(facet: Facet): FacetValue[] {
    if (this.expanded().has(facet.code)) return facet.values;
    return facet.values.filter((v, i) => i < VISIBLE_VALUES || v.selected);
  }

  /** כמה ערכים מוסתרים מאחורי "הצג עוד". */
  protected hiddenCount(facet: Facet): number {
    return facet.values.length - this.visibleValues(facet).length;
  }

  /** פותח או סוגר את הרשימה המלאה של מסנן. */
  protected toggleExpanded(code: string): void {
    const next = new Set(this.expanded());
    if (!next.delete(code)) next.add(code);
    this.expanded.set(next);
  }

  /** האם מסנן הצבעים מציג עיגולי צבע (כשלערכים יש צבע או תמונת בד). */
  protected isSwatchFacet(facet: Facet): boolean {
    return facet.type === 'option' && facet.values.some((v) => v.hexColor || v.swatchUrl);
  }

  /** ערך בלי מוצרים מוצג אפור ולא ניתן לבחירה, אלא אם הוא כבר נבחר (כדי שאפשר יהיה לבטל אותו). */
  protected isDisabled(value: FacetValue): boolean {
    return value.count === 0 && !value.selected;
  }

  /** הטווח שנבחר במסנן מספרי, או null. */
  protected rangeValue(code: string) {
    return rangeOf(this.query(), code);
  }
}
