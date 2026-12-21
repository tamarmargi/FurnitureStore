/** Order statuses as the API names them (D31 transitions are decided on the server). */
export type OrderStatusName =
  | 'PendingPayment'
  | 'Paid'
  | 'InProduction'
  | 'ReadyForDelivery'
  | 'DeliveryScheduled'
  | 'Delivered'
  | 'Cancelled'
  | 'Returned';

/** The payment column in the admin order list (F34). */
export type PaymentState = 'NeedsAttention' | 'PaidCancelled' | 'Approved' | 'Pending' | 'None';

/** A row in GET /api/admin/orders. */
export interface AdminOrderListItem {
  id: number;
  orderNumber: number;
  createdAt: string;
  customerName: string;
  phone: string;
  city: string;
  total: number;
  status: OrderStatusName;
  isPaid: boolean;
  /** yyyy-MM-dd. */
  deliveryDate: string | null;
  deliveryWindow: string | null;
  hasInternalNotes: boolean;
  needsAttention: boolean;
  paymentState: PaymentState;
  installments: number;
  rowVersion: string;
}

/** A page of a list (PagedResult on the server). */
export interface Paged<T> {
  items: T[];
  page: number;
  pageSize: number;
  total: number;
  hasMore: boolean;
}

/** GET /api/admin/orders/{id}: the order screen. */
export interface AdminOrderDetails {
  id: number;
  orderNumber: number;
  status: OrderStatusName;
  /** The status buttons to show, from the server's transition table. */
  allowedNextStatuses: OrderStatusName[];
  createdAt: string;
  updatedAt: string;
  paidAt: string | null;
  cancelledAt: string | null;
  refund: AdminRefund | null;
  customer: AdminOrderCustomer;
  subtotal: number;
  discount: number;
  deliveryFee: number;
  total: number;
  installments: number;
  couponCode: string | null;
  deliveryDate: string | null;
  deliveryWindow: string | null;
  internalNotes: string | null;
  rowVersion: string;
  items: AdminOrderItem[];
  payments: AdminPayment[];
}

export interface AdminRefund {
  refundedAmount: number;
  cancellationFee: number;
  refundedAt: string | null;
}

export interface AdminOrderCustomer {
  firstName: string;
  lastName: string;
  phone: string;
  email: string;
  city: string;
  street: string;
  floor: string | null;
  hasElevator: boolean;
  deliveryNotes: string | null;
}

export interface AdminOrderItem {
  productId: number | null;
  name: string;
  sku: string;
  /** The choices as readable text. */
  options: string;
  unitPrice: number;
  quantity: number;
  lineTotal: number;
}

/** A Nedarim Plus transaction (F34), in the order screen and in the payments to check. */
export interface AdminPayment {
  id: number;
  orderId: number | null;
  orderNumber: number | null;
  transactionId: string;
  amount: number;
  installments: number;
  approvalNumber: string | null;
  status: 'Approved' | 'Rejected' | 'AmountMismatch' | 'Unverified';
  source: 'Callback' | 'Reconciliation';
  attentionReason: string;
  needsAttention: boolean;
  receivedAt: string;
  resolvedAt: string | null;
  resolvedBy: string | null;
  resolutionNote: string | null;
  rowVersion: string;
}

/** A row in the order's status history (R7). */
export interface OrderHistoryEntry {
  previousStatus: OrderStatusName | null;
  newStatus: OrderStatusName;
  changedAt: string;
  changedBy: string;
  note: string | null;
}

/** PATCH /api/admin/orders/{id}/status. */
export interface UpdateOrderStatusRequest {
  newStatus: OrderStatusName;
  rowVersion: string;
  note?: string | null;
  deliveryDate?: string | null;
  deliveryWindow?: string | null;
  refundedAmount?: number | null;
  cancellationFee?: number | null;
}

/** PATCH /api/admin/orders/{id}: every field left out stays as it is; internalNotes "" clears the notes. */
export interface UpdateOrderDetailsRequest {
  rowVersion: string;
  internalNotes?: string | null;
  deliveryDate?: string | null;
  deliveryWindow?: string | null;
  refundedAmount?: number | null;
  cancellationFee?: number | null;
}

/** The answer to a bulk action: a result per order (R8, partial success). */
export interface BulkUpdateResult {
  updated: number;
  failed: number;
  results: BulkItemResult[];
}

export interface BulkItemResult {
  id: number;
  result: string;
  rowVersion: string | null;
  currentStatus: string | null;
  error: string | null;
}

/** The list's filters, as the API takes them. */
export interface AdminOrderQuery {
  /** Empty = orders to handle (the server's default); ['all'] = everything. */
  status: string[];
  q: string | null;
  from: string | null;
  to: string | null;
  sort: 'createdAt' | 'orderNumber' | 'total' | 'deliveryDate' | null;
  dir: 'asc' | 'desc' | null;
  page: number;
}
