import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { ApiError } from '../../../../../core/api-error';
import { ToastService } from '../../../../../core/toast/toast.service';
import { AdminPayment } from '../../../../../models/admin-order.model';
import { ShekelPipe } from '../../../../../shared/pipes/shekel.pipe';
import { ATTENTION_REASON_LABELS, formatDateTime, PAYMENT_STATUS_LABELS } from '../../../orders/order-labels';
import { PAYMENT_TABS, PaymentsListState } from '../../payments-list.state';

/** The longest note when closing an alert (the server's limit). */
export const MAX_RESOLVE_NOTE = 500;

/**
 * Payments to check, /admin/payments (T-45 client, F34, D34, D59): every Nedarim Plus transaction with an alert —
 * paid after cancelling, paid twice, out of stock, no matching order and so on — with a link to its order. The admin
 * closes an alert with a short note on what she did (a refund itself is made in Nedarim Plus); this changes neither
 * the order nor the money.
 */
@Component({
  selector: 'app-payments-page',
  imports: [RouterLink, ShekelPipe],
  templateUrl: './payments-page.html',
  styleUrl: './payments-page.scss',
  providers: [PaymentsListState],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PaymentsPage {
  protected readonly list = inject(PaymentsListState);
  private readonly toast = inject(ToastService);
  protected readonly tabs = PAYMENT_TABS;
  protected readonly reasonLabels = ATTENTION_REASON_LABELS;
  protected readonly statusLabels = PAYMENT_STATUS_LABELS;
  protected readonly formatDateTime = formatDateTime;
  protected readonly maxNote = MAX_RESOLVE_NOTE;

  /** The transaction whose "סימון כמטופל" form is open. */
  protected readonly resolving = signal<number | null>(null);
  protected readonly note = signal('');
  protected readonly saving = signal(false);
  protected readonly error = signal<string | null>(null);

  /** פותח את טופס הסגירה של עסקה (אחד בכל פעם). */
  protected openResolve(payment: AdminPayment): void {
    this.resolving.set(payment.id);
    this.note.set('');
    this.error.set(null);
  }

  /** סוגר את ההתראה עם ההערה; בהתנגשות מציג את השורה העדכנית עם הודעה. */
  protected resolve(payment: AdminPayment): void {
    if (this.saving()) return;
    this.saving.set(true);
    this.error.set(null);
    this.list.resolve(payment, this.note().trim() || null).subscribe({
      next: () => {
        this.saving.set(false);
        this.resolving.set(null);
        this.toast.show('ההתראה סומנה כמטופלת.');
      },
      error: (error: unknown) => {
        this.saving.set(false);
        if (error instanceof ApiError && error.status === 409) {
          this.resolving.set(null);
          this.toast.show('העסקה עודכנה בינתיים. מוצגים הנתונים העדכניים.');
          return;
        }
        this.error.set(error instanceof ApiError ? error.title : 'השמירה נכשלה. נסו שוב.');
      },
    });
  }
}
