/**
 * Pages that are personal or empty for a visitor from a search engine (T-50). They also carry noindex, for links
 * from other sites that reach them anyway.
 */
export const DISALLOWED_PATHS = ['/api/', '/account', '/admin', '/cart', '/checkout', '/order/', '/search'];

/** בונה את robots.txt: מה סגור לסורקים, והכתובת המלאה של מפת האתר. */
export function robotsTxt(origin: string): string {
  return [
    'User-agent: *',
    ...DISALLOWED_PATHS.map((path) => `Disallow: ${path}`),
    '',
    `Sitemap: ${origin}/sitemap.xml`,
    '',
  ].join('\n');
}
