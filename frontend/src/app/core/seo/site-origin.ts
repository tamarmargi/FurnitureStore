import { DOCUMENT } from '@angular/common';
import { inject, InjectionToken, Provider, REQUEST } from '@angular/core';

/**
 * The site's public address ("https://example.co.il", no slash at the end), for full links in canonical, Open Graph
 * and structured data (T-50). In the browser it is the address the customer sees; the SSR server takes it from the
 * SITE_URL environment variable (set at T-71), or from the request when it is not set (local development).
 */
export const SITE_ORIGIN = new InjectionToken<string>('SITE_ORIGIN', {
  providedIn: 'root',
  factory: () => inject(DOCUMENT).location?.origin ?? '',
});

/** בשרת: כתובת האתר מ-SITE_URL, ואם אינה מוגדרת, מהבקשה עצמה. */
export function provideServerSiteOrigin(siteUrl: string | undefined): Provider {
  return {
    provide: SITE_ORIGIN,
    useFactory: () => {
      const configured = originOf(siteUrl);
      if (configured) return configured;
      return originOf(inject(REQUEST, { optional: true })?.url) ?? '';
    },
  };
}

/** החלק של הפרוטוקול והשרת מכתובת מלאה, או null לכתובת ריקה או לא תקינה. */
export function originOf(url: string | null | undefined): string | null {
  if (!url?.trim()) return null;
  try {
    const parsed = new URL(url.trim());
    return parsed.protocol === 'http:' || parsed.protocol === 'https:' ? parsed.origin : null;
  } catch {
    return null;
  }
}

/** הופך נתיב באתר ("/product/x") או כתובת מלאה לכתובת מלאה; null כשאין ממה. */
export function absoluteUrl(origin: string, url: string | null | undefined): string | null {
  if (!url) return null;
  try {
    return new URL(url, origin + '/').href;
  } catch {
    return null;
  }
}
