import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter, Router } from '@angular/router';
import { Observable, of, throwError } from 'rxjs';
import { ApiError } from '../../../../core/api-error';
import { ResetPasswordRequest } from '../../../../models/account.model';
import { AccountApiService } from '../../../../services/account-api.service';
import { ResetPasswordPage } from './reset-password-page';

describe('ResetPasswordPage', () => {
  let fixture: ComponentFixture<ResetPasswordPage>;
  let requests: ResetPasswordRequest[];
  let respond: () => Observable<void>;
  let navigate: ReturnType<typeof vi.spyOn>;
  const el = () => fixture.nativeElement as HTMLElement;

  /** פותח את העמוד עם פרמטרי הקישור שניתנו. */
  async function open(query: Record<string, string>): Promise<void> {
    TestBed.configureTestingModule({
      imports: [ResetPasswordPage],
      providers: [
        provideRouter([]),
        { provide: ActivatedRoute, useValue: { snapshot: { queryParamMap: convertToParamMap(query) } } },
        {
          provide: AccountApiService,
          useValue: {
            resetPassword: (r: ResetPasswordRequest) => {
              requests.push(r);
              return respond();
            },
          },
        },
      ],
    });
    navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    fixture = TestBed.createComponent(ResetPasswordPage);
    await fixture.whenStable();
  }

  /** ממלא את שתי הסיסמאות ושולח. */
  async function send(password: string, confirm: string): Promise<void> {
    for (const [id, value] of [['reset-password', password], ['reset-confirm', confirm]]) {
      const input = el().querySelector<HTMLInputElement>(`#${id}`)!;
      input.value = value;
      input.dispatchEvent(new Event('input'));
    }
    el().querySelector('form')!.dispatchEvent(new Event('submit', { cancelable: true }));
    await fixture.whenStable();
  }

  beforeEach(() => {
    requests = [];
    respond = () => of(undefined);
  });

  it('says the link is incomplete without the user id and token', async () => {
    await open({ token: 'x' });

    expect(el().querySelector('form')).toBeNull();
    expect(el().textContent).toContain('הקישור אינו שלם');
  });

  it('asks for the same password twice', async () => {
    await open({ uid: '7', token: 'abc' });

    await send('password1', 'password2');

    expect(el().textContent).toContain('הסיסמאות אינן זהות.');
    expect(requests).toEqual([]);
  });

  it('saves the new password with the link details', async () => {
    await open({ uid: '7', token: 'abc' });

    await send('password1', 'password1');

    expect(requests).toEqual([{ userId: 7, token: 'abc', newPassword: 'password1' }]);
    expect(el().textContent).toContain('הסיסמה עודכנה');
  });

  it('offers a new link when this one expired', async () => {
    await open({ uid: '7', token: 'abc' });
    respond = () =>
      throwError(() => new ApiError(400, 'הקישור לאיפוס הסיסמה אינו תקין או שפג תוקפו. בקשו קישור חדש.', null, {}, null, null));

    await send('password1', 'password1');

    expect(el().querySelector('.form-error')?.textContent).toContain('פג תוקפו');
    expect(el().querySelector('a[href="/account/forgot-password"]')).not.toBeNull();
  });

  it('removes the token from the address once read', async () => {
    await open({ uid: '7', token: 'abc' });

    expect(navigate).toHaveBeenCalledWith([], expect.objectContaining({ queryParams: {}, replaceUrl: true }));
  });
});
