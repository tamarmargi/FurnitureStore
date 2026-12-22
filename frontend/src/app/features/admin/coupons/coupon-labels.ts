import { AdminCategoryNode } from '../../../models/admin-product.model';
import { AdminCoupon, CouponState, CouponType } from '../../../models/admin-coupon.model';
import { formatDate } from '../orders/order-labels';

/** The coupon states in words. */
export const COUPON_STATE_LABELS: Record<CouponState, string> = {
  Active: 'פעיל',
  Inactive: 'מושבת',
  Scheduled: 'עוד לא התחיל',
  Expired: 'פג תוקף',
  Exhausted: 'נוצל עד המכסה',
};

/** The list's filter tabs (the API's `state`). */
export const COUPON_TABS = [
  { key: null, label: 'הכול' },
  { key: 'active', label: 'אפשר להשתמש עכשיו' },
  { key: 'inactive', label: 'לא פעילים' },
] as const;

/** The discount types. */
export const COUPON_TYPES: readonly { key: CouponType; label: string }[] = [
  { key: 'Percent', label: 'אחוז הנחה' },
  { key: 'FixedAmount', label: 'סכום קבוע (₪)' },
];

/** A code: 4–30 English letters, digits and single dashes between them (stored in capitals), as on the server. */
export const CODE_PATTERN = /^(?=.{4,30}$)[A-Z0-9]+(-[A-Z0-9]+)*$/;

/** The letters a generated code uses: no 0/O or 1/I/L, so a customer reads it right. */
const CODE_LETTERS = 'ABCDEFGHJKMNPQRSTUVWXYZ23456789';

/** ההנחה במילים: "15%" או "200 ₪". */
export function discountText(c: Pick<AdminCoupon, 'type' | 'value'>): string {
  return c.type === 'Percent' ? `${c.value}%` : `${c.value.toLocaleString('he-IL')} ₪`;
}

/** תקופת התוקף במילים ("תמיד" כשאין הגבלה). */
export function validityText(c: Pick<AdminCoupon, 'validFrom' | 'validTo'>): string {
  if (!c.validFrom && !c.validTo) return 'תמיד';
  if (!c.validTo) return `מ-${formatDate(c.validFrom!)}`;
  if (!c.validFrom) return `עד ${formatDate(c.validTo)}`;
  return `${formatDate(c.validFrom)} – ${formatDate(c.validTo)}`;
}

/** השימוש במילים: "3 מתוך 50" או רק "3" כשאין מכסה. */
export function usageText(c: Pick<AdminCoupon, 'usedCount' | 'usageLimit'>): string {
  return c.usageLimit ? `${c.usedCount} מתוך ${c.usageLimit}` : String(c.usedCount);
}

/** מנקה קוד כמו בשרת: בלי רווחים מסביב, באותיות גדולות. */
export function normalizeCode(code: string): string {
  return code.trim().toUpperCase();
}

/** קוד אקראי קריא: תחילית ומקף ו-4 תווים (למשל FINISH-7K2Q), בלי תווים שקל לבלבל. */
export function randomCode(prefix = 'FINISH', random: () => number = Math.random): string {
  let tail = '';
  for (let i = 0; i < 4; i++) tail += CODE_LETTERS[Math.floor(random() * CODE_LETTERS.length)];
  return `${prefix}-${tail}`;
}

/** עץ הקטגוריות כרשימה שטוחה לפי הסדר, עם רמה להזחה (לבחירת קטגוריה). */
export function flattenCategories(nodes: readonly AdminCategoryNode[], level = 0): { id: number; name: string; level: number }[] {
  return nodes.flatMap((n) => [{ id: n.id, name: n.name, level }, ...flattenCategories(n.children, level + 1)]);
}
