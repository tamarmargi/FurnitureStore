import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  ElementRef,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { AccountProfile } from '../../../../models/order.model';
import { AccountApiService } from '../../../../services/account-api.service';
import { fieldError, FieldMessages, serverErrorsOf } from '../../../../shared/form-errors';
import { israeliPhone, notBlank } from '../../../../shared/validators';

const MESSAGES: Record<'fullName' | 'phone', FieldMessages> = {
  fullName: { required: 'יש להזין שם מלא.', maxlength: 'השם ארוך מדי.' },
  phone: { phone: 'מספר הטלפון אינו תקין.' },
};

/** "הפרטים שלי" in the account area (F21, D44): full name and an optional mobile phone. */
@Component({
  selector: 'app-details-form',
  imports: [ReactiveFormsModule],
  template: `
    <form class="form" [formGroup]="form" (ngSubmit)="submit()" novalidate>
      <div class="field">
        <label for="acc-name">שם מלא</label>
        <input
          id="acc-name"
          formControlName="fullName"
          autocomplete="name"
          maxlength="200"
          aria-required="true"
          [attr.aria-invalid]="errorOf('fullName') ? 'true' : null"
          [attr.aria-describedby]="errorOf('fullName') ? 'acc-name-error' : null"
        />
        @if (errorOf('fullName'); as e) {
          <p class="error" id="acc-name-error">{{ e }}</p>
        }
      </div>
      <div class="field">
        <label for="acc-phone">טלפון נייד <span class="hint">(לא חובה)</span></label>
        <input
          id="acc-phone"
          formControlName="phone"
          type="tel"
          inputmode="tel"
          autocomplete="tel"
          dir="ltr"
          maxlength="20"
          [attr.aria-invalid]="errorOf('phone') ? 'true' : null"
          [attr.aria-describedby]="errorOf('phone') ? 'acc-phone-error' : null"
        />
        @if (errorOf('phone'); as e) {
          <p class="error" id="acc-phone-error">{{ e }}</p>
        }
      </div>
      <p class="status" role="status">
        @if (saved()) {
          <span class="done">הפרטים נשמרו.</span>
        }
      </p>
      @if (formError(); as e) {
        <p class="form-error" role="alert">{{ e }}</p>
      }
      <button type="submit" class="btn btn-primary" [disabled]="sending()">
        {{ sending() ? 'שומר…' : 'שמירת הפרטים' }}
      </button>
    </form>
  `,
  styleUrls: ['../../account-forms.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DetailsForm {
  private readonly api = inject(AccountApiService);

  readonly profile = input.required<AccountProfile>();
  readonly changed = output<AccountProfile>();

  protected readonly submitted = signal(false);
  protected readonly sending = signal(false);
  protected readonly saved = signal(false);
  protected readonly formError = signal<string | null>(null);
  protected readonly serverErrors = signal<Record<string, string>>({});
  protected readonly form = inject(FormBuilder).nonNullable.group({
    fullName: ['', [notBlank, Validators.maxLength(200)]],
    phone: ['', [israeliPhone]],
  });
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  /** Only this form's part of the profile: saving the address does not reset what is typed here. */
  private readonly savedDetails = computed(
    () => ({ fullName: this.profile().fullName, phone: this.profile().phone ?? '' }),
    { equal: (a, b) => a.fullName === b.fullName && a.phone === b.phone },
  );

  /** ממלא את הטופס מהפרטים השמורים, רק כשהשם או הטלפון עצמם השתנו (לא כששמרו את הכתובת). */
  constructor() {
    effect(() => this.form.reset(this.savedDetails()));
  }

  /** הודעת השגיאה של שדה. */
  protected errorOf(field: 'fullName' | 'phone'): string | null {
    return fieldError(this.form.controls[field], this.submitted(), MESSAGES[field], this.serverErrors()[field]);
  }

  /** שומר את השם והטלפון. */
  protected submit(): void {
    if (this.sending()) return;
    this.submitted.set(true);
    this.saved.set(false);
    if (this.form.invalid) {
      queueMicrotask(() => this.host.nativeElement.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus());
      return;
    }
    const v = this.form.getRawValue();
    this.sending.set(true);
    this.formError.set(null);
    this.serverErrors.set({});
    this.api.updateProfile({ fullName: v.fullName.trim(), phone: v.phone.trim() || null }).subscribe({
      next: (profile) => {
        this.sending.set(false);
        this.saved.set(true);
        this.changed.emit(profile);
      },
      error: (error: unknown) => {
        this.sending.set(false);
        const { byField, message } = serverErrorsOf(error, ['fullName', 'phone'], 'לא הצלחנו לשמור. נסו שוב.');
        this.serverErrors.set(byField);
        this.formError.set(message);
      },
    });
  }
}
