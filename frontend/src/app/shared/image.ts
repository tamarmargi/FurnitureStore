const SIZED = /-(\d+)\.webp$/;

/** בונה srcset מהעותקים של 400 ו-800 פיקסלים שההעלאה שומרת לצד הגדול (D40), או null כשאין כאלה. */
export function srcsetOf(url: string | null): string | null {
  const match = url ? SIZED.exec(url) : null;
  if (!url || !match) return null;
  const largest = Number(match[1]);
  if (largest <= 800) return null;
  const base = url.slice(0, match.index);
  return `${base}-400.webp 400w, ${base}-800.webp 800w, ${url} ${largest}w`;
}
