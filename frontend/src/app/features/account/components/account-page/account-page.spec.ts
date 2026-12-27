import { signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { Observable, of, throwError } from 'rxjs';
import { ApiError } from '../../../../core/api-error';
import { AuthService } from '../../../../core/auth.service';
import { ToastService } from '../../../../core/toast/toast.service';
import { AccountProfile } from '../../../../models/order.model';
import { CurrentUser } from '../../../../models/user.model';
import { AccountApiService } from '../../../../services/account-api.service';
import { ConfirmService } from '../../../../shared/confirm/confirm.service';
import { CartState } from '../../../cart/cart.state';
import { AccountPage } from './account-page';

const USER: CurrentUser = { id: 1, fullName: 'רחל כהן', email: 'r@b.co', phone: null, isAdmin: false };
const PROFILE: AccountProfile = {
  fullName: 'רחל כהן',
  email: 'r@b.co',
  phone: '0501234567',
  address: { city: 'בני ברק', street: 'רבי עקיבא 5', floor: null, hasElevator: false, notes: null },
};

describe('AccountPage', () => {
  let fixture: ComponentFixture<AccountPage>;
  let calls: string[];
  let emailChange: () => Observable<void>;
  let deleteAccount: () => Observable<void>;
  let sure: boolean;
  const user = signal<CurrentUser | null>(USER);
  const known = signal(true);
  const el = () => fixture.nativeElement as HTMLElement;
  const section = (title: string) =>
    [...el().querySelectorAll('section')].find((s) => s.querySelector('h2')?.textContent === title)!;

  /** פותח את האזור האישי. */
  async function open(): Promise<void> {
    TestBed.configureTestingModule({
      imports: [AccountPage],
      providers: [
        provideRouter([]),
        {
          provide: AuthService,
          useValue: {
            known,
            currentUser: user,
            isSignedIn: () => user() !== null,
            signOut: () => {
              calls.push('logout');
              user.set(null);
              return of(undefined);
            },
            markSignedOut: () => {
              calls.push('signed out');
              user.set(null);
            },
          },
        },
        { provide: CartState, useValue: { refresh: () => calls.push('cart') } },
        { provide: ToastService, useValue: { show: (text: string) => calls.push(`toast ${text}`) } },
        {
          provide: AccountApiService,
          useValue: {
            profile: () => of(PROFILE),
            updateProfile: (r: { fullName: string; phone: string | null }) => {
              calls.push(`profile ${r.fullName} ${r.phone}`);
              return of({ ...PROFILE, ...r });
            },
            deleteAddress: () => {
              calls.push('delete address');
              return of({ ...PROFILE, address: null });
            },
            requestEmailChange: (email: string) => {
              calls.push(`email ${email}`);
              return emailChange();
            },
            deleteAccount: (password: string) => {
              calls.push(`delete account ${password}`);
              return deleteAccount();
            },
          },
        },
        {
          provide: ConfirmService,
          useValue: {
            ask: (message: string) => {
              calls.push(`ask ${message}`);
              return Promise.resolve(sure);
            },
          },
        },
      ],
    });
    vi.spyOn(TestBed.inject(Router), 'navigate').mockImplementation(async (commands, extras) => {
      calls.push(`navigate ${JSON.stringify(commands)} ${JSON.stringify(extras?.queryParams)}`);
      return true;
    });
    vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockImplementation(async (url) => {
      calls.push(`go ${String(url)}`);
      return true;
    });
    fixture = TestBed.createComponent(AccountPage);
    await fixture.whenStable();
  }

  beforeEach(() => {
    calls = [];
    user.set(USER);
    emailChange = () => of(undefined);
    deleteAccount = () => of(undefined);
    sure = true;
  });

  /** מקליד סיסמה בטופס המחיקה ושולח אותו. */
  async function deleteWith(password: string): Promise<HTMLElement> {
    const box = section('מחיקת החשבון');
    const input = box.querySelector<HTMLInputElement>('#acc-delete-password')!;
    input.value = password;
    input.dispatchEvent(new Event('input'));
    box.querySelector('form')!.dispatchEvent(new Event('submit', { cancelable: true }));
    await fixture.whenStable();
    return box;
  }

  it('sends a guest to sign in and back here', async () => {
    user.set(null);

    await open();

    expect(calls).toContain('navigate ["/account/login"] {"returnUrl":"/account"}');
  });

  it('shows the details and the saved address, and saves the details', async () => {
    await open();
    const details = section('הפרטים שלי');
    expect(details.querySelector<HTMLInputElement>('#acc-phone')!.value).toBe('0501234567');
    expect(section('כתובת להובלה').querySelector<HTMLInputElement>('#addr-city')!.value).toBe('בני ברק');

    const phone = details.querySelector<HTMLInputElement>('#acc-phone')!;
    phone.value = '';
    phone.dispatchEvent(new Event('input'));
    details.querySelector('form')!.dispatchEvent(new Event('submit', { cancelable: true }));
    await fixture.whenStable();

    expect(calls).toContain('profile רחל כהן null');
    expect(details.textContent).toContain('הפרטים נשמרו.');
  });

  it('removes the saved address', async () => {
    await open();

    [...section('כתובת להובלה').querySelectorAll<HTMLButtonElement>('button')]
      .find((b) => b.textContent?.includes('מחיקת'))!
      .click();
    await fixture.whenStable();

    expect(calls).toContain('delete address');
    expect(section('כתובת להובלה').querySelector<HTMLInputElement>('#addr-city')!.value).toBe('');
  });

  it('sends a confirmation link for a new email, and shows the server refusal', async () => {
    await open();
    const email = section('כתובת המייל');
    const input = email.querySelector<HTMLInputElement>('#acc-new-email')!;
    input.value = 'r@b.co';
    input.dispatchEvent(new Event('input'));
    email.querySelector('form')!.dispatchEvent(new Event('submit', { cancelable: true }));
    await fixture.whenStable();
    expect(email.textContent).toContain('זו כבר הכתובת של החשבון.');

    emailChange = () => throwError(() => new ApiError(409, 'כבר קיים חשבון עם כתובת המייל הזו.', null, {}, null, null));
    input.value = 'taken@b.co';
    input.dispatchEvent(new Event('input'));
    email.querySelector('form')!.dispatchEvent(new Event('submit', { cancelable: true }));
    await fixture.whenStable();
    expect(email.querySelector('.form-error')?.textContent).toContain('כבר קיים חשבון');

    emailChange = () => of(undefined);
    input.value = 'new@b.co';
    input.dispatchEvent(new Event('input'));
    email.querySelector('form')!.dispatchEvent(new Event('submit', { cancelable: true }));
    await fixture.whenStable();
    expect(email.textContent).toContain('שלחנו קישור אישור');
  });

  it('signs out, reloads the cart and goes home', async () => {
    await open();

    section('התנתקות').querySelector<HTMLButtonElement>('button')!.click();
    await fixture.whenStable();

    expect(calls).toEqual(expect.arrayContaining(['logout', 'cart', 'go /']));
    expect(calls.some((c) => c.startsWith('navigate ["/account/login"]'))).toBe(false);
  });

  it('keeps an address being typed when the details are saved', async () => {
    await open();
    const address = section('כתובת להובלה');
    const city = address.querySelector<HTMLInputElement>('#addr-city')!;
    city.value = 'ירושלים';
    city.dispatchEvent(new Event('input'));

    section('הפרטים שלי').querySelector('form')!.dispatchEvent(new Event('submit', { cancelable: true }));
    await fixture.whenStable();

    expect(calls).toContain('profile רחל כהן 0501234567');
    expect(address.querySelector<HTMLInputElement>('#addr-city')!.value).toBe('ירושלים');
  });

  it('can send again after the server refused the new email', async () => {
    await open();
    const email = section('כתובת המייל');
    const input = email.querySelector<HTMLInputElement>('#acc-new-email')!;
    emailChange = () =>
      throwError(() => new ApiError(400, 'שגיאה', null, { NewEmail: ['כתובת המייל אינה תקינה.'] }, null, null));
    input.value = 'bad@b';
    input.dispatchEvent(new Event('input'));
    email.querySelector('form')!.dispatchEvent(new Event('submit', { cancelable: true }));
    await fixture.whenStable();

    emailChange = () => of(undefined);
    input.value = 'good@b.co';
    input.dispatchEvent(new Event('input'));
    email.querySelector('form')!.dispatchEvent(new Event('submit', { cancelable: true }));
    await fixture.whenStable();

    expect(calls.filter((c) => c.startsWith('email '))).toEqual(['email bad@b', 'email good@b.co']);
  });

  it('asks for the password before deleting, and deletes nothing when the window is cancelled', async () => {
    await open();

    const box = await deleteWith('');
    expect(box.textContent).toContain('יש להזין סיסמה.');
    expect(calls.some((c) => c.startsWith('ask'))).toBe(false);

    sure = false;
    await deleteWith('Secret123');
    expect(calls.some((c) => c.startsWith('ask למחוק את החשבון?'))).toBe(true);
    expect(calls.some((c) => c.startsWith('delete account'))).toBe(false);
  });

  it('shows a wrong password on the field and an order in progress under the form', async () => {
    await open();

    deleteAccount = () => throwError(() => new ApiError(400, 'הסיסמה שגויה.', null, {}, null, null));
    let box = await deleteWith('Wrong123');
    expect(box.querySelector('#acc-delete-password-error')?.textContent).toContain('הסיסמה שגויה.');

    deleteAccount = () =>
      throwError(() => new ApiError(409, 'יש לך הזמנה בתהליך. אפשר למחוק את החשבון אחרי שההזמנה תימסר.', null, {}, null, null));
    box = await deleteWith('Secret123');
    expect(box.querySelector('#acc-delete-password-error')).toBeNull();
    expect(box.querySelector('.form-error')?.textContent).toContain('יש לך הזמנה בתהליך');
    expect(calls).not.toContain('signed out');
  });

  it('after deleting: signs out here, reloads the cart and goes home', async () => {
    await open();

    await deleteWith('Secret123');

    expect(calls).toEqual(
      expect.arrayContaining(['delete account Secret123', 'signed out', 'cart', 'toast החשבון נמחק.', 'go /']),
    );
    expect(calls.some((c) => c.startsWith('navigate ["/account/login"]'))).toBe(false);
  });
});
