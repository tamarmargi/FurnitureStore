import { OrderStatusName, PaymentState } from '../../../models/admin-order.model';

/** The status names the admin sees (the same words as the server's OrderStatusTransitions.Label). */
export const ORDER_STATUS_LABELS: Record<OrderStatusName, string> = {
  PendingPayment: 'ממתינה לתשלום',
  Paid: 'שולמה',
  InProduction: 'בייצור',
  ReadyForDelivery: 'מוכנה להובלה',
  DeliveryScheduled: 'תואמה הובלה',
  Delivered: 'נמסרה',
  Cancelled: 'בוטלה',
  Returned: 'הוחזרה',
};

/** The button that moves an order to a status ("להעביר לייצור"), in the order panel. */
export const STATUS_ACTION_LABELS: Record<OrderStatusName, string> = {
  PendingPayment: 'ממתינה לתשלום',
  Paid: 'סימון כשולמה',
  InProduction: 'העברה לייצור',
  ReadyForDelivery: 'מוכנה להובלה',
  DeliveryScheduled: 'תיאום הובלה',
  Delivered: 'נמסרה ללקוח',
  Cancelled: 'ביטול ההזמנה',
  Returned: 'החזרה',
};

/** A tab above the order list (D59): its address key, label and the statuses it asks the API for. */
export interface OrderTab {
  key: string;
  label: string;
  /** Empty = the server's default (orders to handle); ['all'] = every order. */
  status: string[];
}

export const ORDER_TABS: readonly OrderTab[] = [
  { key: 'todo', label: 'לטיפול', status: [] },
  { key: 'waiting', label: 'ממתינות לתיאום', status: ['Paid', 'InProduction', 'ReadyForDelivery'] },
  { key: 'paid', label: 'שולמו', status: ['Paid'] },
  { key: 'production', label: 'בייצור', status: ['InProduction'] },
  { key: 'ready', label: 'מוכנות להובלה', status: ['ReadyForDelivery'] },
  { key: 'scheduled', label: 'תואמה הובלה', status: ['DeliveryScheduled'] },
  { key: 'delivered', label: 'נמסרו', status: ['Delivered'] },
  { key: 'pending', label: 'ממתינות לתשלום', status: ['PendingPayment'] },
  { key: 'closed', label: 'בוטלו והוחזרו', status: ['Cancelled', 'Returned'] },
  { key: 'all', label: 'הכול', status: ['all'] },
];

/** The statuses a bulk action can set: those that need nothing per order (no date, note or refund, D31). */
export const BULK_STATUSES: readonly OrderStatusName[] = ['InProduction', 'ReadyForDelivery', 'Delivered'];

/** The payment column in the list. */
export const PAYMENT_STATE_LABELS: Record<PaymentState, string> = {
  NeedsAttention: 'לבדיקה',
  PaidCancelled: 'שולמה ובוטלה',
  Approved: 'שולמה',
  Pending: 'ממתינה',
  None: '—',
};

/** Why a transaction needs the admin (D14, D28). */
export const ATTENTION_REASON_LABELS: Record<string, string> = {
  None: 'תקינה',
  PaidAfterCancel: 'שולמה אחרי שההזמנה בוטלה',
  DuplicatePayment: 'תשלום כפול על אותה הזמנה',
  OutOfStock: 'המלאי אזל בזמן התשלום',
  NoMatchingOrder: 'אין הזמנה מתאימה',
  MissingCallback: 'שולמה בלי הודעה מנדרים פלוס',
  NonceMismatch: 'פרטי האימות לא תואמים',
  AmountMismatch: 'הסכום לא תואם להזמנה',
  TemporaryTransaction: 'עסקה זמנית, עוד לא חויבה',
};

/** The transaction result from Nedarim Plus. */
export const PAYMENT_STATUS_LABELS: Record<string, string> = {
  Approved: 'אושרה',
  Rejected: 'נדחתה',
  AmountMismatch: 'סכום שונה',
  Unverified: 'לא אומתה',
};

const dateTimeFormat = new Intl.DateTimeFormat('he-IL', {
  timeZone: 'Asia/Jerusalem',
  day: '2-digit',
  month: '2-digit',
  year: 'numeric',
  hour: '2-digit',
  minute: '2-digit',
});

/** תאריך ושעה בשעון ישראל, מזמן UTC של השרת. */
export function formatDateTime(utc: string): string {
  return dateTimeFormat.format(new Date(utc));
}

/** תאריך בלי שעה ("2026-12-24" → "24.12.2026"), כמו שהוא — בלי המרת אזור זמן. */
export function formatDate(date: string): string {
  const [year, month, day] = date.split('-');
  return `${day}.${month}.${year}`;
}

/** התאריך של היום בשעון ישראל, בפורמט yyyy-MM-dd (לשדות תאריך). */
export function todayInIsrael(now = new Date()): string {
  return new Intl.DateTimeFormat('en-CA', { timeZone: 'Asia/Jerusalem' }).format(now);
}
