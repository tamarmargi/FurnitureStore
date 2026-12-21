import {
  AdminCategoryNode,
  AdminProductListItem,
  BulkProductAction,
  ProductStatusName,
} from '../../../models/admin-product.model';

/** The status names the admin sees. */
export const PRODUCT_STATUS_LABELS: Record<ProductStatusName, string> = {
  Draft: 'טיוטה',
  Published: 'מוצג באתר',
  Hidden: 'מוסתר',
};

/** What an action on several products needs besides the products themselves. */
export type BulkInput = 'percent' | 'category' | 'none';

/** An action in the bulk menu: its label, what it asks for, and its limits (the server's, D38). */
export interface BulkActionInfo {
  action: BulkProductAction;
  label: string;
  input: BulkInput;
  /** The percent field's label, range and hint. */
  percentLabel?: string;
  min?: number;
  max?: number;
  danger?: boolean;
}

export const BULK_ACTIONS: readonly BulkActionInfo[] = [
  { action: 'changePrice', label: 'שינוי מחיר באחוזים', input: 'percent', percentLabel: 'שינוי ב-% (למשל 10 או ‎-5)', min: -90, max: 500 },
  { action: 'setSale', label: 'מבצע: הנחה באחוזים', input: 'percent', percentLabel: 'אחוז הנחה', min: 1, max: 95 },
  { action: 'removeSale', label: 'ביטול המבצע', input: 'none' },
  { action: 'addCategory', label: 'הוספה לקטגוריה', input: 'category' },
  { action: 'removeCategory', label: 'הסרה מקטגוריה', input: 'category' },
  { action: 'moveCategory', label: 'העברה לקטגוריה (במקום הקיימות)', input: 'category' },
  { action: 'hide', label: 'הסתרה מהאתר', input: 'none' },
  { action: 'show', label: 'הצגה באתר', input: 'none' },
  { action: 'delete', label: 'מחיקה', input: 'none', danger: true },
];

/** מחיר אחרי שינוי באחוזים, מעוגל לשקל, לפחות שקל אחד (כמו BulkPricing.ChangePrice בשרת). */
export function changedPrice(price: number, percent: number): number {
  return price === 0 ? 0 : Math.max(1, percentOf(price, 100 + percent));
}

/** מחיר מבצע לפי אחוז הנחה, או null כשאחרי העיגול הוא לא נמוך מהמחיר (כמו BulkPricing.SalePrice בשרת). */
export function salePrice(price: number, discountPercent: number): number | null {
  const sale = Math.max(1, percentOf(price, 100 - discountPercent));
  return sale < price ? sale : null;
}

/**
 * price × factor% מעוגל לשקל שלם, חצי הרחק מאפס, בחשבון שלמים מדויק (אגורות × מאיות אחוז) — כמו ה-decimal של
 * השרת. בחשבון רגיל (float) תוצאה של בדיוק חצי שקל יוצאת לפעמים קצת פחות, ומתעגלת למטה.
 */
function percentOf(price: number, factorPercent: number): number {
  const units = Math.round(price * 100) * Math.round(factorPercent * 100); // shekel × 10^6
  const whole = Math.trunc(units / 1_000_000);
  const rest = Math.abs(units - whole * 1_000_000);
  return whole + (rest >= 500_000 ? Math.sign(units) : 0);
}

/** An example for the confirm window: one product's price before and after. */
export interface PriceExample {
  name: string;
  before: number;
  after: number;
}

/**
 * דוגמה לחלון האישור: המוצר הראשון שיש לו מחיר ושהפעולה משנה אותו, והמחיר הרגיל הנמוך שלו לפני ואחרי. null כשאין
 * מוצר כזה, או כשהאחוז לא תקין.
 */
export function priceExample(
  action: BulkProductAction,
  percent: number | null,
  products: readonly AdminProductListItem[],
): PriceExample | null {
  if (percent === null || !Number.isFinite(percent)) return null;
  if (action !== 'changePrice' && action !== 'setSale') return null;
  for (const product of products) {
    const before = product.minPrice;
    if (product.saleType !== 'Purchase' || before === null || before <= 0) continue;
    const after = action === 'changePrice' ? changedPrice(before, percent) : salePrice(before, percent);
    if (after !== null) return { name: product.name, before, after };
  }
  return null;
}

/** A category in a flat list for a select, with its depth for indenting. */
export interface CategoryOption {
  id: number;
  /** The name with "— " per level, for a select. */
  label: string;
  /** The name alone (with "(מוסתרת)" for a hidden category). */
  name: string;
  depth: number;
}

/** משטח את עץ הקטגוריות לרשימה לפי הסדר, עם רווח לפני כל רמה ("— " לכל רמה). */
export function categoryOptions(nodes: readonly AdminCategoryNode[], depth = 0): CategoryOption[] {
  return nodes.flatMap((node) => {
    const name = `${node.name}${node.isVisible ? '' : ' (מוסתרת)'}`;
    return [{ id: node.id, label: `${'— '.repeat(depth)}${name}`, name, depth }, ...categoryOptions(node.children, depth + 1)];
  });
}
