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
import { AccountProfile, SavedAddress } from '../../../../models/order.model';
import { AccountApiService } from '../../../../services/account-api.service';
import { fieldError, FieldMessages, serverErrorsOf } from '../../../../shared/form-errors';
import { notBlank } from '../../../../shared/validators';

type Field = 'city' | 'street' | 'floor' | 'notes';

/** The server's texts (SaveAddressRequestValidator). */
const MESSAGES: Record<Field, FieldMessages> = {
  city: { required: 'יש להזין עיר.', maxlength: 'שם העיר ארוך מדי.' },
  street: { required: 'יש להזין רחוב ומספר בית.', maxlength: 'הכתובת ארוכה מדי.' },
  floor: { maxlength: 'הקומה ארוכה מדי.' },
  notes: { maxlength: 'ההערות ארוכות מדי (עד 500 תווים).' },
};

/**
 * "כתובת להובלה" in the account area (F21, D44): one saved address that fills the checkout form. It can be saved or
 * removed; the checkout itself never saves an address (D27).
 */
@Component({
  selector: 'app-address-form',
  imports: [ReactiveFormsModule],
  templateUrl: './address-form.html',
  styleUrls: ['../../account-forms.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AddressForm {
  private readonly api = inject(AccountApiService);

  readonly profile = input.required<AccountProfile>();
  readonly changed = output<AccountProfile>();

  protected readonly submitted = signal(false);
  protected readonly sending = signal(false);
  protected readonly status = signal<string | null>(null);
  protected readonly formError = signal<string | null>(null);
  protected readonly serverErrors = signal<Record<string, string>>({});
  protected readonly form = inject(FormBuilder).nonNullable.group({
    city: ['', [notBlank, Validators.maxLength(100)]],
    street: ['', [notBlank, Validators.maxLength(200)]],
    floor: ['', [Validators.maxLength(20)]],
    hasElevator: [false],
    notes: ['', [Validators.maxLength(500)]],
  });

  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  /** Only the saved address: saving the name does not reset an address being typed. */
  private readonly savedAddress = computed(() => this.profile().address, { equal: sameAddress });

  /** ממלא את הטופס מהכתובת השמורה (או מנקה כשאין), רק כשהכתובת עצמה השתנתה. */
  constructor() {
    effect(() => {
      const a = this.savedAddress();
      this.form.reset({
        city: a?.city ?? '',
        street: a?.street ?? '',
        floor: a?.floor ?? '',
        hasElevator: a?.hasElevator ?? false,
        notes: a?.notes ?? '',
      });
      this.submitted.set(false);
    });
  }

  /** הודעת השגיאה של שדה. */
  protected errorOf(field: Field): string | null {
    return fieldError(this.form.controls[field], this.submitted(), MESSAGES[field], this.serverErrors()[field]);
  }

  /** שומר את הכתובת. */
  protected submit(): void {
    if (this.sending()) return;
    this.submitted.set(true);
    this.status.set(null);
    if (this.form.invalid) {
      queueMicrotask(() => this.host.nativeElement.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus());
      return;
    }
    const v = this.form.getRawValue();
    this.run(
      this.api.saveAddress({
        city: v.city.trim(),
        street: v.street.trim(),
        floor: v.floor.trim() || null,
        hasElevator: v.hasElevator,
        notes: v.notes.trim() || null,
      }),
      'הכתובת נשמרה.',
    );
  }

  /** מוחק את הכתובת השמורה. */
  protected remove(): void {
    if (this.sending()) return;
    this.run(this.api.deleteAddress(), 'הכתובת נמחקה.');
  }

  /** שולח שמירה או מחיקה, ומציג הודעה בהצלחה או את הודעות השרת בכישלון. */
  private run(request: ReturnType<AccountApiService['saveAddress']>, doneMessage: string): void {
    this.sending.set(true);
    this.formError.set(null);
    this.serverErrors.set({});
    request.subscribe({
      next: (profile) => {
        this.sending.set(false);
        this.changed.emit(profile);
        this.status.set(doneMessage);
      },
      error: (error: unknown) => {
        this.sending.set(false);
        const { byField, message } = serverErrorsOf(error, ['city', 'street', 'floor', 'notes'], 'לא הצלחנו לשמור. נסו שוב.');
        this.serverErrors.set(byField);
        this.formError.set(message);
      },
    });
  }
}

/** האם שתי כתובות שמורות זהות (או ששתיהן חסרות). */
function sameAddress(a: SavedAddress | null, b: SavedAddress | null): boolean {
  if (!a || !b) return a === b;
  return (
    a.city === b.city &&
    a.street === b.street &&
    a.floor === b.floor &&
    a.hasElevator === b.hasElevator &&
    a.notes === b.notes
  );
}
