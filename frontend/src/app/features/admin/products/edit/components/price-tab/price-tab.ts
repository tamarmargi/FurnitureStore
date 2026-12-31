import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { ApiError } from '../../../../../../core/api-error';
import {
  ProductAddonData,
  ProductFormAttribute,
  ProductVariantData,
} from '../../../../../../models/admin-product-edit.model';
import { AdminProductEditApiService } from '../../../../../../services/admin-product-edit-api.service';
import { intOf, normalizeSku, numberOf, ProductEditState, textOf } from '../../product-edit.state';

/** וריאציה חדשה (בלי מזהה), עם הערכים והמק"ט שניתנו, זמינה ובלי מחיר. */
export function newVariant(options: { attributeId: number; optionId: number }[] = [], sku = ''): ProductVariantData {
  return {
    id: null,
    sku,
    price: null,
    salePrice: null,
    stock: null,
    isAvailable: true,
    leadTimeMinDays: null,
    leadTimeMaxDays: null,
    options,
    rowVersion: null,
  };
}

/** מפתח של צירוף ערכים בווריאציה, בלי תלות בסדר. */
export function optionsKey(options: { attributeId: number; optionId: number }[]): string {
  return options
    .map((o) => `${o.attributeId}:${o.optionId}`)
    .sort()
    .join('|');
}

/**
 * "מחיר ווריאציות" (T-42 client, F07, D17, D39): a product without variant attributes has one price row (SKU, price,
 * sale price, stock — empty for made to order — and availability). With variant attributes (colour, size), the admin
 * picks the values and "צור את כל השילובים" adds a row per combination with a suggested SKU, keeping the rows that
 * already exist; every row can be edited or removed. Below: the price options of the categories (handles, legs: a
 * value is offered when ticked, with what it adds to the price) and the tick-box extras (mattress, removal).
 */
