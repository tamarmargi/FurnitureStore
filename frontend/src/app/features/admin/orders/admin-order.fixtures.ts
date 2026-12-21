import { AdminOrderDetails, AdminOrderListItem, Paged } from '../../../models/admin-order.model';

/** הזמנה מלאה לבדיקה: שולמה, עם פריט אחד ועסקה אחת. */
export function orderDetails(overrides: Partial<AdminOrderDetails> = {}): AdminOrderDetails {
  return {
    id: 7,
    orderNumber: 177007,
    status: 'Paid',
    allowedNextStatuses: ['InProduction', 'ReadyForDelivery', 'Cancelled'],
    createdAt: '2026-12-20T08:00:00Z',
    updatedAt: '2026-12-20T08:05:00Z',
    paidAt: '2026-12-20T08:05:00Z',
    cancelledAt: null,
    refund: null,
    customer: {
      firstName: 'רחל',
      lastName: 'כהן',
      phone: '050-1234567',
      email: 'r@b.co',
      city: 'בני ברק',
      street: 'רבי עקיבא 10',
      floor: '3',
      hasElevator: true,
      deliveryNotes: null,
    },
    subtotal: 4400,
    discount: 0,
    deliveryFee: 100,
    total: 4500,
    installments: 3,
    couponCode: null,
    deliveryDate: null,
    deliveryWindow: null,
    internalNotes: null,
    rowVersion: 'rv1',
    items: [
      {
        productId: 5,
        name: 'מיטה זוגית',
        sku: 'BD-1',
        options: 'צבע: אגוז',
        unitPrice: 4400,
        quantity: 1,
        lineTotal: 4400,
      },
    ],
    payments: [],
    ...overrides,
  };
}

/** שורת הזמנה לבדיקה. */
export function orderRow(id: number, overrides: Partial<AdminOrderListItem> = {}): AdminOrderListItem {
  return {
    id,
    orderNumber: 177000 + id,
    createdAt: '2026-12-21T10:00:00Z',
    customerName: 'רחל כהן',
    phone: '050-1234567',
    city: 'בני ברק',
    total: 4500,
    status: 'Paid',
    isPaid: true,
    deliveryDate: null,
    deliveryWindow: null,
    hasInternalNotes: false,
    needsAttention: false,
    paymentState: 'Approved',
    installments: 1,
    rowVersion: `rv${id}`,
    ...overrides,
  };
}

/** עמוד של הזמנות לבדיקה. */
export function pageOf(items: AdminOrderListItem[], total = items.length): Paged<AdminOrderListItem> {
  return { items, page: 1, pageSize: 25, total, hasMore: total > items.length };
}
