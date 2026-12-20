/** GET /api/cart: the parts the header uses. The cart page (T-31) adds the lines, coupon and delivery. */
export interface CartSummary {
  itemCount: number;
  total: number;
}

/** POST /api/cart/items: the variant, quantity, chosen price options (one per group) and add-ons. */
export interface AddCartItemRequest {
  variantId: number;
  quantity: number;
  priceOptionIds: number[];
  addonIds: number[];
}
