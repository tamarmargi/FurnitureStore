import { isPlatformServer } from '@angular/common';
import { inject, Injectable, makeStateKey, PLATFORM_ID, TransferState } from '@angular/core';
import { catchError, Observable, of, tap, throwError } from 'rxjs';
import { ApiError } from './api-error';

/** What the server writes into the page: the answer, or the error it got (so the browser shows the same thing). */
type Transferred<T> =
  | { ok: true; value: T }
  | {
      ok: false;
      error: Pick<ApiError, 'status' | 'title' | 'detail' | 'errors' | 'traceId' | 'body'>;
    };

/**
 * Passes data the server loaded to the browser through TransferState, so hydration shows the same content with no
 * second API call and no flicker. Angular's automatic HTTP transfer cache cannot do this here, because the server
 * calls the API by its absolute address and the browser by "/api/...", so their cache keys never match (D47).
 * A failure is passed on too, so a page the server rendered as an error is not replaced by a different one.
 */
@Injectable({ providedIn: 'root' })
export class TransferCache {
  private readonly state = inject(TransferState);
  private readonly isServer = isPlatformServer(inject(PLATFORM_ID));

  /** בשרת שומר את התשובה או השגיאה בעמוד; בדפדפן מחזיר אותן פעם אחת משם במקום לקרוא שוב ל-API. */
  wrap<T>(key: string, source: Observable<T>): Observable<T> {
    const stateKey = makeStateKey<Transferred<T>>(key);
    if (this.isServer) {
      return source.pipe(
        tap((value) => this.state.set(stateKey, { ok: true, value })),
        catchError((error: unknown) => {
          this.state.set(stateKey, { ok: false, error: describeError(error) });
          return throwError(() => error);
        }),
      );
    }
    const saved = this.state.get(stateKey, null);
    if (saved) {
      this.state.remove(stateKey);
      if (saved.ok) return of(saved.value);
      const { status, title, detail, errors, traceId, body } = saved.error;
      return throwError(() => new ApiError(status, title, detail, errors, traceId, body ?? null));
    }
    return source;
  }
}

/** שומר מהשגיאה את מה שעובר לדפדפן, כולל גוף ה-ProblemDetails; שגיאה שאינה ApiError נשמרת כשגיאת רשת. */
function describeError(
  error: unknown,
): Pick<ApiError, 'status' | 'title' | 'detail' | 'errors' | 'traceId' | 'body'> {
  if (error instanceof ApiError) {
    // The body is the API's JSON (ProblemDetails), so it can travel in the page; extensions such as similarProducts
    // on a 404 must reach the browser too, or the page would change after hydration.
    const { status, title, detail, errors, traceId, body } = error;
    return { status, title, detail, errors, traceId, body };
  }
  return {
    status: 0,
    title: 'אירעה שגיאה. נסו שוב בעוד רגע.',
    detail: null,
    errors: {},
    traceId: null,
    body: null,
  };
}

/** קיצור ל-TransferCache.wrap, לשימוש בהקשר הזרקה (שדה או constructor). */
export function transferCached<T>(key: string, source: Observable<T>): Observable<T> {
  return inject(TransferCache).wrap(key, source);
}