@Component({
  selector: 'app-product-price-tab',
  templateUrl: './price-tab.html',
  styleUrl: '../product-tabs.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PriceTab {
  protected readonly state = inject(ProductEditState);
  private readonly api = inject(AdminProductEditApiService);
  protected readonly numberOf = numberOf;
  protected readonly intOf = intOf;
  protected readonly textOf = textOf;

  /** The values ticked per variant attribute for "צור את כל השילובים" (start: the values the variants use). */
  protected readonly picked = signal<Record<number, number[]>>({});
  protected readonly generating = signal(false);
  protected readonly generateError = signal<string | null>(null);

  protected readonly hasVariantAttributes = computed(() => this.state.variantAttributes().length > 0);

  /** The variant rows: with variant attributes all of them; without, just the one price row. */
  protected readonly single = computed(() => this.state.draft().variants[0] ?? null);

  /** הערכים שמסומנים במאפיין וריאציה: מה שנבחר כאן, או הערכים שהווריאציות כבר משתמשות בהם. */
  protected pickedFor(attribute: ProductFormAttribute): number[] {
    const own = this.picked()[attribute.attributeId];
    if (own) return own;
    const used = new Set(
      this.state
        .draft()
        .variants.flatMap((v) => v.options.filter((o) => o.attributeId === attribute.attributeId).map((o) => o.optionId)),
    );
    return attribute.options.filter((o) => used.has(o.id)).map((o) => o.id);
  }

  /** מסמן או מבטל ערך לשילובים. */
  protected togglePick(attribute: ProductFormAttribute, optionId: number, on: boolean): void {
    const current = this.pickedFor(attribute).filter((id) => id !== optionId);
    this.picked.update((p) => ({ ...p, [attribute.attributeId]: on ? [...current, optionId] : current }));
  }

  /** יוצר את כל השילובים של הערכים שסומנו; שילוב שכבר קיים נשאר כמו שהוא, וחדש נוסף עם המק"ט המוצע. */
  protected generate(): void {
    const attributes = this.state
      .variantAttributes()
      .map((a) => ({ attributeId: a.attributeId, optionIds: this.pickedFor(a) }));
    if (attributes.some((a) => !a.optionIds.length)) {
      this.generateError.set('יש לסמן לפחות ערך אחד בכל מאפיין.');
      return;
    }
    this.generating.set(true);
    this.generateError.set(null);
    this.api.combinations(this.state.draft().sku, attributes).subscribe({
      next: (combinations) => {
        this.generating.set(false);
        const current = this.state.draft().variants;
        const existing = new Set(current.map((v) => optionsKey(v.options)));
        const fresh = combinations
          .filter((c) => !existing.has(optionsKey(c.options)))
          .map((c) => ({ sku: c.sku, options: c.options.map(({ attributeId, optionId }) => ({ attributeId, optionId })) }));
        // A row without values (the one price row from before the category had variants) takes the first new
        // combination, so its price, stock and id carry over instead of being left behind without values.
        const orphans = current.filter((v) => !v.options.length);
        // Its SKU was the product SKU (no field of its own), so it takes the suggested one too.
        const productSku = normalizeSku(this.state.draft().sku);
        const kept = current.map((v) =>
          !v.options.length && orphans.length === 1 && fresh.length
            ? {
                ...v,
                options: fresh[0].options,
                sku: !normalizeSku(v.sku) || normalizeSku(v.sku) === productSku ? fresh[0].sku : v.sku,
              }
            : v,
        );
        const added = (orphans.length === 1 ? fresh.slice(1) : fresh).map((c) => newVariant(c.options, c.sku));
        this.state.patch({ variants: [...kept, ...added] });
        if (!fresh.length) this.generateError.set('כל השילובים כבר קיימים.');
      },
      error: (error: unknown) => {
        this.generating.set(false);
        this.generateError.set(error instanceof ApiError ? error.title : 'לא הצלחנו ליצור את השילובים.');
      },
    });
  }

  /** משנה שדה בווריאציה (לפי המיקום שלה ברשימה). */
  protected setVariant(index: number, changes: Partial<ProductVariantData>): void {
    const variants = [...this.state.draft().variants];
    variants[index] = { ...(variants[index] ?? newVariant()), ...changes };
    this.state.patch({ variants });
  }

  /** משנה את שורת המחיר היחידה (במוצר בלי מאפייני וריאציה), ויוצר אותה אם עוד אין. */
  protected setSingle(changes: Partial<ProductVariantData>): void {
    this.setVariant(0, changes);
  }

  /** מסיר וריאציה. */
  protected removeVariant(index: number): void {
    this.state.patch({ variants: this.state.draft().variants.filter((_, i) => i !== index) });
  }

  /** שמות הערכים של וריאציה ("אגוז · 160×200"). */
  protected optionLabels(variant: ProductVariantData): string {
    const fields = this.state.variantAttributes();
    return variant.options
      .map((o) => fields.find((f) => f.attributeId === o.attributeId)?.options.find((x) => x.id === o.optionId)?.label)
      .filter(Boolean)
      .join(' · ');
  }

  /** המיקום של אפשרות מחיר ברשימה של המוצר (להודעת השגיאה של השרת), או ‎-1. */
  protected priceOptionIndex(attributeId: number, optionId: number): number {
    return this.state.draft().priceOptions.findIndex((p) => p.attributeId === attributeId && p.optionId === optionId);
  }

  /** אפשרות המחיר של ערך, אם היא מוצעת במוצר. */
  protected priceOption(attributeId: number, optionId: number) {
    return this.state.draft().priceOptions.find((p) => p.attributeId === attributeId && p.optionId === optionId) ?? null;
  }

  /** מציע או מפסיק להציע ערך של אפשרות מחיר, או משנה את התוספת והזמינות שלו. */
  protected setPriceOption(
    attributeId: number,
    optionId: number,
    changes: { offered?: boolean; priceDelta?: number | null; isAvailable?: boolean },
  ): void {
    const current = this.priceOption(attributeId, optionId);
    const all = this.state.draft().priceOptions;
    const same = (p: { attributeId: number; optionId: number }) => p.attributeId === attributeId && p.optionId === optionId;
    if (changes.offered === false) {
      this.state.patch({ priceOptions: all.filter((p) => !same(p)) });
      return;
    }
    const next = {
      attributeId,
      optionId,
      priceDelta: changes.priceDelta ?? current?.priceDelta ?? 0,
      isAvailable: changes.isAvailable ?? current?.isAvailable ?? true,
    };
    // In place, so the order (and the unsaved-changes check) stays as it was.
    this.state.patch({ priceOptions: current ? all.map((p) => (same(p) ? next : p)) : [...all, next] });
  }

  /** מוסיף תוספת ריקה. */
  protected addAddon(): void {
    this.state.patch({ addons: [...this.state.draft().addons, { id: null, name: '', priceDelta: 0, isActive: true }] });
  }

  /** משנה תוספת. */
  protected setAddon(index: number, changes: Partial<ProductAddonData>): void {
    const addons = [...this.state.draft().addons];
    addons[index] = { ...addons[index], ...changes };
    this.state.patch({ addons });
  }

  /** מסיר תוספת. */
  protected removeAddon(index: number): void {
    this.state.patch({ addons: this.state.draft().addons.filter((_, i) => i !== index) });
  }
}
