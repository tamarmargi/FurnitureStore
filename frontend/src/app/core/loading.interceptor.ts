import { HttpContextToken, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { finalize } from 'rxjs';
import { LoadingService } from './loading.service';

/** Set on background calls (cart badge, sign-in state) so they do not show the loading bar. */
export const SKIP_LOADING = new HttpContextToken<boolean>(() => false);

/** מפעיל את פס הטעינה בזמן קריאה, חוץ מקריאות רקע שסומנו ב-SKIP_LOADING. */
export const loadingInterceptor: HttpInterceptorFn = (req, next) => {
  if (req.context.get(SKIP_LOADING)) {
    return next(req);
  }
  const loading = inject(LoadingService);
  loading.start();
  return next(req).pipe(finalize(() => loading.stop()));
};
