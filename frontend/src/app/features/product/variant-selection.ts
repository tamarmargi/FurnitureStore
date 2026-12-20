import {
  PriceOptionGroup,
  ProductAddon,
  ProductVariant,
  VariantAttribute,
} from '../../models/product-details.model';

/** The chosen value per variant attribute: attribute id → option id. */
export type Selection = Readonly<Record<number, number>>;

/** בוחר את הווריאציה הזולה ביותר שאפשר לקנות (D51); כשאין כזו, את הזולה מכולן, וכשאין מחירים את הראשונה. */
export function cheapestVariant(variants: readonly ProductVariant[]): ProductVariant | null {
  const pool = variants.some((v) => v.isAvailable)
    ? variants.filter((v) => v.isAvailable)
    : variants;
  return pool.reduce<ProductVariant | null>(
    (best, v) => (best === null || (v.price ?? Infinity) < (best.price ?? Infinity) ? v : best),
    null,
  );
}

/** הופך וריאציה לבחירה: לכל מאפיין וריאציה, הערך שלה בו. */
export function selectionOf(
  variant: ProductVariant,
  attributes: readonly VariantAttribute[],
): Selection {
  const selection: Record<number, number> = {};
  for (const attribute of attributes) {
    const option = attribute.options.find((o) => variant.optionIds.includes(o.id));
    if (option) selection[attribute.id] = option.id;
  }
  return selection;
}

/** הווריאציה שמתאימה בדיוק לבחירה (ערך בכל מאפיין), או null כשהצירוף לא קיים. */
export function findVariant(
  variants: readonly ProductVariant[],
  attributes: readonly VariantAttribute[],
  selection: Selection,
): ProductVariant | null {
  if (attributes.some((a) => selection[a.id] === undefined)) return null;
  return (
    variants.find((v) => attributes.every((a) => v.optionIds.includes(selection[a.id]))) ?? null
  );
}

/**
 * האם ערך זמין לצד מה שכבר נבחר במאפיינים האחרים: קיימת וריאציה שאפשר לקנות עם הערך הזה ועם שאר הבחירות.
 * ערך שלא זמין בצירוף הזה עדיין לחיץ (הבחירה תעבור לצירוף זמין אחר); ערך שאזל בכל הווריאציות לא לחיץ (F07).
 */
export function isCombinable(
  variants: readonly ProductVariant[],
  attributes: readonly VariantAttribute[],
  selection: Selection,
  attributeId: number,
  optionId: number,
): boolean {
  return variants.some(
    (v) =>
      v.isAvailable &&
      v.optionIds.includes(optionId) &&
      attributes.every(
        (a) =>
          a.id === attributeId ||
          selection[a.id] === undefined ||
          v.optionIds.includes(selection[a.id]),
      ),
  );
}

/**
 * בוחר ערך במאפיין. אם הצירוף עם שאר הבחירות קיים וזמין, רק הערך משתנה; אחרת עוברים לווריאציה הזמינה עם הערך
 * הזה ששומרת הכי הרבה מהבחירות הקודמות, ובשוויון הזולה מהן.
 */
export function selectOption(
  variants: readonly ProductVariant[],
  attributes: readonly VariantAttribute[],
  selection: Selection,
  attributeId: number,
  optionId: number,
): Selection {
  const next = { ...selection, [attributeId]: optionId };
  const exact = findVariant(variants, attributes, next);
  if (exact?.isAvailable) return next;

  const candidates = variants.filter((v) => v.isAvailable && v.optionIds.includes(optionId));
  if (!candidates.length) return next;
  const kept = (v: ProductVariant) =>
    attributes.filter((a) => v.optionIds.includes(selection[a.id])).length;
  const best = candidates.reduce((a, b) =>
    kept(b) > kept(a) || (kept(b) === kept(a) && (b.price ?? Infinity) < (a.price ?? Infinity))
      ? b
      : a,
  );
  return selectionOf(best, attributes);
}

/** בחירת ברירת מחדל באפשרויות מחיר (ידיות, רגליים): בכל קבוצה הערך הזמין עם התוספת הנמוכה (חובה לבחור אחד, D26). */
export function defaultPriceOptions(groups: readonly PriceOptionGroup[]): Selection {
  const selection: Record<number, number> = {};
  for (const group of groups) {
    const available = group.options.filter((o) => o.isAvailable);
    const cheapest = available.reduce<(typeof available)[number] | null>(
      (best, o) => (best === null || (o.priceDelta ?? 0) < (best.priceDelta ?? 0) ? o : best),
      null,
    );
    if (cheapest) selection[group.attributeId] = cheapest.id;
  }
  return selection;
}

/**
 * המחיר ליחידה לתצוגה בלבד: מחיר הווריאציה ועוד התוספות של האפשרויות והתוספות שנבחרו, כולם מספרים שהשרת חישב.
 * הסל והקופה מחושבים מחדש בשרת (D26); כאן רק מציגים ללקוח מה יקבל. null במוצר "מחיר לפי הצעה".
 */
export function unitPrice(
  variant: ProductVariant | null,
  groups: readonly PriceOptionGroup[],
  priceOptions: Selection,
  addons: readonly ProductAddon[],
  addonIds: readonly number[],
): number | null {
  if (variant?.price == null) return null;
  const options = groups
    .map((g) => g.options.find((o) => o.id === priceOptions[g.attributeId])?.priceDelta ?? 0)
    .reduce((sum, d) => sum + d, 0);
  const extras = addons
    .filter((a) => addonIds.includes(a.id))
    .reduce((sum, a) => sum + (a.priceDelta ?? 0), 0);
  return variant.price + options + extras;
}
