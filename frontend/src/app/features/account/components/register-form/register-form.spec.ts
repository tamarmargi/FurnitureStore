import { signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Observable, of, throwError } from 'rxjs';
import { ApiError } from '../../../../core/api-error';
import { LayoutState } from '../../../../core/layout/layout.state';
import { RegisterRequest } from '../../../../models/account.model';
import { CurrentUser } from '../../../../models/user.model';
import { AccountApiService } from '../../../../services/account-api.service';
import { RegisterForm } from './register-form';

const USER: CurrentUser = { id: 2, fullName: 'שרה לוי', email: 's@b.co', phone: null, isAdmin: false };

describe('RegisterForm', () => {
  let fixture: ComponentFixture<RegisterForm>;
  let requests: RegisterRequest[];
  let respond: () => Observable<CurrentUser>;
  let registered: CurrentUser[];
  let toSignIn: number;
  /** The content pages that have content (D73). */
  const pages = signal<string[]>([]);
  const el = () => fixture.nativeElement as HTMLElement;
  const errors = () => [...el().querySelectorAll('.error')].map((e) => e.textContent?.trim());

  /** ממלא שדה כמו הקלדה. */
  function type(id: string, value: string): void {
    const input = el().querySelector<HTMLInputElement>(`#${id}`)!;
    input.value = value;
    input.dispatchEvent(new Event('input'));
  }

  /** שולח את הטופס ומחכה לעדכון. */
  async function submit(): Promise<void> {
    el().querySelector('form')!.dispatchEvent(new Event('submit', { cancelable: true }));
    await fixture.whenStable();
  }

  beforeEach(async () => {
    requests = [];
    registered = [];
    toSignIn = 0;
    respond = () => of(USER);
    TestBed.configureTestingModule({
      imports: [RegisterForm],
      providers: [
        { provide: LayoutState, useValue: { pageLink: (slug: string) => (pages().includes(slug) ? `/page/${slug}` : null) } },
        {
          provide: AccountApiService,
          useValue: {
            register: (r: RegisterRequest) => {
              requests.push(r);
              return respond();
            },
          },
        },
      ],
    });
    fixture = TestBed.createComponent(RegisterForm);
    fixture.componentInstance.registered.subscribe((u) => registered.push(u));
    fixture.componentInstance.signIn.subscribe(() => toSignIn++);
    await fixture.whenStable();
  });

  it('checks the password like the server: 8 characters with a digit', async () => {
    type('reg-name', 'שרה');
    type('reg-email', 's@b.co');
    type('reg-password', 'short1');
    type('reg-confirm', 'short1');
    await submit();
    expect(errors()).toEqual(['הסיסמה חייבת להכיל לפחות 8 תווים.']);

    type('reg-password', 'longenough');
    type('reg-confirm', 'longenough');
    await submit();
    expect(errors()).toEqual(['הסיסמה חייבת להכיל לפחות ספרה אחת.']);
    expect(requests).toEqual([]);
  });

  it('creates the account without a phone (D74)', async () => {
    type('reg-name', ' שרה לוי ');
    type('reg-email', 's@b.co');
    type('reg-password', 'password1');
    type('reg-confirm', 'password1');

    await submit();

    expect(requests).toEqual([
      { fullName: 'שרה לוי', email: 's@b.co', password: 'password1', phone: null, turnstileToken: null },
    ]);
    expect(registered).toEqual([USER]);
  });

  it('offers to sign in when the email is already registered', async () => {
    respond = () => throwError(() => new ApiError(409, 'כבר קיים חשבון עם כתובת המייל הזו.', null, {}, null, null));
    type('reg-name', 'שרה');
    type('reg-email', 's@b.co');
    type('reg-password', 'password1');
    type('reg-confirm', 'password1');

    await submit();
    el().querySelector<HTMLButtonElement>('.form-error button')!.click();

    expect(el().querySelector('.form-error')?.textContent).toContain('כבר קיים חשבון');
    expect(toSignIn).toBe(1);
  });

  it('shows the bot-check refusal as a general message', async () => {
    respond = () =>
      throwError(
        () => new ApiError(400, 'שגיאה', null, { TurnstileToken: ['יש לאשר שאינך רובוט ולנסות שוב.'] }, null, null),
      );
    type('reg-name', 'שרה');
    type('reg-email', 's@b.co');
    type('reg-password', 'password1');
    type('reg-confirm', 'password1');

    await submit();

    expect(el().querySelector('.form-error')?.textContent).toContain('שאינך רובוט');
  });

  it('asks for the password twice, and says when they differ, also after the first one changes (D74)', async () => {
    expect(el().querySelector('#reg-phone')).toBeNull();
    type('reg-name', 'שרה');
    type('reg-email', 's@b.co');
    type('reg-password', 'password1');
    await submit();
    expect(errors()).toEqual(['יש להזין שוב את הסיסמה.']);

    type('reg-confirm', 'password2');
    await submit();
    expect(errors()).toEqual(['הסיסמאות אינן תואמות.']);
    expect(el().querySelector('#reg-confirm')?.getAttribute('aria-invalid')).toBe('true');
    expect(document.activeElement?.id).toBe('reg-confirm');

    type('reg-password', 'password2');
    await fixture.whenStable();
    expect(errors()).toEqual([]);
    await submit();
    expect(requests.map((r) => r.password)).toEqual(['password2']);
  });

  it('shows both passwords while the box is checked', async () => {
    const types = () => ['#reg-password', '#reg-confirm'].map((id) => el().querySelector(id)?.getAttribute('type'));
    expect(types()).toEqual(['password', 'password']);
    const box = el().querySelector<HTMLInputElement>('#reg-show-password')!;

    box.click();
    await fixture.whenStable();
    expect(types()).toEqual(['text', 'text']);

    box.click();
    await fixture.whenStable();
    expect(types()).toEqual(['password', 'password']);
  });

  it('says what the details are used for, and links to the privacy policy once it has content (D78)', async () => {
    const notice = () => el().querySelector('.privacy')!;
    expect(notice().textContent).toContain('הפרטים משמשים לניהול החשבון ולהזמנות שלך');
    expect(notice().querySelector('a')).toBeNull();

    pages.set(['privacy']);
    await fixture.whenStable();
    expect(notice().querySelector('a')?.getAttribute('href')).toBe('/page/privacy');
  });
});
