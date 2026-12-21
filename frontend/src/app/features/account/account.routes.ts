import { Routes, UrlMatchResult, UrlSegment } from '@angular/router';

/**
 * מתאים את account/login ואת account/register לנתיב אחד עם הלשונית כפרמטר (D56), כך שמעבר בין הלשוניות שומר על
 * העמוד ועל הפוקוס במקלדת.
 */
export function authTabMatcher(segments: UrlSegment[]): UrlMatchResult | null {
  const [account, tab] = segments;
  return segments.length === 2 &&
    account.path === 'account' &&
    (tab.path === 'login' || tab.path === 'register')
    ? { consumed: segments, posParams: { tab } }
    : null;
}

/** The account pages (T-37 client, D56). Personal: they load their data in the browser only, and are noindex. */
export const accountRoutes: Routes = [
  {
    matcher: authTabMatcher,
    data: { noindex: true },
    loadComponent: () =>
      import('./components/auth-page/auth-page').then((m) => m.AuthPage),
  },
  {
    path: 'account/forgot-password',
    title: 'שכחתי סיסמה · פיניש',
    data: { noindex: true },
    loadComponent: () =>
      import('./components/forgot-password-page/forgot-password-page').then(
        (m) => m.ForgotPasswordPage,
      ),
  },
  {
    path: 'account/reset-password',
    title: 'בחירת סיסמה חדשה · פיניש',
    data: { noindex: true },
    loadComponent: () =>
      import('./components/reset-password-page/reset-password-page').then(
        (m) => m.ResetPasswordPage,
      ),
  },
  {
    path: 'account/confirm-email',
    title: 'אישור כתובת המייל · פיניש',
    data: { noindex: true },
    loadComponent: () =>
      import('./components/confirm-email-page/confirm-email-page').then(
        (m) => m.ConfirmEmailPage,
      ),
  },
  {
    path: 'account',
    title: 'החשבון שלי · פיניש',
    data: { noindex: true },
    loadComponent: () =>
      import('./components/account-page/account-page').then((m) => m.AccountPage),
  },
];
