import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  input,
  output,
  signal,
  untracked,
} from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { AdminOrderDetails, OrderStatusName } from '../../../../../models/admin-order.model';
import { fieldError } from '../../../../../shared/form-errors';
import { ShekelPipe } from '../../../../../shared/pipes/shekel.pipe';
import { STATUS_ACTION_LABELS, todayInIsrael } from '../../order-labels';

/** What the form does: move to a status, move the delivery date, or record the refund of a cancelled order. */
export type OrderAction =
  | { kind: 'status'; target: OrderStatusName }
  | { kind: 'reschedule' }
  | { kind: 'refund' };

/** The values the form sends; the panel adds the order's rowVersion. */
export interface OrderActionValues {
  note: string | null;
  deliveryDate: string | null;
  deliveryWindow: string | null;
  refundedAmount: number | null;
  cancellationFee: number | null;
}

/** The longest note for a status change (the server's limit). */
export const MAX_STATUS_NOTE = 1000;

/**
 * One action on an order in the side panel (T-44 client, D31, D59), with only the fields it needs: a delivery date
 * (today or later) and a time window from the store's fixed list for "תואמה הובלה" or a new date; a note, required
 * when cancelling or returning; and for a paid order that is cancelled or returned, the refunded amount (0 allowed)
 * and an optional cancellation fee, together no more than the order total. Server errors per field are shown under
 * the field.
 */
@Component({
  selector: 'app-order-action-form',
  imports: [ReactiveFormsModule, ShekelPipe],
  templateUrl: './order-action-form.html',
  styleUrl: './order-action-form.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class OrderActionForm {
  readonly order = input.required<AdminOrderDetails>();
  readonly action = input.required<OrderAction>();
  /** The delivery windows from the store settings; null while they load, empty until the owner sets them. */
  readonly windows = input<string[] | null>(null);
  /** The windows could not be loaded: the form says so instead of an empty list. */
  readonly windowsFailed = input(false);
  readonly saving = input(false);
  /** Server messages per field (deliveryDate, note…). */
  readonly serverErrors = input<Record<string, string>>({});
  readonly submitted = output<OrderActionValues>();
  readonly cancelled = output<void>();

  protected readonly today = todayInIsrael();
  protected readonly maxNote = MAX_STATUS_NOTE;
  protected readonly tried = signal(false);

  protected readonly form = new FormGroup({
    deliveryDate: new FormControl('', { nonNullable: true }),
    deliveryWindow: new FormControl('', { nonNullable: true }),
    note: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(MAX_STATUS_NOTE)] }),
    refundedAmount: new FormControl<number | null>(null),
    cancellationFee: new FormControl<number | null>(null),
  });

  protected readonly target = computed(() => {
    const action = this.action();
    return action.kind === 'status' ? action.target : null;
  });
  protected readonly needsDelivery = computed(
    () => this.action().kind === 'reschedule' || this.target() === 'DeliveryScheduled',
  );
  protected readonly isClosing = computed(() => this.target() === 'Cancelled' || this.target() === 'Returned');
  protected readonly needsRefund = computed(
    () => this.action().kind === 'refund' || (this.isClosing() && this.order().paidAt !== null),
  );
  protected readonly showNote = computed(() => this.action().kind === 'status');
  protected readonly noWindows = computed(
    () => this.needsDelivery() && (this.windows()?.length === 0 || this.windowsFailed()),
  );

  protected readonly title = computed(() => {
    const action = this.action();
    if (action.kind === 'reschedule') return 'שינוי מועד ההובלה';
    if (action.kind === 'refund') return 'עדכון ההחזר הכספי';
    return STATUS_ACTION_LABELS[action.target];
  });

  /** ממלא את השדות לפי הפעולה וההזמנה, ומעדכן את הבדיקות של כל שדה. */
  constructor() {
    effect(() => {
      const order = this.order();
      const action = this.action();
      untracked(() => this.reset(order, action));
    });
  }

  /** הודעת השגיאה של שדה: של השרת, או של הבדיקה בדפדפן אחרי ניסיון שליחה. */
  protected error(field: keyof typeof this.form.controls): string | null {
    return fieldError(this.form.controls[field], this.tried(), MESSAGES[field], this.serverErrors()[field]);
  }

  /** שולח את הערכים אם הטופס תקין; אחרת מסמן את השדות החסרים. */
  protected submit(): void {
    this.tried.set(true);
    this.form.markAllAsTouched();
    if (this.form.invalid || this.saving() || this.noWindows()) return;
    const v = this.form.getRawValue();
    this.submitted.emit({
      note: this.showNote() ? v.note.trim() || null : null,
      deliveryDate: this.needsDelivery() ? v.deliveryDate : null,
      deliveryWindow: this.needsDelivery() ? v.deliveryWindow : null,
      refundedAmount: this.needsRefund() ? v.refundedAmount : null,
      cancellationFee: this.needsRefund() ? (v.cancellationFee ?? 0) : null,
    });
  }

  /** קובע ערכים ובדיקות מחדש: תאריך וחלון חובה בהובלה, הערה חובה בביטול, החזר חובה בהזמנה ששולמה. */
  private reset(order: AdminOrderDetails, action: OrderAction): void {
    const c = this.form.controls;
    this.tried.set(false);
    this.form.reset({
      deliveryDate: action.kind === 'reschedule' ? (order.deliveryDate ?? '') : '',
      deliveryWindow: action.kind === 'reschedule' ? (order.deliveryWindow ?? '') : '',
      note: '',
      refundedAmount: action.kind === 'refund' ? (order.refund?.refundedAmount ?? 0) : null,
      cancellationFee: action.kind === 'refund' ? (order.refund?.cancellationFee ?? 0) : null,
    });
    const delivery = this.needsDelivery();
    c.deliveryDate.setValidators(delivery ? [Validators.required, notBefore(this.today)] : []);
    c.deliveryWindow.setValidators(delivery ? [Validators.required] : []);
    c.note.setValidators(
      this.isClosing()
        ? [Validators.required, notBlankNote, Validators.maxLength(MAX_STATUS_NOTE)]
        : [Validators.maxLength(MAX_STATUS_NOTE)],
    );
    const refund = this.needsRefund();
    c.refundedAmount.setValidators(refund ? [Validators.required, Validators.min(0), Validators.max(order.total)] : []);
    c.cancellationFee.setValidators(refund ? [Validators.min(0), Validators.max(order.total)] : []);
    this.form.setValidators(refund ? withinTotal(order.total) : null);
    for (const control of Object.values(c)) control.updateValueAndValidity({ emitEvent: false });
    this.form.updateValueAndValidity({ emitEvent: false });
  }

  /** האם סכום ההחזר ודמי הביטול יחד גבוהים מסכום ההזמנה (הודעה מתחת לשדות). */
  protected overTotal(): boolean {
    return this.tried() && this.form.hasError('overTotal');
  }
}

