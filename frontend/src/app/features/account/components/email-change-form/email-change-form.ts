import { ChangeDetectionStrategy, Component, inject, input, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { AccountApiService } from '../../../../services/account-api.service';
import { fieldError, serverErrorsOf } from '../../../../shared/form-errors';
import { emailLike, notBlank } from '../../../../shared/validators';

/**
 * Changing the email in the account area (D44): a confirmation link is sent to the new address, and the change
 * happens only when it is opened. The server refuses an address another account uses (409), an admin account (403,
 * changed through admin users) and more than 3 requests an hour (429), each with its own message.
 */
@Component({
  selector: 'app-email-change-form',
  imports: [ReactiveFormsModule],
  template: `
    <p class="hint">הכתובת הנוכחית: <strong dir="ltr">{{ currentEmail() }}</strong></p>
    @if (sentTo(); as to) {
      <p class="done" role="status">
        שלחנו קישור אישור אל <span dir="ltr">{{ to }}</span>. הכתובת תתעדכן אחרי שתלחצו עליו (תוך שעתיים).
      </p>
    } @else {
      <form class="form" [formGroup]="form" (ngSubmit)="submit()" novalidate>
        <div class="field">
          <label for="acc-new-email">כתובת מייל חדשה</label>
          <input
            id="acc-new-email"
            formControlName="newEmail"
            type="email"
            autocomplete="email"
            dir="ltr"
            maxlength="256"
            aria-required="true"
            [attr.aria-invalid]="error() ? 'true' : null"
            [attr.aria-describedby]="error() ? 'acc-new-email-error' : null"
          />
          @if (error(); as e) {
            <p class="error" id="acc-new-email-error">{{ e }}</p>
          }
        </div>
        @if (formError(); as e) {
          <p class="form-error" role="alert">{{ e }}</p>
        }
        <button type="submit" class="btn btn-outline" [disabled]="sending()">
          {{ sending() ? 'שולח…' : 'שליחת קישור אישור' }}
        </button>
      </form>
    }
  `,
  styleUrls: ['../../account-forms.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class EmailChangeForm {
  private readonly api = inject(AccountApiService);

  readonly currentEmail = input.required<string>();

  protected readonly submitted = signal(false);
  protected readonly sending = signal(false);
  protected readonly sentTo = signal<string | null>(null);
  protected readonly formError = signal<string | null>(null);
  protected readonly serverError = signal<string | undefined>(undefined);
  protected readonly form = inject(FormBuilder).nonNullable.group({
    newEmail: ['', [notBlank, emailLike, Validators.maxLength(256)]],
  });

  /** הודעת השרת על השדה נמחקת כשהלקוח מתקן אותו, כדי שאפשר יהיה לשלוח שוב. */
  constructor() {
    this.form.controls.newEmail.valueChanges
      .pipe(takeUntilDestroyed())
      .subscribe(() => this.serverError.set(undefined));
  }

  /** האם הוקלדה הכתובת הנוכחית של החשבון. */
  private isCurrent(): boolean {
    return this.form.controls.newEmail.value.trim().toLowerCase() === this.currentEmail().toLowerCase();
  }

  /** הודעת השגיאה של שדה המייל החדש; אותה כתובת כמו הנוכחית לא נשלחת. */
  protected error(): string | null {
    const control = this.form.controls.newEmail;
    if ((control.touched || this.submitted()) && this.isCurrent()) return 'זו כבר הכתובת של החשבון.';
    return fieldError(control, this.submitted(), {
      required: 'יש להזין כתובת מייל.',
      email: 'כתובת המייל אינה תקינה.',
      maxlength: 'כתובת המייל ארוכה מדי.',
    }, this.serverError());
  }

  /** שולח בקשה להחלפה, ומציג לאן נשלח קישור האישור. */
  protected submit(): void {
    if (this.sending()) return;
    this.submitted.set(true);
    if (this.form.invalid || this.isCurrent()) return;
    const newEmail = this.form.controls.newEmail.value.trim();
    this.sending.set(true);
    this.formError.set(null);
    this.serverError.set(undefined);
    this.api.requestEmailChange(newEmail).subscribe({
      next: () => {
        this.sending.set(false);
        this.sentTo.set(newEmail);
      },
      error: (error: unknown) => {
        this.sending.set(false);
        const { byField, message } = serverErrorsOf(error, ['newEmail'], 'לא הצלחנו לשלוח. נסו שוב.');
        this.serverError.set(byField['newEmail']);
        this.formError.set(message);
      },
    });
  }
}
