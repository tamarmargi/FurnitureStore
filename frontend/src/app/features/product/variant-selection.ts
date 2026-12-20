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

/**
 * The server keeps up to 10 choices on a lead, each name and value up to 100 characters and 2,000 in all as JSON
 * (CreateLeadRequestValidator). Shorter here, so the choices can never be the reason a customer cannot send.
 */
const MAX_LEAD_OPTIONS = 10;
const MAX_LEAD_NAME_LENGTH = 60;
const MAX_LEAD_VALUE_LENGTH = 80;
const MAX_LEAD_JSON_LENGTH = 2000;

/** אורך הטקסט כפי שהשרת שומר אותו ב-JSON: תווים כמו " < > & ' + ` \ נשמרים כ-\u00XX (6 תווים). */
function jsonLength(text: string): number {
  return text.length + 5 * (text.match(/["<>&'+`\\]/g)?.length ?? 0);
}

/** מקצר טקסט בלי לחתוך תו לשניים (למשל אימוג'י). */
function clip(text: string, max: number): string {
  return Array.from(text.trim()).slice(0, max).join('').trim();
}

/**
 * הבחירות הנוכחיות בעמוד המוצר לצירוף לפנייה ("צבע": "אפור", "ידיות": "זהב", "תוספות": "פינוי רהיט ישן"), כדי שבעלת
 * החנות תדע על מה שואלים. עד 10 בחירות, מקוצרות לאורך שהשרת מקבל, בלי שמות כפולים.
 */
export function leadOptionsOf(
  attributes: readonly VariantAttribute[],
  selection: Selection,
  priceGroups: readonly PriceOptionGroup[],
  priceSelection: Selection,
  addons: readonly ProductAddon[],
  addonIds: readonly number[],
): Record<string, string> {
  const pairs: [string, string | undefined][] = [
    ...attributes.map(
      (a): [string, string | undefined] => [a.name, a.options.find((o) => o.id === selection[a.id])?.label],
    ),
    ...priceGroups.map(
      (g): [string, string | undefined] => [
        g.name,
        g.options.find((o) => o.id === priceSelection[g.attributeId])?.label,
      ],
    ),
    [
      'תוספות',
      addons
        .filter((a) => addonIds.includes(a.id))
        .map((a) => a.name)
        .join(', ') || undefined,
    ],
  ];
  const result: Record<string, string> = {};
  // {} plus, per choice, the quotes around the name and the value, a colon and a comma.
  let length = 2;
  for (const [name, value] of pairs) {
    const key = clip(name, MAX_LEAD_NAME_LENGTH);
    const text = clip(value ?? '', MAX_LEAD_VALUE_LENGTH);
    if (!key || !text || key in result) continue;
    if (Object.keys(result).length === MAX_LEAD_OPTIONS) break;
    const added = jsonLength(key) + jsonLength(text) + 6;
    if (length + added > MAX_LEAD_JSON_LENGTH) break;
    result[key] = text;
    length += added;
  }
  return result;
}
