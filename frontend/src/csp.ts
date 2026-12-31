import { originOf } from './app/core/seo/site-origin';

/**
 * The placeholder in index.html (`<app-root ngCspNonce="...">`). Angular puts it on the inline scripts it writes
 * (event replay, critical CSS); the server swaps it for a new random value on every page (D79).
 */
export const NONCE_PLACEHOLDER = 'CSP_NONCE_PLACEHOLDER';

/** Outside sites the pages load from: the Cloudflare check (D56) and the Nedarim Plus payment window (D29). */
const TURNSTILE = 'https://challenges.cloudflare.com';
const NEDARIM = 'https://www.matara.pro';

/** מחזיר nonce חדש ואקראי לעמוד אחד (128 ביט, base64). */
export function newNonce(): string {
  return btoa(String.fromCharCode(...crypto.getRandomValues(new Uint8Array(16))));
}

/**
 * בונה את ה-Content-Security-Policy של עמוד: סקריפטים רק מהאתר, עם ה-nonce של העמוד ומ-Cloudflare; תמונות מהאתר
 * ומכל כתובת https (קישורי תמונות ו-CDN, D39); מסגרות רק ל-Cloudflare ולנדרים פלוס; אף אתר לא מציג את האתר במסגרת.
 * upgrade-insecure-requests רק כשהאתר עצמו ב-https: באתר שעוד רץ ב-http (שרת בדיקות בלי דומיין) הוא שובר כל תמונה וקובץ.
 */
export function contentSecurityPolicy(nonce: string, upgradeInsecure = true): string {
  return [
    "default-src 'self'",
    `script-src 'self' 'nonce-${nonce}' ${TURNSTILE}`,
    // Angular writes component styles and style attributes inline; styles cannot run code.
    "style-src 'self' 'unsafe-inline'",
    "img-src 'self' data: blob: https:",
    "font-src 'self'",
    `connect-src 'self' ${TURNSTILE}`,
    `frame-src ${TURNSTILE} ${NEDARIM}`,
    "object-src 'none'",
    "base-uri 'self'",
    "form-action 'self'",
    "frame-ancestors 'none'",
    ...(upgradeInsecure ? ['upgrade-insecure-requests'] : []),
  ].join('; ');
}

/**
 * האם לשלוח upgrade-insecure-requests לפי כתובת האתר: לא רק כשהיא http. כתובת חסרה או לא תקינה = כן, ליתר ביטחון.
 */
export function upgradeInsecureFor(siteUrl: string | undefined): boolean {
  return originOf(siteUrl)?.startsWith('https:') ?? true;
}

/** The nonce attributes Angular writes (and the root's ngCspNonce): only these get the page's nonce. */
const NONCE_ATTRIBUTE = new RegExp(`(\\s(?:nonce|ngcspnonce))="${NONCE_PLACEHOLDER}"`, 'gi');

/** מחליף את ה-placeholder ב-nonce של העמוד, רק במאפייני nonce (לא בטקסט של העמוד, שיכול להכיל כל מחרוזת). */
export function withNonce(html: string, nonce: string): string {
  return html.replace(NONCE_ATTRIBUTE, `$1="${nonce}"`);
}

/**
 * לעמוד HTML: nonce חדש במאפיינים, ה-Content-Security-Policy שמתיר רק אותו, ו-no-store כדי ששום מטמון (CDN) לא
 * יגיש את אותו nonce לגולשים אחרים. תשובה שאינה HTML חוזרת כמו שהיא.
 */
export async function withPolicy(response: Response, upgradeInsecure = true): Promise<Response> {
  if (!response.headers.get('content-type')?.includes('text/html')) return response;
  const nonce = newNonce();
  const headers = new Headers(response.headers);
  headers.set('Content-Security-Policy', contentSecurityPolicy(nonce, upgradeInsecure));
  headers.set('Cache-Control', 'private, no-store');
  headers.delete('content-length');
  return new Response(withNonce(await response.text(), nonce), { status: response.status, headers });
}
