/**
 * POST /api/orders (F16): the customer's details and the delivery address. The amount is never sent: the server
 * prices the cart and locks the total in the order (R5). acceptTerms = the terms and cancellation policy box.
 */
export interface CreateOrderRequest {
  firstName: string;
  lastName: string;
  phone: string;
  email: string;
  city: string;
  street: string;
  floor: string | null;
  hasElevator: boolean;
  deliveryNotes: string | null;
  acceptTerms: boolean;
}

/** The order created, waiting for payment (201): its number, the secret link token (D15) and the payment data. */
export interface Checkout {
  orderNumber: number;
  publicToken: string;
  total: number;
  payment: PaymentRequest;
}

/**
 * The Nedarim Plus payment window (D82): the address of the window for the transaction the server opened (the
 * amount is locked there), or null when Nedarim Plus was not available and the customer can try again; up to 12
 * installments (F17).
 */
export interface PaymentRequest {
  frameUrl: string | null;
  maxInstallments: number;
}

/** Processing = waiting for the payment confirmation; Paid = confirmed; Cancelled = cancelled or returned. */
export type OrderPhase = 'Processing' | 'Paid' | 'Cancelled';

/**
 * GET /api/orders/{token}/status (F18, D30): a summary without personal details — no name, address or phone, and
 * the email masked. installments only once paid.
 */
export interface OrderStatus {
  orderNumber: number;
  phase: OrderPhase;
  createdAt: string;
  subtotal: number;
  deliveryFee: number;
  total: number;
  installments: number | null;
  maskedEmail: string;
  items: OrderStatusItem[];
  discount: number;
  couponCode: string | null;
}

export interface OrderStatusItem {
  name: string;
  options: string;
  quantity: number;
  lineTotal: number;
}

/** GET /api/account/profile (D44): the signed-in customer's details and saved delivery address. */
export interface AccountProfile {
  fullName: string;
  email: string;
  phone: string | null;
  address: SavedAddress | null;
}

export interface SavedAddress {
  city: string;
  street: string;
  floor: string | null;
  hasElevator: boolean;
  notes: string | null;
}
