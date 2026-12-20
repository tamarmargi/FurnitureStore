/**
 * מחזיר טלפון ישראלי כספרות בלבד (0501234567), עם המרה של 972+ ל-0, או null כשהוא לא תקין (9 או 10 ספרות שמתחילות
 * ב-0). זהה לבדיקה בשרת (PhoneNumbers.Normalize), כדי שהטופס יסרב לפני השליחה בדיוק כמו השרת.
 */
export function normalizePhone(phone: string | null | undefined): string | null {
  let digits = (phone ?? '').replace(/\D/g, '');
  if (digits.startsWith('972')) digits = '0' + digits.slice(3);
  return (digits.length === 9 || digits.length === 10) && digits.startsWith('0') ? digits : null;
}
