import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { AccountApiService } from '../../../../services/account-api.service';
import { ForgotPasswordPage } from './forgot-password-page';

describe('ForgotPasswordPage', () => {
  let fixture: ComponentFixture<ForgotPasswordPage>;
  let sent: string[];
  const el = () => fixture.nativeElement as HTMLElement;

  beforeEach(async () => {
    sent = [];
    TestBed.configureTestingModule({
      imports: [ForgotPasswordPage],
      providers: [
        provideRouter([]),
        {
          provide: AccountApiService,
          useValue: {
            forgotPassword: (email: string) => {
              sent.push(email);
              return of(undefined);
            },
          },
        },
      ],
    });
    fixture = TestBed.createComponent(ForgotPasswordPage);
    await fixture.whenStable();
  });

  it('asks for a valid email', async () => {
    el().querySelector('form')!.dispatchEvent(new Event('submit', { cancelable: true }));
    await fixture.whenStable();

    expect(el().querySelector('.error')?.textContent).toBe('יש להזין כתובת מייל.');
    expect(sent).toEqual([]);
  });

  it('always answers the same, without telling whether the email is registered', async () => {
    const input = el().querySelector<HTMLInputElement>('#forgot-email')!;
    input.value = ' someone@b.co ';
    input.dispatchEvent(new Event('input'));
    el().querySelector('form')!.dispatchEvent(new Event('submit', { cancelable: true }));
    await fixture.whenStable();

    expect(sent).toEqual(['someone@b.co']);
    expect(el().querySelector('.done')?.textContent).toContain('אם הכתובת רשומה אצלנו');
  });
});
