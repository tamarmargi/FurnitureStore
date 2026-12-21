import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { map } from 'rxjs';
import { AuthService } from '../../core/auth.service';
import { SITE_LINKS } from '../../core/layout/site-links';

/**
 * מכניס לממשק הניהול רק מנהלת (D58), אחרי שהשרת ענה מי מחובר: אורח עובר להתחברות וחוזר לאותו עמוד, ולקוח לדף הבית.
 * השרת בודק כל בקשת ניהול בכל מקרה (D21); זה רק מרחיק את המסכים מאחרים.
 */
export const adminGuard: CanActivateFn = (_route, state) => {
  const auth = inject(AuthService);
  const router = inject(Router);
  auth.ensureLoaded();
  return auth.whenKnown().pipe(
    map(() => {
      const user = auth.currentUser();
      if (!user) {
        return router.createUrlTree([SITE_LINKS.login], { queryParams: { returnUrl: state.url } });
      }
      return user.isAdmin ? true : router.createUrlTree([SITE_LINKS.home]);
    }),
  );
};
