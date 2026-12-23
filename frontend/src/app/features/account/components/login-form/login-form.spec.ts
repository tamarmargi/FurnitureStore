import { ComponentFixture, TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { provideRouter } from '@angular/router';
import { Observable, of, throwError } from 'rxjs';
import { ApiError } from '../../../../core/api-error';
import { Turnstile } from '../../../../core/turnstile/turnstile';
import { LoginRequest, LoginResponse } from '../../../../models/account.model';
import { CurrentUser } from '../../../../models/user.model';
import { AccountApiService } from '../../../../services/account-api.service';
import { LoginForm } from './login-form';

const USER: CurrentUser = { id: 1, fullName: 'רחל', email: 'r@b.co', phone: null, isAdmin: false };

describe('LoginForm', () => {
  let fixture: ComponentFixture<LoginForm>;
  let requests: LoginRequest[];
  let respond: () => Observable<LoginResponse>;
  let codes: string[];
  let signedIn: CurrentUser[];
  const el = () => fixture.nativeElement as HTMLElement;
  const input = (id: string) => el().querySelector<HTMLInputElement>(`#${id}`)!;

  /** ממלא שדה כמו הקלדה. */
  function type(id: string, value: string): void {
    input(id).value = value;
    input(id).dispatchEvent(new Event('input'));
  }

  /** שולח את הטופס שמוצג ומחכה לעדכון. */
  async function submit(): Promise<void> {
    el().querySelector('form')!.dispatchEvent(new Event('submit', { cancelable: true }));
    await fixture.whenStable();
  }

  beforeEach(async () => {
    requests = [];
    codes = [];
    signedIn = [];
    respond = () => of({ requiresTwoFactor: false, user: USER });
    TestBed.configureTestingModule({
      imports: [LoginForm],
      providers: [
        provideRouter([]),
        {
          provide: AccountApiService,
          useValue: {
            login: (r: LoginRequest) => {
              requests.push(r);
              return respond();
            },
            verifyCode: (code: string, rememberMe: boolean) => {
              codes.push(`${code}${rememberMe ? '+remember' : ''}`);
              return code === '123456'
                ? of(USER)
                : throwError(() => new ApiError(401, 'הקוד שגוי או שפג תוקפו.', null, {}, null, null));
            },
          },
        },
      ],
    });
    fixture = TestBed.createComponent(LoginForm);
    fixture.componentInstance.signedIn.subscribe((u) => signedIn.push(u));
    await fixture.whenStable();
  });

  it('asks for the email and password', async () => {
    await submit();

    expect([...el().querySelectorAll('.error')].map((e) => e.textContent?.trim())).toEqual([
      'יש להזין כתובת מייל.',
      'יש להזין סיסמה.',
    ]);
    expect(requests).toEqual([]);
  });

  it('signs in, with "remember me" off unless ticked', async () => {
    type('login-email', ' r@b.co ');
    type('login-password', 'secret1');

    await submit();

    expect(requests).toEqual([{ email: 'r@b.co', password: 'secret1', rememberMe: false, turnstileToken: null }]);
    expect(signedIn).toEqual([USER]);
  });

  it('shows one message for a wrong password and clears the password', async () => {
    respond = () =>
      throwError(() => new ApiError(401, 'המייל או הסיסמה שגויים, או שהחשבון ננעל זמנית.', null, {}, null, {}));
    type('login-email', 'r@b.co');
    type('login-password', 'wrong1');

    await submit();

    expect(el().querySelector('.form-error')?.textContent).toContain('המייל או הסיסמה שגויים');
    expect(input('login-password').value).toBe('');
    expect(el().querySelector('app-turnstile')).toBeNull();
  });

  it('shows the bot check when the server asks for it, and sends its token', async () => {
    respond = () =>
      throwError(() => new ApiError(401, 'שגוי', null, {}, null, { requiresBotCheck: true }));
    type('login-email', 'r@b.co');
    type('login-password', 'wrong1');
    await submit();

    const turnstile = fixture.debugElement.query(By.directive(Turnstile)).componentInstance as Turnstile;
    turnstile.token.emit('token-1');
    turnstile.status.emit('ready');
    respond = () => of({ requiresTwoFactor: false, user: USER });
    type('login-password', 'right1');
    await submit();

    expect(requests[1].turnstileToken).toBe('token-1');
  });

  it("asks an admin for the emailed code, and signs her in with it", async () => {
    respond = () => of({ requiresTwoFactor: true, user: null });
    type('login-email', 'admin@b.co');
    type('login-password', 'secret1');
    el().querySelector<HTMLInputElement>('[formcontrolname="rememberMe"]')!.click();
    await submit();
    expect(input('login-code')).not.toBeNull();

    type('login-code', '111111');
    await submit();
    expect(el().querySelector('.form-error')?.textContent).toContain('הקוד שגוי');

    type('login-code', '123456');
    await submit();
    expect(codes).toEqual(['111111+remember', '123456+remember']);
    expect(signedIn).toEqual([USER]);
  });

  it('starts a new bot check after any refusal once a token was sent (also a locked account)', async () => {
    respond = () => throwError(() => new ApiError(401, 'שגוי', null, {}, null, { requiresBotCheck: true }));
    type('login-email', 'r@b.co');
    type('login-password', 'wrong1');
    await submit();
    const turnstile = fixture.debugElement.query(By.directive(Turnstile)).componentInstance as Turnstile;
    const reset = vi.spyOn(turnstile, 'reset');
    turnstile.token.emit('token-1');
    turnstile.status.emit('ready');

    respond = () => throwError(() => new ApiError(401, 'שגוי', null, {}, null, { requiresBotCheck: false }));
    type('login-password', 'wrong2');
    await submit();

    expect(reset).toHaveBeenCalledTimes(1);
    expect(el().querySelectorAll('.error').length).toBe(0);
  });

  it('forgets the password at the code step and goes back to the start on request', async () => {
    respond = () => of({ requiresTwoFactor: true, user: null });
    type('login-email', 'admin@b.co');
    type('login-password', 'secret1');
    await submit();

    [...el().querySelectorAll<HTMLButtonElement>('button')].find((b) => b.textContent?.includes('מחדש'))!.click();
    await fixture.whenStable();

    expect(input('login-email').value).toBe('admin@b.co');
    expect(input('login-password').value).toBe('');
  });

  it('shows the password while the box is checked, and hides it again when sending (D75)', async () => {
    expect(input('login-password').type).toBe('password');

    input('login-show-password').click();
    await fixture.whenStable();
    expect(input('login-password').type).toBe('text');

    type('login-email', 'a@b.co');
    type('login-password', 'secret1');
    await submit();
    expect(input('login-password').type).toBe('password');
  });
});
