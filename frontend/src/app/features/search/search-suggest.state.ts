import { DestroyRef, inject, Injectable, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import {
  catchError,
  debounceTime,
  distinctUntilChanged,
  map,
  Observable,
  of,
  Subject,
  switchMap,
} from 'rxjs';
import { Suggestions } from '../../models/suggestion.model';
import { ProductsApiService } from '../../services/products-api.service';

/** The API answers from 2 characters (SuggestQuery.MinLength). */
export const MIN_SUGGEST_LENGTH = 2;
/** Waiting time after the last keystroke before asking the server (R10). */
export const SUGGEST_DEBOUNCE_MS = 300;

/** A typed text with the "generation" it belongs to: a reset or a failure starts a new one, so the same text is asked again. */
interface Typed {
  text: string;
  generation: number;
}

/**
 * Suggestions while typing in the header search (F02, R2, R10): waits 300 ms after the last keystroke
 * (debounceTime), skips a text that did not change (distinctUntilChanged), and a newer text cancels the request in
 * flight (switchMap), so the server's CancellationToken stops the old query. A failure shows no suggestions and no
 * message (D50), and the same text can be asked again.
 */
@Injectable()
export class SearchSuggestState {
  private readonly api = inject(ProductsApiService);
  private readonly typed = new Subject<Typed>();
  private generation = 0;

  /** null = nothing to show (short text, not asked yet, or the request failed). */
  readonly suggestions = signal<Suggestions | null>(null);
  readonly loading = signal(false);
  /** The text the current suggestions belong to; the search box shows them only for that text. */
  readonly forText = signal('');

  /** מחבר את ההקלדה לבקשות ההשלמה: המתנה, דילוג על טקסט זהה, וביטול בקשה קודמת כשמוקלד טקסט חדש. */
  constructor() {
    this.typed
      .pipe(
        debounceTime(SUGGEST_DEBOUNCE_MS),
        distinctUntilChanged((a, b) => a.text === b.text && a.generation === b.generation),
        switchMap(({ text }) => this.fetch(text)),
        takeUntilDestroyed(inject(DestroyRef)),
      )
      .subscribe(({ text, suggestions }) => {
        this.forText.set(text);
        this.suggestions.set(suggestions);
        this.loading.set(false);
      });
  }

  /**
   * מעביר טקסט שהוקלד. לא מנקה את ההצעות מיד: טקסט קצר מסתיר את החלון בתיבת החיפוש, וכך הקלדה מהירה של "ab", "a",
   * "ab" לא משאירה חלון ריק (distinctUntilChanged מדלג על ה-"ab" השני).
   */
  type(text: string): void {
    this.typed.next({ text: text.trim(), generation: this.generation });
  }

  /** מנקה את ההצעות (למשל אחרי מעבר לעמוד אחר), כך שאותו טקסט ישאל שוב את השרת בפעם הבאה. */
  reset(): void {
    this.generation++;
    this.suggestions.set(null);
    this.forText.set('');
    this.loading.set(false);
  }

  /** מבקש הצעות לטקסט, או מחזיר "אין מה להציג" לטקסט קצר; בשגיאה לא מציג כלום ומאפשר לבקש שוב. */
  private fetch(text: string): Observable<{ text: string; suggestions: Suggestions | null }> {
    if (text.length < MIN_SUGGEST_LENGTH) {
      return of({ text, suggestions: null });
    }
    this.loading.set(true);
    return this.api.suggest(text).pipe(
      map((suggestions) => ({ text, suggestions })),
      catchError(() => {
        this.generation++;
        return of({ text, suggestions: null });
      }),
    );
  }
}
