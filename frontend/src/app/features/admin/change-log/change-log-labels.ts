import { ChangeLogEntry } from '../../../models/admin-change-log.model';
import { HISTORY_ACTIONS, historyFieldLabel } from '../products/edit/components/history-tab/history-tab';

/** The kinds of item in the log, in the filter's order (the server's names). */
export const CHANGE_LOG_TYPES: readonly { key: string; label: string }[] = [
  { key: 'Product', label: 'מוצר' },
  { key: 'Category', label: 'קטגוריה' },
  { key: 'CategoryAttributes', label: 'מאפייני קטגוריה' },
  { key: 'Attribute', label: 'מאפיין' },
  { key: 'Coupon', label: 'קופון' },
  { key: 'StoreDetails', label: 'פרטי החנות' },
  { key: 'TopBar', label: 'פס עליון' },
  { key: 'Banner', label: 'באנר' },
  { key: 'ContentPage', label: 'עמוד תוכן' },
  { key: 'AdminUser', label: 'משתמש ניהול' },
];

/** The actions in words: the products' own (as in their history tab) and the rest. */
export const CHANGE_LOG_ACTIONS: Record<string, string> = {
  ...HISTORY_ACTIONS,
  Deleted: 'נמחק',
  Reordered: 'שינוי סדר',
  Invited: 'נוסף/ה ונשלחה הזמנה',
  InviteResent: 'ההזמנה נשלחה שוב',
  Removed: 'הוסרה הרשאת הניהול',
  Unlocked: 'בוטלה נעילה ונותק/ה',
};

/** שם הסוג בעברית (סוג לא מוכר מוצג כמו שהוא). */
export function typeLabel(type: string): string {
  return CHANGE_LOG_TYPES.find((t) => t.key === type)?.label ?? type;
}

/** שם הפעולה בעברית (פעולה לא מוכרת מוצגת כמו שהיא). */
export function actionLabel(action: string): string {
  return CHANGE_LOG_ACTIONS[action] ?? action;
}

/** שם השדה: במוצרים מפתח באנגלית שמתורגם כמו בלשונית ההיסטוריה; בשאר כבר בעברית. */
export function fieldLabel(entry: Pick<ChangeLogEntry, 'entityType'>, field: string): string {
  return entry.entityType === 'Product' ? historyFieldLabel(field) : field;
}

/**
 * לאן מוביל פריט ביומן: מסך העריכה שלו, או המסך שבו הוא נערך (פרטי החנות, משתמשי ניהול); null לפריט שנמחק (גם ברשומות
 * הישנות שלו) או בלי מסך משלו.
 */
export function entryLink(entry: Pick<ChangeLogEntry, 'entityType' | 'entityId' | 'action' | 'itemDeleted'>): string | null {
  if (entry.itemDeleted || ['Deleted', 'Bulk.Delete', 'Removed'].includes(entry.action)) return null;
  const id = entry.entityId;
  switch (entry.entityType) {
    case 'Product':
      return `/admin/products/${id}`;
    case 'Category':
    case 'CategoryAttributes':
      return id > 0 ? `/admin/categories/${id}` : '/admin/categories';
    case 'Attribute':
      return `/admin/attributes/${id}`;
    case 'Coupon':
      return `/admin/coupons/${id}`;
    case 'StoreDetails':
      return '/admin/content/store';
    case 'TopBar':
      return '/admin/content/top-bar';
    case 'Banner':
      return `/admin/content/banners/${id}`;
    case 'ContentPage':
      return '/admin/content/pages';
    case 'AdminUser':
      return '/admin/users';
    default:
      return null;
  }
}
