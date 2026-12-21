import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ActivatedRouteSnapshot, provideRouter, Router, RouterStateSnapshot, UrlTree } from '@angular/router';
import { BehaviorSubject, filter, firstValueFrom, map, Observable, take } from 'rxjs';
import { AuthService } from '../../core/auth.service';
import { CurrentUser } from '../../models/user.model';
import { adminGuard } from './admin.guard';

const ADMIN: CurrentUser = { id: 1, fullName: 'מנהלת', email: 'a@b.co', phone: null, isAdmin: true };

describe('adminGuard', () => {
  const known = new BehaviorSubject(false);
  const user = signal<CurrentUser | null>(null);
  let loads: number;

  /** מריץ את ה-Guard על כתובת בניהול ומחזיר את התשובה כ-Observable. */
  function run(url = '/admin/orders?status=all'): Observable<boolean | UrlTree> {
    return TestBed.runInInjectionContext(
      () =>
        adminGuard({} as ActivatedRouteSnapshot, { url } as RouterStateSnapshot) as Observable<boolean | UrlTree>,
    );
  }

  /** הכתובת שה-Guard שולח אליה. */
  const urlOf = (result: boolean | UrlTree) => TestBed.inject(Router).serializeUrl(result as UrlTree);

  beforeEach(() => {
    known.next(false);
    user.set(null);
    loads = 0;
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        {
          provide: AuthService,
          useValue: {
            currentUser: user,
            ensureLoaded: () => loads++,
            whenKnown: () =>
              known.pipe(
                filter(Boolean),
                take(1),
                map(() => undefined),
              ),
          },
        },
      ],
    });
  });

  it('waits until the server said who is signed in, then lets an admin in', async () => {
    let result: boolean | UrlTree | undefined;
    run().subscribe((r) => (result = r));
    expect(loads).toBe(1);
    expect(result).toBeUndefined();

    user.set(ADMIN);
    known.next(true);

    expect(result).toBe(true);
  });

  it('sends a guest to sign in and back to the same admin page', async () => {
    known.next(true);

    const result = await firstValueFrom(run());

    expect(urlOf(result)).toBe('/account/login?returnUrl=%2Fadmin%2Forders%3Fstatus%3Dall');
  });

  it('sends a signed-in customer to the home page', async () => {
    user.set({ ...ADMIN, isAdmin: false });
    known.next(true);

    const result = await firstValueFrom(run());

    expect(urlOf(result)).toBe('/');
  });
});
