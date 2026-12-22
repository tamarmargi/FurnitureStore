import { LeadStatus, LeadType } from '../../../models/admin-lead.model';

/** The lead types in words. */
export const LEAD_TYPE_LABELS: Record<LeadType, string> = {
  Question: 'שאלה על מוצר',
  Quote: 'הצעת מחיר',
  Contact: 'צור קשר',
};

/** The lead statuses in words. */
export const LEAD_STATUS_LABELS: Record<LeadStatus, string> = {
  New: 'חדשה',
  InProgress: 'בטיפול',
  Closed: 'נסגרה',
};

/** The statuses in their order (the panel's choice). */
export const LEAD_STATUSES: readonly LeadStatus[] = ['New', 'InProgress', 'Closed'];

/** The list's tabs (the API's `status`); new leads first. */
export const LEAD_TABS = [
  { key: 'new', label: 'חדשות' },
  { key: 'inProgress', label: 'בטיפול' },
  { key: 'closed', label: 'נסגרו' },
  { key: 'all', label: 'הכול' },
] as const;

export type LeadTab = (typeof LEAD_TABS)[number]['key'];

/** The type filter (the API's `type`). */
export const LEAD_TYPE_FILTERS = [
  { key: null, label: 'כל הסוגים' },
  { key: 'question', label: 'שאלה על מוצר' },
  { key: 'quote', label: 'הצעת מחיר' },
  { key: 'contact', label: 'צור קשר' },
] as const;

export type LeadTypeFilter = 'question' | 'quote' | 'contact';

/** טלפון לתצוגה: 0501234567 → 050-123-4567 (ספרות בלבד בשרת). */
export function formatPhone(phone: string): string {
  if (/^05\d{8}$/.test(phone)) return `${phone.slice(0, 3)}-${phone.slice(3, 6)}-${phone.slice(6)}`;
  if (/^0\d{8}$/.test(phone)) return `${phone.slice(0, 2)}-${phone.slice(2, 5)}-${phone.slice(5)}`;
  return phone;
}

/** מי שינה את הסטטוס, במילים ("האתר" לפנייה שהגיעה). */
export function changedByText(changedBy: string): string {
  return changedBy === 'website' ? 'האתר' : changedBy;
}
