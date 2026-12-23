import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  inject,
  Injector,
  output,
  signal,
  viewChild,
} from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { ApiError } from '../../../../core/api-error';
import { SITE_LINKS } from '../../../../core/layout/site-links';
import { Turnstile, TurnstileStatus } from '../../../../core/turnstile/turnstile';
import { CurrentUser } from '../../../../models/user.model';
import { AccountApiService } from '../../../../services/account-api.service';
import { fieldError, FieldMessages, serverErrorsOf } from '../../../../shared/form-errors';
import { emailLike, notBlank } from '../../../../shared/validators';

const MESSAGES: Record<'email' | 'password' | 'code', FieldMessages> = {
  email: { required: 'יש להזין כתובת מייל.', email: 'כתובת המייל אינה תקינה.' },
  password: { required: 'יש להזין סיסמה.' },
  code: { required: 'יש להזין את הקוד שנשלח במייל.', pattern: 'הקוד הוא 6 ספרות.' },
};

/**
 * Sign-in with email and password (F19, D21, D43, D56), with a box that shows the password (D75). "זכרו אותי" is
 * never ticked in advance. One message for a
 * wrong password and a locked account, so nobody learns which emails are registered. From the 4th wrong attempt the
 * server asks for the Cloudflare check, which then shows here. An admin gets a second step: the 6-digit code that
 * was emailed to her. Emits the signed-in user; the page decides where to go.
 */
@Component({
  selector: 'app-login-form',
  imports: [ReactiveFormsModule, RouterLink, Turnstile],
  templateUrl: './login-form.html',
  styleUrls: ['../../account-forms.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class LoginForm {
  private readonly api = inject(AccountApiService);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly injector = inject(Injector);
  private readonly turnstile = viewChild(Turnstile);

  readonly signedIn = output<CurrentUser>();

  protected readonly links = SITE_LINKS;
  protected readonly submitted = signal(false);
  protected readonly sending = signal(false);
  protected readonly formError = signal<string | null>(null);
  protected readonly serverErrors = signal<Record<string, string>>({});
  /** The server asked for the bot check (4th wrong attempt): the widget shows and its token is sent. */
  protected readonly needsBotCheck = signal(false);
  protected readonly turnstileStatus = signal<TurnstileStatus>('off');
  /** An admin's second step: the code sent by email. */
  protected readonly codeStep = signal(false);
  /** "הצגת הסיסמה": the password field shows its text (D75). */
  protected readonly showPassword = signal(false);
  private turnstileToken: string | null = null;

  protected readonly form = inject(FormBuilder).nonNullable.group({
    email: ['', [notBlank, emailLike]],
    password: ['', [Validators.required]],
    rememberMe: [false],
  });
  protected readonly codeForm = inject(FormBuilder).nonNullable.group({
    code: ['', [notBlank, Validators.pattern(/^\s*\d{6}\s*$/)]],
  });

  /** הודעת השגיאה של שדה בהתחברות או בשלב הקוד. */
  protected errorOf(field: 'email' | 'password' | 'code'): string | null {
    const control = field === 'code' ? this.codeForm.controls.code : this.form.controls[field];
    return fieldError(control, this.submitted(), MESSAGES[field], this.serverErrors()[field]);
  }

  /** שומר את מצב בדיקת Turnstile. */
  protected onTurnstileStatus(status: TurnstileStatus): void {
    this.turnstileStatus.set(status);
  }

  /** שומר את הטוקן של Turnstile. */
  protected onTurnstileToken(token: string | null): void {
    this.turnstileToken = token;
  }

  /**
   * שולח מייל וסיסמה (הסיסמה חוזרת להיות מוסתרת). מנהלת עוברת לשלב הקוד; שגיאה מציגה את ההודעה (ואת בדיקת הבוטים
   * כשהשרת ביקש).
   */
  protected submit(): void {
    if (this.sending() || (this.needsBotCheck() && this.turnstileStatus() === 'waiting')) return;
    this.submitted.set(true);
    if (this.form.invalid) {
      this.focus('[aria-invalid="true"]');
      return;
    }
    const v = this.form.getRawValue();
    const sentToken = this.needsBotCheck();
    // Back to a password field before the request goes out, so the browser offers to save the password.
    this.showPassword.set(false);
    this.hidePasswords('#login-password');
    this.start();
    this.api
      .login({
        email: v.email.trim(),
        password: v.password,
        rememberMe: v.rememberMe,
        turnstileToken: this.needsBotCheck() ? this.turnstileToken : null,
      })
      .subscribe({
        next: (response) => {
          this.sending.set(false);
          if (response.user) {
            this.signedIn.emit(response.user);
          } else if (response.requiresTwoFactor) {
            // The password is not needed any more: it does not stay in the page during the code step.
            this.form.controls.password.reset('');
            this.codeStep.set(true);
            this.submitted.set(false);
            this.focus('#login-code');
          }
        },
        error: (error: unknown) => {
          this.sending.set(false);
          // The password is never kept after a failed attempt (and "empty" is not shown as a second error).
          this.form.controls.password.reset('');
          this.submitted.set(false);
          // A token is good for one try, whatever the refusal (wrong password, locked, too many requests).
          if (sentToken) this.turnstile()?.reset();
          if (error instanceof ApiError && (error.body as { requiresBotCheck?: boolean } | null)?.requiresBotCheck) {
            this.needsBotCheck.set(true);
          }
          this.fail(error, ['email', 'password']);
        },
      });
  }

  /** שולח את הקוד שהגיע במייל (מנהלת). */
  protected submitCode(): void {
    if (this.sending()) return;
    this.submitted.set(true);
    if (this.codeForm.invalid) {
      this.focus('#login-code');
      return;
    }
    this.start();
    this.api
      .verifyCode(this.codeForm.controls.code.value.trim(), this.form.controls.rememberMe.value)
      .subscribe({
        next: (user) => {
          this.sending.set(false);
          this.signedIn.emit(user);
        },
        error: (error: unknown) => {
          this.sending.set(false);
          this.codeForm.controls.code.reset('');
          this.fail(error, ['code']);
        },
      });
  }

  /** חוזר מהקוד להתחברות מההתחלה (למשל כשהקוד פג). */
  protected restart(): void {
    this.codeStep.set(false);
    this.codeForm.reset();
    this.formError.set(null);
    this.submitted.set(false);
    this.focus('#login-email');
  }

  /** מתחיל שליחה: מנקה הודעות קודמות. */
  private start(): void {
    this.sending.set(true);
    this.formError.set(null);
    this.serverErrors.set({});
  }

  /** מציג את סירוב השרת ומעביר אליו את הפוקוס. */
  private fail(error: unknown, fields: string[]): void {
    const { byField, message } = serverErrorsOf(error, fields, 'לא הצלחנו להתחבר. נסו שוב.');
    this.serverErrors.set(byField);
    this.formError.set(message);
    this.focus('.form-error');
  }

  /** מחזיר מיד את שדות הסיסמה למצב מוסתר, בלי לחכות לעדכון המסך. */
  private hidePasswords(selector: string): void {
    this.host.nativeElement.querySelectorAll<HTMLInputElement>(selector).forEach((input) => (input.type = 'password'));
  }

  /** מעביר את הפוקוס לאלמנט הראשון שמתאים, אחרי שהמסך התעדכן. */
  private focus(selector: string): void {
    afterNextRender(
      () => this.host.nativeElement.querySelector<HTMLElement>(selector)?.focus(),
      { injector: this.injector },
    );
  }
}
