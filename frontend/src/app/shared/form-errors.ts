import { AbstractControl } from '@angular/forms';
import { ApiError } from '../core/api-error';
import { formFieldOf } from './validators';

/** The message per validation error key ("required", "maxlength"…) for one field. */
export type FieldMessages = Record<string, string>;

/**
 * הודעת השגיאה של שדה: של השרת אם יש, אחרת של הבדיקה בדפדפן — רק אחרי ניסיון שליחה או יציאה מהשדה, כדי לא לצעוק
 * על לקוח שעוד מקליד.
 */
export function fieldError(
  control: AbstractControl,
  submitted: boolean,
  messages: FieldMessages,
  serverMessage?: string,
): string | null {
  if (serverMessage) return serverMessage;
  if (!control.errors || !(control.touched || submitted)) return null;
  const key = Object.keys(control.errors)[0];
  return messages[key] ?? messages['required'] ?? 'השדה אינו תקין.';
}

/** מפרק שגיאת שרת להודעה לכל שדה בטופס (לפי שם השדה) ולהודעה כללית. */
export function serverErrorsOf(
  error: unknown,
  fields: readonly string[],
  fallback: string,
): { byField: Record<string, string>; message: string } {
  if (!(error instanceof ApiError)) return { byField: {}, message: fallback };
  const byField: Record<string, string> = {};
  for (const [key, messages] of Object.entries(error.errors)) {
    const field = formFieldOf(key);
    if (fields.includes(field) && messages[0]) byField[field] = messages[0];
  }
  return {
    byField,
    message: Object.keys(byField).length ? 'יש לתקן את השדות המסומנים.' : error.title,
  };
}
