/** GET /api/cart: the parts the header uses. The cart page (T-31) adds the lines, coupon and delivery. */
export interface CartSummary {
  itemCount: number;
  total: number;
}
