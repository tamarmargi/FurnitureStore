import { DOCUMENT } from '@angular/common';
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

/**
 * הנתיב של העמוד הנוכחי (בלי פרמטרים) כ-signal. מתחיל מהכתובת שבדפדפן או בבקשה לשרת, כך שהמעטפת יודעת כבר ברינדור
 * הראשון באיזה אזור היא. לשימוש בהקשר הזרקה בלבד.
 */
export function currentPath(): Signal<string> {
  const router = inject(Router);
  return toSignal(
    router.events.pipe(
      filter((e): e is NavigationEnd => e instanceof NavigationEnd),
      map((e) => e.urlAfterRedirects.split(/[?#]/)[0]),
    ),
    { initialValue: inject(DOCUMENT).location?.pathname ?? '/' },
  );
}

/** האם הנתיב שייך לממשק הניהול (/admin וכל מה שמתחתיו). */
export function isAdminPath(path: string): boolean {
  return path === '/admin' || path.startsWith('/admin/');
}
