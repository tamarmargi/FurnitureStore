import { signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, Router } from '@angular/router';
import { BehaviorSubject, of } from 'rxjs';
import { AuthService } from '../../../../core/auth.service';
import { CurrentUser } from '../../../../models/user.model';
import { AccountApiService } from '../../../../services/account-api.service';
import { CartState } from '../../../cart/cart.state';
import { AuthPage } from './auth-page';

const USER: CurrentUser = { id: 1, fullName: 'רחל', email: 'r@b.co', phone: null, isAdmin: false };

describe('AuthPage', () => {
  let fixture: ComponentFixture<AuthPage>;
  let navigations: { url: unknown; extras: unknown }[];
  let refreshes: number;
  const params = new BehaviorSubject(convertToParamMap({ tab: 'login' }));
  const query = new BehaviorSubject(convertToParamMap({ returnUrl: '/checkout' }));
  const user = signal<CurrentUser | null>(null);
  const known = signal(true);
  const el = () => fixture.nativeElement as HTMLElement;

  /** פותח את העמוד בלשונית ובכתובת החזרה שניתנו. */
  async function open(tab: string, returnUrl: string | null): Promise<void> {
    params.next(convertToParamMap({ tab }));
    query.next(convertToParamMap(returnUrl ? { returnUrl } : {}));
    TestBed.configureTestingModule({
      imports: [AuthPage],
      providers: [
        { provide: ActivatedRoute, useValue: { paramMap: params, queryParamMap: query } },
        {
          provide: Router,
          useValue: {
            navigateByUrl: (url: unknown, extras: unknown) => navigations.push({ url, extras }),
            navigate: (url: unknown, extras: unknown) => {
              navigations.push({ url, extras });
              return Promise.resolve(true);
            },
          },
        },
        {
          provide: AuthService,
          useValue: {
            known,
            isSignedIn: () => user() !== null,
            currentUser: user,
            signedIn: (u: CurrentUser) => user.set(u),
          },
        },
        { provide: CartState, useValue: { refresh: () => refreshes++ } },
        { provide: AccountApiService, useValue: { login: () => of(null) } },
      ],
    });
    fixture = TestBed.createComponent(AuthPage);
    await fixture.whenStable();
  }

  beforeEach(() => {
    navigations = [];
    refreshes = 0;
    user.set(null);
  });

  it('shows the tab from the address', async () => {
    await open('register', null);

    expect(el().querySelector('h1')?.textContent).toBe('הרשמה');
    expect(el().querySelector('#tab-register')?.getAttribute('aria-selected')).toBe('true');
  });

  it('after signing in reloads the cart and returns to the page the customer came from', async () => {
    await open('login', '/checkout');

    (fixture.componentInstance as unknown as { done(u: CurrentUser): void }).done(USER);
    await fixture.whenStable();

    expect(refreshes).toBe(1);
    expect(navigations.at(-1)?.url).toBe('/checkout');
  });

  it('takes an admin with no page to return to straight to the admin area', async () => {
    await open('login', null);

    (fixture.componentInstance as unknown as { done(u: CurrentUser): void }).done({ ...USER, isAdmin: true });
    await fixture.whenStable();

    expect(navigations.at(-1)?.url).toBe('/admin');
  });

  it('never returns to another site', async () => {
    user.set(USER);

    await open('login', 'https://evil.example');

    expect(navigations.at(-1)?.url).toBe('/account');
  });

  it('keeps the return page when switching tabs', async () => {
    await open('login', '/checkout');

    el().querySelector<HTMLButtonElement>('#tab-register')!.click();

    expect(navigations.at(-1)).toEqual({
      url: ['/account/register'],
      extras: { queryParams: { returnUrl: '/checkout' }, replaceUrl: true, scroll: 'manual' },
    });
  });

  it('moves between the tabs with the arrow keys and keeps the focus on the chosen tab', async () => {
    await open('login', null);
    const login = el().querySelector<HTMLButtonElement>('#tab-login')!;
    login.focus();

    login.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowLeft', bubbles: true }));
    params.next(convertToParamMap({ tab: 'register' }));
    await fixture.whenStable();
    await fixture.whenStable();

    expect(navigations.at(-1)?.url).toEqual(['/account/register']);
    expect(document.activeElement?.id).toBe('tab-register');
  });
});
