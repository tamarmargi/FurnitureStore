import { Cart, CartLine } from '../../models/cart.model';

/** שורת סל לבדיקות (ספה אחת במחיר מלא), עם השדות שניתנו במקום ברירת המחדל. */
export function cartLine(overrides: Partial<CartLine> = {}): CartLine {
  return {
    id: 1,
    productId: 10,
    productName: 'ספה דגם ונציה',
    slug: 'venice',
    imageUrl: null,
    variantId: 100,
    sku: 'V-1',
    choices: [{ name: 'צבע', value: 'אפור', priceDelta: 0 }],
    addons: [],
    quantity: 1,
    unitPrice: 3990,
    regularUnitPrice: 3990,
    lineTotal: 3990,
    lineSavings: 0,
    deliveryFee: 150,
    issue: null,
    issueMessage: null,
    ...overrides,
  };
}

/** סל לבדיקות: השורות שניתנו, וסכומים פשוטים מהן אם לא נקבעו אחרת. */
export function cartOf(lines: CartLine[], overrides: Partial<Cart> = {}): Cart {
  const subtotal = lines.reduce((sum, l) => sum + l.lineTotal, 0);
  const delivery = lines.reduce((sum, l) => sum + l.deliveryFee, 0);
  return {
    lines,
    itemCount: lines.reduce((sum, l) => sum + l.quantity, 0),
    subtotal,
    savings: lines.reduce((sum, l) => sum + l.lineSavings, 0),
    deliveryTotal: delivery,
    total: subtotal + delivery,
    canCheckout: lines.length > 0 && lines.every((l) => !l.issue),
    discount: 0,
    coupon: null,
    ...overrides,
  };
}
