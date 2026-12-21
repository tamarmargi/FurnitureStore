import { computed, inject, Signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router } from '@angular/router';
import { filter, map } from 'rxjs';

/**
 * כתובת העמוד הנוכחי כ-signal, ומתוכה הפרמטרים לקישור "התחברות" שחוזר אליו אחר כך (D56). בעמודי החשבון ובעמוד
 * ההזמנה (שבכתובתו טוקן סודי) לא מוסיפים כתובת חזרה. לשימוש בהקשר הזרקה בלבד.
 */
export function injectLoginReturn(): Signal<Record<string, string> | null> {
  const router = inject(Router);
  const url = toSignal(
    router.events.pipe(
      filter((e): e is NavigationEnd => e instanceof NavigationEnd),
      map((e) => e.urlAfterRedirects),
    ),
    { initialValue: router.url },
  );
  return computed(() => {
    const current = url();
    // The order page's address holds its secret token (D30): it must not travel in another address.
    return !current || current === '/' || current.startsWith('/account') || current.startsWith('/order/')
      ? null
      : { returnUrl: current };
  });
}
