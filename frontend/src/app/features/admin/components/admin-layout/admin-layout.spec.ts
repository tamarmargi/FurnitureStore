import { signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { Observable, of, throwError } from 'rxjs';
import { ApiError } from '../../../../core/api-error';
import { AuthService } from '../../../../core/auth.service';
import { ToastService } from '../../../../core/toast/toast.service';
import { CurrentUser } from '../../../../models/user.model';
import { AdminLayout } from './admin-layout';

const ADMIN: CurrentUser = { id: 1, fullName: 'מנהלת החנות', email: 'a@b.co', phone: null, isAdmin: true };

describe('AdminLayout', () => {
  let fixture: ComponentFixture<AdminLayout>;
  let signOut: () => Observable<void>;
  let toasts: string[];
  const user = signal<CurrentUser | null>(ADMIN);
  const known = signal(true);
  const el = () => fixture.nativeElement as HTMLElement;

  beforeEach(async () => {
    user.set(ADMIN);
    toasts = [];
    signOut = () => of(undefined);
    TestBed.configureTestingModule({
      imports: [AdminLayout],
      providers: [
        provideRouter([]),
        {
          provide: AuthService,
          useValue: { known, currentUser: user, signOut: () => signOut() },
        },
        { provide: ToastService, useValue: { show: (t: string) => toasts.push(t) } },
      ],
    });
    fixture = TestBed.createComponent(AdminLayout);
    await fixture.whenStable();
  });

  it("shows the admin screens and the admin's name", () => {
    expect([...el().querySelectorAll('nav a')].map((a) => a.textContent?.trim())).toEqual([
      'לוח בקרה',
      'הזמנות',
      'תשלומים לבדיקה',
      'מוצרים',
      'קטגוריות',
      'ספריית מאפיינים',
      'תוכן האתר',
      'קופונים',
      'פניות',
      'משתמשי ניהול',
      'יומן שינויים',
    ]);
    expect(el().querySelector('.who')?.textContent).toBe('מנהלת החנות');
  });

  it('shows who built the site at the bottom of the sidebar, with a link to write to her', () => {
    const credit = el().querySelector('.foot .credit')!;
    expect(credit.textContent?.replace(/\s+/g, ' ').trim()).toBe('בניית אתרים: tamar48719@gmail.com');
    expect(credit.querySelector('a')?.getAttribute('href')).toBe('mailto:tamar48719@gmail.com');
  });

  it('opens the sidebar on a narrow screen with the focus in it, and leaves the rest of the page inert', async () => {
    const burger = el().querySelector<HTMLButtonElement>('.burger')!;

    burger.click();
    await fixture.whenStable();

    expect(burger.getAttribute('aria-expanded')).toBe('true');
    expect(el().querySelector('.admin')?.classList).toContain('menu-open');
    expect(document.activeElement?.textContent?.trim()).toBe('לוח בקרה');
    expect(el().querySelector('#admin-main')?.hasAttribute('inert')).toBe(true);
    expect(el().querySelector('.topbar')?.hasAttribute('inert')).toBe(true);
  });

  it('closes the sidebar with Escape, its close button or the backdrop, and returns the focus to the menu button', async () => {
    // The test window counts as wide, where the menu button is hidden (and cannot take the focus): show it, as on a
    // narrow screen.
    const narrow = document.createElement('style');
    narrow.textContent = '.topbar { display: flex !important; }';
    document.head.appendChild(narrow);
    const burger = el().querySelector<HTMLButtonElement>('.burger')!;
    for (const close of [
      () => el().querySelector('#admin-side')!.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' })),
      () => el().querySelector<HTMLButtonElement>('.close')!.click(),
      () => el().querySelector<HTMLElement>('.backdrop')!.click(),
    ]) {
      burger.click();
      await fixture.whenStable();

      close();
      await fixture.whenStable();

      expect(burger.getAttribute('aria-expanded')).toBe('false');
      expect(el().querySelector('#admin-main')?.hasAttribute('inert')).toBe(false);
      expect(document.activeElement).toBe(burger);
    }
    narrow.remove();
  });

  it('signs out and goes to the site home page, not to sign in', async () => {
    const router = TestBed.inject(Router);
    const home = vi.spyOn(router, 'navigateByUrl').mockResolvedValue(true);
    const signIn = vi.spyOn(router, 'navigate').mockResolvedValue(true);

    [...el().querySelectorAll<HTMLButtonElement>('.foot button')].at(-1)!.click();
    user.set(null);
    await fixture.whenStable();

    expect(home).toHaveBeenCalledWith('/');
    expect(signIn).not.toHaveBeenCalled();
  });

  it('treats a sign-out answered 401 (the session had already ended) as signed out', async () => {
    const router = TestBed.inject(Router);
    const home = vi.spyOn(router, 'navigateByUrl').mockResolvedValue(true);
    const signIn = vi.spyOn(router, 'navigate').mockResolvedValue(true);
    signOut = () => {
      user.set(null);
      return throwError(() => new ApiError(401, 'לא מחובר', null, {}, null, null));
    };

    [...el().querySelectorAll<HTMLButtonElement>('.foot button')].at(-1)!.click();
    await fixture.whenStable();

    expect(home).toHaveBeenCalledWith('/');
    expect(signIn).not.toHaveBeenCalled();
    expect(toasts).toEqual([]);
  });

  it('says so when signing out failed', async () => {
    signOut = () => throwError(() => new Error('down'));

    [...el().querySelectorAll<HTMLButtonElement>('.foot button')].at(-1)!.click();
    await fixture.whenStable();

    expect(toasts).toEqual(['לא הצלחנו להתנתק. נסו שוב.']);
  });

  it('sends the admin to sign in and back when the session ended while working', async () => {
    const router = TestBed.inject(Router);
    const navigate = vi.spyOn(router, 'navigate').mockResolvedValue(true);

    user.set(null);
    await fixture.whenStable();

    expect(navigate).toHaveBeenCalledWith(['/account/login'], {
      queryParams: { returnUrl: router.url },
      replaceUrl: true,
    });
  });
});
