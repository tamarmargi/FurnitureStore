import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  computed,
  ElementRef,
  inject,
  Injector,
  output,
  signal,
  viewChild,
} from '@angular/core';
import { AbstractControl, FormBuilder, ReactiveFormsModule, ValidationErrors, Validators } from '@angular/forms';
import { LayoutState } from '../../../../core/layout/layout.state';
import { Turnstile, TurnstileStatus } from '../../../../core/turnstile/turnstile';
import { PASSWORD_MAX_LENGTH, PASSWORD_MIN_LENGTH } from '../../../../models/account.model';
import { CurrentUser } from '../../../../models/user.model';
import { AccountApiService } from '../../../../services/account-api.service';
import { fieldError, FieldMessages, serverErrorsOf } from '../../../../shared/form-errors';
import { emailLike, notBlank } from '../../../../shared/validators';

type Field = 'fullName' | 'email' | 'password' | 'confirmPassword';

/** The server's texts (RegisterRequestValidator, AccountRules). */
export const PASSWORD_MESSAGES: FieldMessages = {
  required: 'יש להזין סיסמה.',
  minlength: `הסיסמה חייבת להכיל לפחות ${PASSWORD_MIN_LENGTH} תווים.`,
  maxlength: 'הסיסמה ארוכה מדי.',
  pattern: 'הסיסמה חייבת להכיל לפחות ספרה אחת.',
};

/** The server's password rule: 8 to 100 characters with at least one digit. */
export const PASSWORD_VALIDATORS = [
  Validators.required,
  Validators.minLength(PASSWORD_MIN_LENGTH),
  Validators.maxLength(PASSWORD_MAX_LENGTH),
  Validators.pattern(/\d/),
];

const MESSAGES: Record<Field, FieldMessages> = {
  fullName: { required: 'יש להזין שם מלא.', maxlength: 'השם ארוך מדי.' },
  email: {
    required: 'יש להזין כתובת מייל.',
    email: 'כתובת המייל אינה תקינה.',
    maxlength: 'כתובת המייל ארוכה מדי.',
  },
  password: PASSWORD_MESSAGES,
  confirmPassword: { required: 'יש להזין שוב את הסיסמה.', mismatch: 'הסיסמאות אינן תואמות.' },
};

/** האם אימות הסיסמה זהה לסיסמה שבאותו טופס (שדה ריק נבדק ב-required). */
function samePassword(control: AbstractControl<string>): ValidationErrors | null {
  const password = control.parent?.get('password')?.value as string | undefined;
  return !control.value || control.value === password ? null : { mismatch: true };
}

/**
 * A new customer account (F19, D43, D56, D74): full name, email and a password (8+ characters with a digit) typed twice,
 * checked like the server, with a box that shows both passwords; no phone (it is asked at checkout). A line says what
 * the details are used for, with a link to the privacy policy once it has content (D78). The Cloudflare check always runs here (when the store has a key). An email that is
 * already registered gets the server's message with a hint to sign in. Emits the new, signed-in user.
 */
@Component({
  selector: 'app-register-form',
  imports: [ReactiveFormsModule, Turnstile],
  templateUrl: './register-form.html',
  styleUrls: ['../../account-forms.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class RegisterForm {
  private readonly api = inject(AccountApiService);
  private readonly layout = inject(LayoutState);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly injector = inject(Injector);
  private readonly turnstile = viewChild(Turnstile);
  private turnstileToken: string | null = null;

  readonly registered = output<CurrentUser>();
  /** "יש לך כבר חשבון?": the page moves to the sign-in tab. */
  readonly signIn = output<void>();

  protected readonly submitted = signal(false);
  protected readonly sending = signal(false);
  protected readonly formError = signal<string | null>(null);
  protected readonly emailTaken = signal(false);
  protected readonly serverErrors = signal<Record<string, string>>({});
  protected readonly turnstileStatus = signal<TurnstileStatus>('off');
  protected readonly minLength = PASSWORD_MIN_LENGTH;
  /** The privacy page, linked only when it has content (D73). */
  protected readonly privacyLink = computed(() => this.layout.pageLink('privacy'));
  /** "הצגת הסיסמה": both password fields show their text. */
  protected readonly showPassword = signal(false);

  protected readonly form = inject(FormBuilder).nonNullable.group({
    fullName: ['', [notBlank, Validators.maxLength(200)]],
    email: ['', [notBlank, emailLike, Validators.maxLength(256)]],
    password: ['', PASSWORD_VALIDATORS],
    confirmPassword: ['', [Validators.required, samePassword]],
  });

  /** בודק שוב את האימות כשהסיסמה משתנה, כדי שההודעה "אינן תואמות" תתעדכן בשני הכיוונים. */
  constructor() {
    this.form.controls.password.valueChanges
      .pipe(takeUntilDestroyed())
      .subscribe(() => this.form.controls.confirmPassword.updateValueAndValidity({ emitEvent: false }));
  }

  /** הודעת השגיאה של שדה. */
  protected errorOf(field: Field): string | null {
    return fieldError(this.form.controls[field], this.submitted(), MESSAGES[field], this.serverErrors()[field]);
  }

  /** שומר את מצב בדיקת Turnstile. */
  protected onTurnstileStatus(status: TurnstileStatus): void {
    this.turnstileStatus.set(status);
  }

  /** שומר את הטוקן של Turnstile. */
  protected onTurnstileToken(token: string | null): void {
    this.turnstileToken = token;
  }

  /** בודק ושולח (הסיסמה חוזרת להיות מוסתרת, כדי שהדפדפן יציע לשמור אותה); בהצלחה הלקוח מחובר מיד. */
  protected submit(): void {
    if (this.sending() || this.turnstileStatus() === 'waiting') return;
    this.submitted.set(true);
    if (this.form.invalid) {
      this.focus('[aria-invalid="true"]');
      return;
    }
    const v = this.form.getRawValue();
    // Back to password fields before the request goes out, so the browser offers to save the password.
    this.showPassword.set(false);
    this.hidePasswords('#reg-password, #reg-confirm');
    this.sending.set(true);
    this.formError.set(null);
    this.emailTaken.set(false);
    this.serverErrors.set({});
    this.api
      .register({
        fullName: v.fullName.trim(),
        email: v.email.trim(),
        password: v.password,
        phone: null,
        turnstileToken: this.turnstileToken,
      })
      .subscribe({
        next: (user) => {
          this.sending.set(false);
          this.registered.emit(user);
        },
        error: (error: unknown) => {
          this.sending.set(false);
          // A Turnstile token is good for one use only.
          this.turnstile()?.reset();
          const { byField, message } = serverErrorsOf(
            error,
            ['fullName', 'email', 'password', 'turnstileToken'],
            'לא הצלחנו ליצור את החשבון. נסו שוב.',
          );
          const { turnstileToken: botMessage, ...fields } = byField;
          this.serverErrors.set(fields);
          this.emailTaken.set((error as { status?: number }).status === 409);
          this.formError.set(botMessage ?? message);
          this.focus(Object.keys(fields).length ? '[aria-invalid="true"]' : '.form-error');
        },
      });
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
