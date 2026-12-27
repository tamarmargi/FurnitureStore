import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  inject,
  output,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ApiError } from '../../../../core/api-error';
import { AccountApiService } from '../../../../services/account-api.service';
import { ConfirmService } from '../../../../shared/confirm/confirm.service';
import { fieldError, serverErrorsOf } from '../../../../shared/form-errors';

/**
 * Deleting the account in the account area (D81): the current password, then a confirmation window. The server
 * refuses a wrong password (400), an order in progress (409), an admin account (403) and a locked account (429),
 * each with its own message. Orders stay in the store without the account; the saved address and the cart go.
 */
@Component({
  selector: 'app-delete-account-form',
  imports: [ReactiveFormsModule],
  template: `
    <p class="hint">
      המחיקה סופית: הפרטים, הכתובת השמורה והסל יימחקו, ולא תהיה אפשרות להתחבר לחשבון. הזמנות קודמות נשמרות אצלנו
      לצורך הובלה, אחריות וחשבונאות.
    </p>
    <form class="form" [formGroup]="form" (ngSubmit)="submit()" novalidate>
      <div class="field">
        <label for="acc-delete-password">הסיסמה שלך</label>
        <input
          id="acc-delete-password"
          formControlName="password"
          [type]="showPassword() ? 'text' : 'password'"
          autocomplete="current-password"
          autocapitalize="off"
          autocorrect="off"
          spellcheck="false"
          dir="ltr"
          maxlength="100"
          aria-required="true"
          [attr.aria-invalid]="error() ? 'true' : null"
          [attr.aria-describedby]="error() ? 'acc-delete-password-error' : null"
        />
        @if (error(); as e) {
          <p class="error" id="acc-delete-password-error">{{ e }}</p>
        }
      </div>
      <label class="check">
        <input
          id="acc-delete-show-password"
          type="checkbox"
          [checked]="showPassword()"
          (change)="showPassword.set($any($event.target).checked)"
        />
        הצגת הסיסמה
      </label>
      @if (formError(); as e) {
        <p class="form-error" role="alert">{{ e }}</p>
      }
      <button type="submit" class="btn btn-outline danger" [disabled]="deleting()">
        {{ deleting() ? 'מוחק…' : 'מחיקת החשבון' }}
      </button>
    </form>
  `,
  styleUrls: ['../../account-forms.scss'],
  styles: `
    .danger {
      justify-self: start;
      border-color: var(--danger);
      color: var(--danger);
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DeleteAccountForm {
  private readonly api = inject(AccountApiService);
  private readonly confirm = inject(ConfirmService);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  /** The account was deleted, and the server already signed out. */
  readonly deleted = output<void>();

  protected readonly submitted = signal(false);
  protected readonly deleting = signal(false);
  /** The confirmation window is open: blocks a second submit without showing "מוחק…" yet. */
  private asking = false;
  protected readonly showPassword = signal(false);
  protected readonly formError = signal<string | null>(null);
  protected readonly serverError = signal<string | undefined>(undefined);
  protected readonly form = inject(FormBuilder).nonNullable.group({
    password: ['', [Validators.required, Validators.maxLength(100)]],
  });

  /** הודעת השרת על הסיסמה נמחקת כשהלקוחה מקלידה סיסמה אחרת. */
  constructor() {
    this.form.controls.password.valueChanges
      .pipe(takeUntilDestroyed())
      .subscribe(() => this.serverError.set(undefined));
  }

  /** הודעת השגיאה של שדה הסיסמה. */
  protected error(): string | null {
    return fieldError(this.form.controls.password, this.submitted(), {
      required: 'יש להזין סיסמה.',
      maxlength: 'הסיסמה ארוכה מדי.',
    }, this.serverError());
  }

  /** שואל אם למחוק, ואז מוחק עם הסיסמה. סיסמה שגויה מוצגת על השדה, ושאר הסירובים מתחת לטופס. */
  protected async submit(): Promise<void> {
    if (this.deleting() || this.asking) return;
    this.submitted.set(true);
    if (this.form.invalid) return;
    this.formError.set(null);
    this.asking = true;
    const sure = await this.confirm.ask(
      'למחוק את החשבון? המחיקה סופית ואי אפשר לבטל אותה.',
      { confirmLabel: 'מחיקת החשבון', danger: true },
    );
    this.asking = false;
    if (!sure) return;

    this.deleting.set(true);
    this.showPassword.set(false);
    this.host.nativeElement
      .querySelectorAll<HTMLInputElement>('#acc-delete-password')
      .forEach((input) => (input.type = 'password'));
    this.api.deleteAccount(this.form.controls.password.value).subscribe({
      next: () => this.deleted.emit(),
      error: (error: unknown) => {
        this.deleting.set(false);
        const { byField, message } = serverErrorsOf(error, ['password'], 'לא הצלחנו למחוק את החשבון. נסו שוב.');
        if (byField['password']) {
          this.serverError.set(byField['password']);
        } else if (error instanceof ApiError && error.status === 400) {
          // A wrong password: the server's message goes on the field.
          this.serverError.set(message);
        } else {
          this.formError.set(message);
        }
      },
    });
  }
}
