import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { tap } from 'rxjs';
import { AuthService } from './auth.service';

/**
 * מזהה תשובת 401 ומנקה את מצב ההתחברות; 403 מה-API של הניהול טוען מחדש מי מחובר (למשל נכנס משתמש אחר בלשונית
 * אחרת), כדי שממשק הניהול יפנה להתחברות. את עוגיית ההתחברות הדפדפן שולח לבד.
 */
export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const auth = inject(AuthService);
  return next(req).pipe(
    tap({
      error: (error: unknown) => {
        if (error instanceof HttpErrorResponse && error.status === 401) {
          auth.markSignedOut();
        } else if (error instanceof HttpErrorResponse && error.status === 403 && req.url.startsWith('/api/admin/')) {
          auth.load();
        }
      },
    }),
  );
};
