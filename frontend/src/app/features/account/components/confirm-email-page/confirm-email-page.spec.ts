import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { Observable, of, throwError } from 'rxjs';
import { ApiError } from '../../../../core/api-error';
import { AuthService } from '../../../../core/auth.service';
import { ConfirmEmailChangeRequest } from '../../../../models/account.model';
import { AccountApiService } from '../../../../services/account-api.service';
import { ConfirmEmailPage } from './confirm-email-page';

describe('ConfirmEmailPage', () => {
  let fixture: ComponentFixture<ConfirmEmailPage>;
  let requests: ConfirmEmailChangeRequest[];
  let respond: () => Observable<void>;
  let signedOut: number;
  let navigations: unknown[];
  const el = () => fixture.nativeElement as HTMLElement;

  /** פותח את העמוד כאילו הקישור מהמייל נפתח עם ה-fragment שניתן. */
  async function open(hash: string): Promise<void> {
    history.replaceState(null, '', `/account/confirm-email${hash}`);
    TestBed.configureTestingModule({
      imports: [ConfirmEmailPage],
      providers: [
        provideRouter([]),
        {
          provide: AccountApiService,
          useValue: {
            confirmEmailChange: (r: ConfirmEmailChangeRequest) => {
              requests.push(r);
              return respond();
            },
          },
        },
        { provide: AuthService, useValue: { markSignedOut: () => signedOut++ } },
      ],
    });
    vi.spyOn(TestBed.inject(Router), 'navigate').mockImplementation(async (_commands, extras) => {
      navigations.push(extras);
      return true;
    });
    fixture = TestBed.createComponent(ConfirmEmailPage);
    await fixture.whenStable();
  }

  beforeEach(() => {
    requests = [];
    signedOut = 0;
    navigations = [];
    respond = () => of(undefined);
  });

  afterEach(() => history.replaceState(null, '', '/'));

  it('confirms with the details from the fragment, removes them from the address, and signs out', async () => {
    await open('#uid=7&email=new%40b.co&token=abc%2B1');

    expect(requests).toEqual([{ userId: 7, newEmail: 'new@b.co', token: 'abc+1' }]);
    expect(navigations[0]).toMatchObject({ fragment: undefined, replaceUrl: true });
    expect(signedOut).toBe(1);
    expect(el().textContent).toContain('יש להתחבר מחדש');
  });

  it('says the link is incomplete without sending', async () => {
    await open('#uid=7&token=abc');

    expect(requests).toEqual([]);
    expect(el().textContent).toContain('הקישור אינו שלם');
  });

  it('shows why an old or replaced link does not work', async () => {
    respond = () =>
      throwError(() => new ApiError(400, 'הקישור אינו תקין או שפג תוקפו. אפשר לבקש קישור חדש.', null, {}, null, null));

    await open('#uid=7&email=new%40b.co&token=abc');

    expect(el().querySelector('.form-error')?.textContent).toContain('פג תוקפו');
    expect(signedOut).toBe(0);
  });
});
