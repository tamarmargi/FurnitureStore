import { isPlatformServer } from '@angular/common';
import { inject, makeStateKey, PLATFORM_ID, TransferState } from '@angular/core';
import { Observable, of, tap } from 'rxjs';

/** טוען פעם אחת לכל טעינת עמוד: בשרת שומר את התשובה בעמוד (TransferState), ובדפדפן קורא אותה משם במקום לקרוא שוב ל-API. */
export function transferCached<T>(key: string, source: Observable<T>): Observable<T> {
  const state = inject(TransferState);
  const stateKey = makeStateKey<T>(key);
  if (isPlatformServer(inject(PLATFORM_ID))) {
    return source.pipe(tap((value) => state.set(stateKey, value)));
  }
  if (state.hasKey(stateKey)) {
    const value = state.get(stateKey, null) as T;
    state.remove(stateKey);
    return of(value);
  }
  return source;
}
