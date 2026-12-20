/**
 * GET /api/cart and every cart change (R4): the cart with the prices the server computed now. Subtotal = the lines,
 * discount = the coupon, deliveryTotal = delivery for all products (F30), total = subtotal − discount + delivery,
 * VAT included. A line with an issue is not counted and canCheckout stays false until it is handled; the same for
 * a coupon that does not apply (coupon.issue), until it is removed.
 */
export interface Cart {
  lines: CartLine[];
  itemCount: number;
  subtotal: number;
  savings: number;
  deliveryTotal: number;
  total: number;
  canCheckout: boolean;
  discount: number;
  coupon: CartCoupon | null;
}

/** What the header shows: the number of items and the total. */
export type CartSummary = Pick<Cart, 'itemCount' | 'total'>;

/**
 * A cart line. unitPrice = the price actually paid per unit with options and add-ons; regularUnitPrice = the same
 * without the sale. issue: ProductUnavailable, OutOfStock, QuantityUnavailable or OptionUnavailable, with a message.
 */
export interface CartLine {
  id: number;
  productId: number;
  productName: string;
  slug: string;
  imageUrl: string | null;
  variantId: number;
  sku: string;
  choices: CartChoice[];
  addons: CartAddon[];
  quantity: number;
  unitPrice: number;
  regularUnitPrice: number;
  lineTotal: number;
  lineSavings: number;
  deliveryFee: number;
  issue: string | null;
  issueMessage: string | null;
}

/** A choice on the line: a variant value ("צבע: אפור") or a price option ("ידיות: זהב", with its extra). */
export interface CartChoice {
  name: string;
  value: string;
  priceDelta: number;
}

export interface CartAddon {
  id: number;
  name: string;
  priceDelta: number;
}

/** The coupon in the cart (F32, D41); when it does not apply now, issue and a message for the customer. */
export interface CartCoupon {
  code: string;
  discount: number;
  issue: string | null;
  issueMessage: string | null;
}

/** POST /api/cart/items: the variant, quantity, chosen price options (one per group) and add-ons. */
export interface AddCartItemRequest {
  variantId: number;
  quantity: number;
  priceOptionIds: number[];
  addonIds: number[];
}
