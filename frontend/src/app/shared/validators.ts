import { AbstractControl, ValidationErrors } from '@angular/forms';
import { normalizePhone } from './phone';

/** חובה למלא, ורווחים בלבד לא נחשבים (כמו IsNullOrWhiteSpace בשרת). */
export function notBlank(control: AbstractControl<string>): ValidationErrors | null {
  return control.value?.trim() ? null : { required: true };
}

/** בודק שהטלפון הוא מספר ישראלי תקין, כמו בשרת. שדה ריק נבדק ב-notBlank. */
export function israeliPhone(control: AbstractControl<string>): ValidationErrors | null {
  return !control.value?.trim() || normalizePhone(control.value) ? null : { phone: true };
}

/**
 * כתובת מייל בבדיקה של השרת (FluentValidation EmailAddress): @ אחד שאינו בתחילה או בסוף. מקל יותר מ-Validators.email
 * של Angular, כדי לא לחסום כתובת שהשרת מקבל (למשל דומיין בעברית). שדה ריק נבדק ב-notBlank.
 */
export function emailLike(control: AbstractControl<string>): ValidationErrors | null {
  const value = control.value?.trim() ?? '';
  const at = value.indexOf('@');
  return !value || (at > 0 && at === value.lastIndexOf('@') && at < value.length - 1)
    ? null
    : { email: true };
}

/** מתרגם שם שדה בשגיאת השרת (FirstName) לשם השדה בטופס (firstName). */
export function formFieldOf(serverKey: string): string {
  return serverKey.charAt(0).toLowerCase() + serverKey.slice(1);
}
