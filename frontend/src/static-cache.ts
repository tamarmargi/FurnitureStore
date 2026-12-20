/** Build files carry an 8-character content hash (base64url, so it may hold "-" or "_") before the extension. */
const HASHED_FILE = /-[A-Za-z0-9_-]{8}\.(js|css|woff2?)$/;

/** מחזיר Cache-Control לקובץ סטטי: שנה לקבצי build עם hash בשם, ויום אחד לקבצים בשם קבוע (לוגו, אייקונים). */
export function cacheControlFor(path: string): string {
  return HASHED_FILE.test(path) ? 'public, max-age=31536000, immutable' : 'public, max-age=86400';
}
