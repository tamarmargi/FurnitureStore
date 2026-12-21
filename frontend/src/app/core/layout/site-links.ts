/** Site addresses used by the header, menu and footer (D47). The pages themselves come in their own tasks. */
export const SITE_LINKS = {
  home: '/',
  sale: '/sale',
  search: '/search',
  cart: '/cart',
  checkout: '/checkout',
  account: '/account',
  login: '/account/login',
  register: '/account/register',
  forgotPassword: '/account/forgot-password',
  showroom: '/store',
  contact: '/contact',
  admin: '/admin',
} as const;

/** מחזיר את כתובת עמוד הקטגוריה לפי שרשרת ה-Slugs שלה. */
export function categoryLink(path: string): string {
  return `/category/${path}`;
}

/** The five fixed content pages (D35), in footer order. */
export const CONTENT_PAGES = [
  { slug: 'about', title: 'אודות' },
  { slug: 'terms', title: 'תקנון' },
  { slug: 'privacy', title: 'מדיניות פרטיות' },
  { slug: 'shipping-returns', title: 'משלוחים והחזרות' },
  { slug: 'accessibility', title: 'הצהרת נגישות' },
] as const;

/** מחזיר את כתובת עמוד התוכן לפי ה-Slug שלו. */
export function contentPageLink(slug: string): string {
  return `/page/${slug}`;
}

/** בונה קישור חיוג מטלפון: משאיר רק ספרות ו-+. */
export function telLink(phone: string): string {
  return `tel:${phone.replace(/[^\d+]/g, '')}`;
}

/** קישור ניווט ב-Waze לכתובת החנות. */
export function wazeLink(address: string): string {
  return `https://waze.com/ul?q=${encodeURIComponent(address)}&navigate=yes`;
}

/** קישור לכתובת החנות ב-Google Maps. */
export function mapsLink(address: string): string {
  return `https://www.google.com/maps/search/?api=1&query=${encodeURIComponent(address)}`;
}

/**
 * האם הקישור הוא כתובת בתוך האתר (מתחיל ב-/), כדי לפתוח אותו בלי טעינה מחדש של העמוד. ל-routerLink מעבירים
 * router.parseUrl(url) ולא את המחרוזת עצמה, אחרת ? ו-# נשמרים כחלק מהנתיב (/sale?sort=price יוביל ל-404).
 */
export function isSitePath(url: string): boolean {
  return url.startsWith('/') && !url.startsWith('//');
}

/**
 * הכתובת לחזרה אחרי התחברות: רק עמוד בתוך האתר (לא // ולא כתובת חיצונית, כדי שקישור לא יוכל לשלוח לאתר אחר),
 * ולא עמודי ההתחברות עצמם. אחרת האזור האישי.
 */
export function safeReturnUrl(value: string | null | undefined): string {
  if (!value || !isSitePath(value) || value.includes('\\')) return SITE_LINKS.account;
  return /^\/account\/(login|register)(?=$|[/;?#])/.test(value) ? SITE_LINKS.account : value;
}
