import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { catchError, throwError, TimeoutError } from 'rxjs';
import { toApiError } from './api-error';

/** תופס כל כישלון של קריאת HTTP וזורק אותו הלאה כ-ApiError אחיד. */
export const errorInterceptor: HttpInterceptorFn = (req, next) =>
  next(req).pipe(catchError((error: unknown) => throwError(() => normalise(error))));

/** ממיר HttpErrorResponse ו-timeout של SSR ל-ApiError, ומחזיר כל שגיאה אחרת כמו שהיא. */
function normalise(error: unknown): unknown {
  if (error instanceof HttpErrorResponse) {
    return toApiError(error);
  }
  if (error instanceof TimeoutError) {
    return toApiError(new HttpErrorResponse({ status: 0 }));
  }
  return error;
}