const MESSAGES: Record<string, Record<string, string>> = {
  deliveryDate: { required: 'יש לבחור תאריך הובלה.', notBefore: 'תאריך ההובלה כבר עבר.' },
  deliveryWindow: { required: 'יש לבחור חלון שעות.' },
  note: {
    required: 'בביטול או בהחזרה יש לכתוב הערה, למשל איך בוצע ההחזר הכספי.',
    maxlength: `ההערה ארוכה מדי (עד ${MAX_STATUS_NOTE} תווים).`,
  },
  refundedAmount: {
    required: 'יש לכתוב את סכום ההחזר (0 אם לא הוחזר כסף).',
    min: 'הסכום לא יכול להיות שלילי.',
    max: 'הסכום גבוה מסכום ההזמנה.',
  },
  cancellationFee: { min: 'הסכום לא יכול להיות שלילי.', max: 'הסכום גבוה מסכום ההזמנה.' },
};

/** בודק שתאריך (yyyy-MM-dd) אינו לפני התאריך הנתון. */
function notBefore(min: string) {
  return (control: { value: string }) => (control.value && control.value < min ? { notBefore: true } : null);
}

/** הערה שכולה רווחים נחשבת ריקה. */
function notBlankNote(control: { value: string }) {
  return control.value && !control.value.trim() ? { required: true } : null;
}

/** ההחזר ודמי הביטול יחד לא גבוהים מסכום ההזמנה (כמו בשרת). */
function withinTotal(total: number) {
  return (group: { value: { refundedAmount?: number | null; cancellationFee?: number | null } }) => {
    const sum = (group.value.refundedAmount ?? 0) + (group.value.cancellationFee ?? 0);
    return sum > total ? { overTotal: true } : null;
  };
}
