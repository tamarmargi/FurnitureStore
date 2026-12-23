import { DOCUMENT } from '@angular/common';
import { afterNextRender, computed, DestroyRef, effect, inject, Injector, signal, untracked, WritableSignal } from '@angular/core';
import { ApiError } from '../../core/api-error';
import { ConfirmService } from '../../shared/confirm/confirm.service';

/**
 * A form's working copy and the copy last loaded or saved, to tell whether there are unsaved changes; while there
 * are, closing or refreshing the browser tab asks first. Create it in a component's field initialiser (it injects).
 */
export class DraftForm<T> {
  readonly draft: WritableSignal<T>;
  private readonly baseline: WritableSignal<string>;
  readonly dirty = computed(() => JSON.stringify(this.draft()) !== this.baseline());
  private readonly document = inject(DOCUMENT);
  private readonly confirmer = inject(ConfirmService);

  /** מתחיל מהערך הנתון ומבקש מהדפדפן לשאול לפני סגירת הלשונית כשיש שינויים. */
  constructor(initial: T) {
    this.draft = signal(initial);
    this.baseline = signal(JSON.stringify(initial));
    const window = this.document.defaultView;
    const beforeUnload = (event: BeforeUnloadEvent) => {
      if (this.dirty()) event.preventDefault();
    };
    window?.addEventListener('beforeunload', beforeUnload);
    inject(DestroyRef).onDestroy(() => window?.removeEventListener('beforeunload', beforeUnload));
  }

  /** מחליף את הטופס בערך שנטען או נשמר, כך שאין יותר שינויים. */
  reset(value: T): void {
    this.draft.set(value);
    this.baseline.set(JSON.stringify(value));
  }

  /** משנה חלק מהטופס. */
  patch(changes: Partial<T>): void {
    this.draft.update((d) => ({ ...d, ...changes }));
  }

  /** האם אפשר לצאת: בלי שינויים, או אחרי אישור בחלון שלא לשמור. */
  async canLeave(): Promise<boolean> {
    return !this.dirty() || (await this.confirmer.ask('יש שינויים שלא נשמרו. לצאת בלי לשמור?', { confirmLabel: 'יציאה בלי לשמור' }));
  }
}

/** הודעת השגיאה להצגה: השגיאה הראשונה בשדה, אחרת כותרת השגיאה מהשרת, אחרת הטקסט שהועבר. */
export function errorMessage(error: unknown, fallback: string): string {
  return error instanceof ApiError ? (Object.values(error.errors).flat()[0] ?? error.title) : fallback;
}

/** הגרסה העדכנית שהשרת החזיר עם 409, או null כשזו לא התנגשות. */
export function conflictCurrent<T>(error: unknown): T | null {
  if (!(error instanceof ApiError) || error.status !== 409) return null;
  return (error.body as { current?: T } | null)?.current ?? null;
}

/** כמו בשרת: קישור שמתחיל ב-https:// או בנתיב באתר (/ אבל לא //), בלי רווחים ובלי לוכסן הפוך. */
export function isSafeUrl(url: string): boolean {
  if (!url || /[\s\\]/.test(url)) return false;
  if (url.startsWith('/')) return !url.startsWith('//');
  return /^https:\/\/[^/]/i.test(url);
}

/**
 * אחרי הזזה בחצים: מחזיר את הפוקוס לחץ של הפריט במקומו החדש (אותו כיוון; בקצה — החץ השני; אחרת הקישור שלו).
 * הכפתורים מסומנים ב-data-move="{מקום}-up|down|link".
 */
export function focusMoved(host: HTMLElement, injector: Injector, index: number, by: -1 | 1): void {
  afterNextRender(
    () => {
      const order = by < 0 ? ['up', 'down', 'link'] : ['down', 'up', 'link'];
      const target = order
        .map((d) => host.querySelector<HTMLElement>(`[data-move="${index}-${d}"]`))
        .find((b) => b && !(b as HTMLButtonElement).disabled);
      target?.focus();
    },
    { injector },
  );
}

/**
 * הטקסט של תיבת חיפוש שקשורה לכתובת, בלי לכתוב לתוכה בזמן הקלדה: מתעדכן מהכתובת רק כשהחיפוש שם שונה ממה שהוקלד
 * (אחרי normalize), למשל ב-Back או בניקוי הסינון — כך רווח בסוף ("דנה ") לא נמחק אחרי ההשהיה. ליצור בשדה של קומפוננטה.
 */
export function searchBox(
  source: () => string | null,
  normalize: (text: string) => string | null = (text) => text.trim() || null,
): WritableSignal<string> {
  const text = signal(untracked(source) ?? '');
  effect(() => {
    const q = source();
    if (untracked(() => normalize(text())) !== q) text.set(q ?? '');
  });
  return text;
}

/** מחרוזת ריקה (אחרי ניקוי רווחים) הופכת ל-null, לשדות רשות. */
export function orNull(value: string): string | null {
  return value.trim() || null;
}
