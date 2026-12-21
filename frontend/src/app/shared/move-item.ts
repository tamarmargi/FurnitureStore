/** מעביר פריט ברשימה ממקום למקום ומחזיר רשימה חדשה; מקום מחוץ לרשימה משאיר אותה כמו שהיא. */
export function moveItem<T>(items: readonly T[], from: number, to: number): T[] {
  const next = [...items];
  if (from < 0 || from >= next.length || to < 0 || to >= next.length || from === to) return next;
  const [item] = next.splice(from, 1);
  next.splice(to, 0, item);
  return next;
}
