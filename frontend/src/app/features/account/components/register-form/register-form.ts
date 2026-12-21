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
import { Turnstile, TurnstileStatus } from '../../../../core/turnstile/turnstile';
import { PASSWORD_MAX_LENGTH, PASSWORD_MIN_LENGTH } from '../../../../models/account.model';
import { CurrentUser } from '../../../../models/user.model';
import { AccountApiService } from '../../../../services/account-api.service';
import { fieldError, FieldMessages, serverErrorsOf } from '../../../../shared/form-errors';
import { emailLike, israeliPhone, notBlank } from '../../../../shared/validators';

type Field = 'fullName' | 'email' | 'phone' | 'password';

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
  phone: { phone: 'מספר הטלפון אינו תקין.' },
  password: PASSWORD_MESSAGES,
};

/**
 * A new customer account (F19, D43, D56): full name, email, an optional phone and a password (8+ characters with a
 * digit), checked like the server. The Cloudflare check always runs here (when the store has a key). An email that is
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

  protected readonly form = inject(FormBuilder).nonNullable.group({
    fullName: ['', [notBlank, Validators.maxLength(200)]],
    email: ['', [notBlank, emailLike, Validators.maxLength(256)]],
    phone: ['', [israeliPhone]],
    password: ['', PASSWORD_VALIDATORS],
  });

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

  /** בודק ושולח; בהצלחה הלקוח מחובר מיד. */
  protected submit(): void {
    if (this.sending() || this.turnstileStatus() === 'waiting') return;
    this.submitted.set(true);
    if (this.form.invalid) {
      this.focus('[aria-invalid="true"]');
      return;
    }
    const v = this.form.getRawValue();
    this.sending.set(true);
    this.formError.set(null);
    this.emailTaken.set(false);
    this.serverErrors.set({});
    this.api
      .register({
        fullName: v.fullName.trim(),
        email: v.email.trim(),
        password: v.password,
        phone: v.phone.trim() || null,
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
            ['fullName', 'email', 'phone', 'password', 'turnstileToken'],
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

  /** מעביר את הפוקוס לאלמנט הראשון שמתאים, אחרי שהמסך התעדכן. */
  private focus(selector: string): void {
    afterNextRender(
      () => this.host.nativeElement.querySelector<HTMLElement>(selector)?.focus(),
      { injector: this.injector },
    );
  }
}
