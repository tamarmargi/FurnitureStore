import { Cart } from '../../models/cart.model';
import { Checkout, CreateOrderRequest } from '../../models/order.model';

/** The details typed at checkout, kept for this tab only (D55): everything but the terms box. */
export type CheckoutDraft = Omit<CreateOrderRequest, 'acceptTerms'>;

const DRAFT_KEY = 'checkout-draft';

/**
 * שומר את מה שהוקלד בקופה עד סגירת הלשונית (sessionStorage), כדי שחזרה לסל לא תמחק את הטופס. כשהדפדפן חוסם
 * אחסון (גלישה פרטית וכו') פשוט לא שומרים.
 */
export function saveCheckoutDraft(storage: Storage | null, draft: CheckoutDraft): void {
  try {
    storage?.setItem(DRAFT_KEY, JSON.stringify(draft));
  } catch {
    // Storage full or blocked: the draft is a convenience only.
  }
}

/** מחזיר את הטיוטה מהלשונית הזו, או null כשאין או שהיא לא תקינה. */
export function loadCheckoutDraft(storage: Storage | null): Partial<CheckoutDraft> | null {
  try {
    const raw = storage?.getItem(DRAFT_KEY);
    const value: unknown = raw ? JSON.parse(raw) : null;
    return value && typeof value === 'object' ? (value as Partial<CheckoutDraft>) : null;
  } catch {
    return null;
  }
}

/** מוחק את הטיוטה (אחרי שההזמנה נוצרה). */
export function clearCheckoutDraft(storage: Storage | null): void {
  try {
    storage?.removeItem(DRAFT_KEY);
  } catch {
    // Nothing to clear when storage is blocked.
  }
}

/** מפצל שם מלא מהחשבון לשם פרטי (המילה הראשונה) ושם משפחה (השאר). */
export function splitFullName(fullName: string): { firstName: string; lastName: string } {
  const [first = '', ...rest] = fullName.trim().split(/\s+/);
  return { firstName: first, lastName: rest.join(' ') };
}

const ORDER_KEY = 'checkout-order';

/**
 * The order made in this tab and still waiting for payment, so a reload or Back shows step 3 again instead of an
 * empty form (sending again would quietly cancel it, D27). No personal details: the order number, the secret link
 * token, the payment data and a fingerprint of the cart it was made from.
 */
export interface PendingCheckout {
  checkout: Checkout;
  cartKey: string;
}

/** שומר בלשונית את ההזמנה שממתינה לתשלום. */
export function savePendingCheckout(storage: Storage | null, pending: PendingCheckout): void {
  try {
    storage?.setItem(ORDER_KEY, JSON.stringify(pending));
  } catch {
    // Storage blocked: a reload simply shows the form again.
  }
}

/** מחזיר את ההזמנה שממתינה לתשלום בלשונית הזו, או null. */
export function loadPendingCheckout(storage: Storage | null): PendingCheckout | null {
  try {
    const raw = storage?.getItem(ORDER_KEY);
    const value = raw ? (JSON.parse(raw) as Partial<PendingCheckout>) : null;
    return value?.checkout?.publicToken && typeof value.cartKey === 'string'
      ? (value as PendingCheckout)
      : null;
  } catch {
    return null;
  }
}

/** שוכח את ההזמנה הממתינה (שולמה, בוטלה, או שהלקוח חזר לשנות פרטים). */
export function clearPendingCheckout(storage: Storage | null): void {
  try {
    storage?.removeItem(ORDER_KEY);
  } catch {
    // Nothing to clear when storage is blocked.
  }
}

/**
 * טביעת אצבע של תוכן הסל: השורות והכמויות. כשהיא משתנה אחרי שההזמנה נוצרה (הוספה, הסרה או שינוי כמות), ההזמנה
 * הנעולה כבר לא מתאימה לסל. שינוי מחיר נבדק בנפרד, מול הסכום הנעול.
 */
export function cartKeyOf(cart: Cart | null): string {
  return cart ? cart.lines.map((l) => `${l.id}x${l.quantity}`).join('|') : '';
}
