import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { SITE_LINKS } from '../../../../core/layout/site-links';
import { AccountApiService } from '../../../../services/account-api.service';
import { fieldError } from '../../../../shared/form-errors';
import { emailLike, notBlank } from '../../../../shared/validators';

/**
 * "שכחתי סיסמה", /account/forgot-password (D21, D56): the customer enters the email and gets a link to set a new
 * password. The answer is always the same whether or not the email is registered, so nobody can learn who has an
 * account.
 */
@Component({
  selector: 'app-forgot-password-page',
  imports: [ReactiveFormsModule, RouterLink],
  template: `
    <div class="container page">
      <div class="card">
        <h1>שכחתי סיסמה</h1>
        @if (sent()) {
          <p class="done" role="status">
            אם הכתובת רשומה אצלנו, שלחנו אליה קישור לבחירת סיסמה חדשה. הקישור תקף לזמן מוגבל.
          </p>
          <a class="link" [routerLink]="links.login">חזרה להתחברות</a>
        } @else {
          <p class="hint">נשלח קישור לבחירת סיסמה חדשה לכתובת המייל של החשבון.</p>
          <form class="form" [formGroup]="form" (ngSubmit)="submit()" novalidate>
            <div class="field">
              <label for="forgot-email">מייל</label>
              <input
                id="forgot-email"
                formControlName="email"
                type="email"
                autocomplete="email"
                dir="ltr"
                maxlength="256"
                aria-required="true"
                [attr.aria-invalid]="error() ? 'true' : null"
                [attr.aria-describedby]="error() ? 'forgot-email-error' : null"
              />
              @if (error(); as e) {
                <p class="error" id="forgot-email-error">{{ e }}</p>
              }
            </div>
            @if (formError(); as e) {
              <p class="form-error" role="alert">{{ e }}</p>
            }
            <button type="submit" class="btn btn-primary go" [disabled]="sending()">
              {{ sending() ? 'שולח…' : 'שליחת קישור' }}
            </button>
            <a class="link" [routerLink]="links.login">חזרה להתחברות</a>
          </form>
        }
      </div>
    </div>
  `,
  styleUrls: ['../../account-forms.scss', '../account-page-layout.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ForgotPasswordPage {
  private readonly api = inject(AccountApiService);

  protected readonly links = SITE_LINKS;
  protected readonly submitted = signal(false);
  protected readonly sending = signal(false);
  protected readonly sent = signal(false);
  protected readonly formError = signal<string | null>(null);
  protected readonly form = inject(FormBuilder).nonNullable.group({
    email: ['', [notBlank, emailLike]],
  });

  /** הודעת השגיאה של שדה המייל. */
  protected error(): string | null {
    return fieldError(this.form.controls.email, this.submitted(), {
      required: 'יש להזין כתובת מייל.',
      email: 'כתובת המייל אינה תקינה.',
    });
  }

  /** שולח את הבקשה ומציג תמיד את אותה תשובה. */
  protected submit(): void {
    if (this.sending()) return;
    this.submitted.set(true);
    if (this.form.invalid) return;
    this.sending.set(true);
    this.formError.set(null);
    this.api.forgotPassword(this.form.controls.email.value.trim()).subscribe({
      next: () => {
        this.sending.set(false);
        this.sent.set(true);
      },
      error: (error: unknown) => {
        this.sending.set(false);
        this.formError.set(
          (error as { title?: string }).title ?? 'לא הצלחנו לשלוח. נסו שוב בעוד רגע.',
        );
      },
    });
  }
}
