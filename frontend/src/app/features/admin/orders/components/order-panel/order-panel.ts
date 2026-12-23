import { DOCUMENT } from '@angular/common';
import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  computed,
  DestroyRef,
  ElementRef,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { catchError, map, Observable, of, switchMap } from 'rxjs';
import { ApiError } from '../../../../../core/api-error';
import { ToastService } from '../../../../../core/toast/toast.service';
import {
  AdminOrderDetails,
  OrderHistoryEntry,
  OrderStatusName,
} from '../../../../../models/admin-order.model';
import { AdminOrdersApiService } from '../../../../../services/admin-orders-api.service';
import { formFieldOf } from '../../../../../shared/validators';
import { ShekelPipe } from '../../../../../shared/pipes/shekel.pipe';
import { Icon } from '../../../../../shared/components/icon/icon';
import {
  ATTENTION_REASON_LABELS,
  formatDate,
  formatDateTime,
  ORDER_STATUS_LABELS,
  PAYMENT_STATUS_LABELS,
  STATUS_ACTION_LABELS,
} from '../../order-labels';
import { OrdersListState } from '../../orders-list.state';
import { OrderAction, OrderActionForm, OrderActionValues } from '../order-action-form/order-action-form';
import { ConfirmService } from '../../../../../shared/confirm/confirm.service';

/** The longest internal note (the server's limit). */
export const MAX_INTERNAL_NOTES = 4000;

type PanelStatus = 'loading' | 'ready' | 'notFound' | 'error';

/**
 * One order in a side panel over the list, /admin/orders/{id} (T-44 client, D31, D59): status and the next steps
 * the server allows, the customer and delivery address, items and totals, delivery date, refund, internal notes,
 * the Nedarim Plus transactions and the status history. Every change sends the rowVersion it was shown; when someone
 * else changed the order first (409) the panel shows the current order with a message, so nothing is overwritten.
 * The panel is a modal dialog (focus stays inside, Escape closes) and on a phone it fills the screen.
 */
@Component({
  selector: 'app-order-panel',
  imports: [RouterLink, ShekelPipe, Icon, OrderActionForm],
  templateUrl: './order-panel.html',
  styleUrl: './order-panel.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class OrderPanel {
  private readonly api = inject(AdminOrdersApiService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly toast = inject(ToastService);
  private readonly list = inject(OrdersListState, { optional: true });
  private readonly dialog = viewChild<ElementRef<HTMLDialogElement>>('dialog');

  protected readonly statusLabels = ORDER_STATUS_LABELS;
  protected readonly actionLabels = STATUS_ACTION_LABELS;
  protected readonly reasonLabels = ATTENTION_REASON_LABELS;
  protected readonly paymentStatusLabels = PAYMENT_STATUS_LABELS;
  protected readonly formatDate = formatDate;
  protected readonly formatDateTime = formatDateTime;
  protected readonly maxNotes = MAX_INTERNAL_NOTES;

  protected readonly status = signal<PanelStatus>('loading');
  protected readonly order = signal<AdminOrderDetails | null>(null);
  protected readonly history = signal<OrderHistoryEntry[] | null>(null);
  protected readonly windows = signal<string[] | null>(null);
  /** The time windows could not be loaded (the scheduling form says so instead of waiting). */
  protected readonly windowsFailed = signal(false);
  private readonly document = inject(DOCUMENT);
  private readonly confirmer = inject(ConfirmService);
  /** The element that had the focus when the panel opened (the order link), to give the focus back on closing. */
  private readonly opener = this.document.activeElement as HTMLElement | null;
  private closing = false;
  protected readonly action = signal<OrderAction | null>(null);
  protected readonly saving = signal(false);
  protected readonly message = signal<string | null>(null);
  protected readonly fieldErrors = signal<Record<string, string>>({});
  protected readonly notes = signal('');

  protected readonly isClosed = computed(() => {
    const s = this.order()?.status;
    return s === 'Cancelled' || s === 'Returned';
  });
  protected readonly notesChanged = computed(() => this.notes() !== (this.order()?.internalNotes ?? ''));

  /** טוען את ההזמנה בכל פעם שהמזהה בכתובת משתנה, ופותח את החלון. */
  constructor() {
    this.route.paramMap
      .pipe(
        map((params) => Number(params.get('id'))),
        switchMap((id) => {
          // Another order: nothing of the previous one stays on screen (or under its buttons) while this one loads.
          this.status.set('loading');
          this.order.set(null);
          this.history.set(null);
          this.action.set(null);
          this.message.set(null);
          this.fieldErrors.set({});
          return this.api.get(id).pipe(
            map((order) => ({ order, error: null as unknown })),
            catchError((error: unknown) => of({ order: null, error })),
          );
        }),
        takeUntilDestroyed(),
      )
      .subscribe(({ order, error }) => {
        if (order) {
          this.show(order, true);
          this.status.set('ready');
          this.loadHistory(order.id);
        } else {
          this.order.set(null);
          this.status.set(error instanceof ApiError && error.status === 404 ? 'notFound' : 'error');
        }
      });

    this.api
      .deliveryWindows()
      .pipe(takeUntilDestroyed())
      .subscribe({
        next: (windows) => this.windows.set(windows),
        error: () => this.windowsFailed.set(true),
      });

    afterNextRender(() => {
      const dialog = this.dialog()?.nativeElement;
      if (dialog && !dialog.open) dialog.showModal();
    });

    // The dialog goes away with the component (not through close()), so the focus is given back by hand.
    inject(DestroyRef).onDestroy(() => {
      if (this.opener?.isConnected) this.opener.focus();
    });
  }

  /**
   * סוגר את החלון וחוזר לרשימה, עם אותו סינון. הערות פנימיות שהוקלדו ולא נשמרו — שואל קודם, כדי שלא יימחקו בטעות.
   */
  protected async close(): Promise<void> {
    if (this.closing) return;
    if (this.notesChanged()
      && !(await this.confirmer.ask('ההערות הפנימיות לא נשמרו. לסגור בלי לשמור?', { confirmLabel: 'סגירה בלי לשמור' }))) {
      // The browser may have closed the panel already (Escape): it comes back, with the notes still in it.
      const dialog = this.dialog()?.nativeElement;
      if (dialog && !dialog.open) dialog.showModal();
      return;
    }
    this.closing = true;
    void this.router.navigate(['..'], { relativeTo: this.route, queryParamsHandling: 'preserve' }).then((moved) => {
      if (!moved) this.closing = false;
    });
  }

  /** ה-dialog נסגר בדרך אחרת (הדפדפן לא אפשר לבטל את Escape): חוזרים לרשימה גם אז. */
  protected onClosed(): void {
    if (!this.closing) this.close();
  }

  /** טוען שוב את ההזמנה אחרי שגיאה. */
  protected retry(): void {
    const id = this.order()?.id ?? Number(this.route.snapshot?.paramMap.get('id'));
    this.status.set('loading');
    this.api
      .get(id)
      .pipe(catchError(() => of(null)))
      .subscribe((order) => {
        if (!order) {
          this.status.set('error');
          return;
        }
        this.show(order, true);
        this.status.set('ready');
        this.loadHistory(order.id);
      });
  }

  /** Escape (אירוע cancel של ה-dialog) סוגר דרך הכתובת, כדי שהרשימה וההיסטוריה של הדפדפן יישארו נכונות. */
  protected onCancel(event: Event): void {
    event.preventDefault();
    this.close();
  }

  /** פותח את הטופס של פעולה (מעבר סטטוס, שינוי מועד או עדכון החזר). */
  protected open(action: OrderAction): void {
    this.action.set(action);
    this.message.set(null);
    this.fieldErrors.set({});
  }

  /** מסמן מעבר סטטוס מהטופס. */
  protected onAction(values: OrderActionValues): void {
    const order = this.order();
    const action = this.action();
    if (!order || !action) return;
    if (action.kind === 'status') {
      this.send(
        this.api.updateStatus(order.id, { newStatus: action.target, rowVersion: order.rowVersion, ...values }),
        `ההזמנה עברה ל"${ORDER_STATUS_LABELS[action.target]}".`,
      );
    } else {
      const { note: _note, ...details } = values;
      this.send(
        this.api.updateDetails(order.id, { rowVersion: order.rowVersion, ...details }),
        action.kind === 'reschedule' ? 'מועד ההובלה עודכן.' : 'ההחזר עודכן.',
      );
    }
  }

  /** שומר את ההערות הפנימיות (ריק = מחיקה). */
  protected saveNotes(): void {
    const order = this.order();
    if (!order || !this.notesChanged()) return;
    this.send(
      this.api.updateDetails(order.id, { rowVersion: order.rowVersion, internalNotes: this.notes().trim() }),
      'ההערות נשמרו.',
      true,
    );
  }

  /** האם מעבר דורש טופס (תאריך, הערה או החזר) או רק אישור. */
  protected actionFor(target: OrderStatusName): OrderAction {
    return { kind: 'status', target };
  }

  /** קישור טלפון לחיוג. */
  protected telLink(phone: string): string {
    return `tel:${phone.replace(/[^\d+]/g, '')}`;
  }

  /** שולח שינוי, ומציג את התוצאה: הזמנה מעודכנת, התנגשות עם הנתונים העדכניים, או שגיאה ליד השדה. */
  private send(request: Observable<AdminOrderDetails>, done: string, isNotesSave = false): void {
    if (this.saving()) return;
    this.saving.set(true);
    this.message.set(null);
    this.fieldErrors.set({});
    request.subscribe({
      next: (order) => {
        this.saving.set(false);
        this.action.set(null);
        this.show(order, isNotesSave);
        this.loadHistory(order.id);
        this.list?.reload();
        this.toast.show(done);
      },
      error: (error: unknown) => {
        this.saving.set(false);
        this.handleError(error);
      },
    });
  }

  /** מתרגם תשובת שגיאה להודעה במסך. */
  private handleError(error: unknown): void {
    if (!(error instanceof ApiError)) {
      this.message.set('השמירה נכשלה. נסו שוב.');
      return;
    }
    const current = (error.body as { current?: AdminOrderDetails } | null)?.current;
    if (error.status === 409 && current) {
      this.show(current);
      this.action.set(null);
      this.loadHistory(current.id);
      this.list?.reload();
      this.message.set('ההזמנה עודכנה בינתיים במקום אחר. אלה הנתונים העדכניים — בדקו ונסו שוב.');
      return;
    }
    const shown = this.visibleFields();
    const byField: Record<string, string> = {};
    const elsewhere: string[] = [];
    for (const [key, messages] of Object.entries(error.errors)) {
      const field = formFieldOf(key);
      if (!messages[0]) continue;
      if (shown.has(field)) byField[field] = messages[0];
      else elsewhere.push(messages[0]);
    }
    this.fieldErrors.set(byField);
    // A message for a field that is not on screen (the row version, a hidden field) is shown as the message itself.
    this.message.set(
      elsewhere.length ? elsewhere.join(' ') : Object.keys(byField).length ? 'יש לתקן את השדות המסומנים.' : error.title,
    );
  }

  /** השדות שמוצגים עכשיו, כדי לדעת איזו הודעת שרת אפשר להציג ליד שדה. */
  private visibleFields(): Set<string> {
    const fields = new Set(['internalNotes']);
    const action = this.action();
    if (!action) return fields;
    const target = action.kind === 'status' ? action.target : null;
    const windows = this.windows();
    if ((action.kind === 'reschedule' || target === 'DeliveryScheduled') && windows?.length) {
      fields.add('deliveryDate').add('deliveryWindow');
    }
    if (action.kind === 'status') fields.add('note');
    if (action.kind === 'refund' || ((target === 'Cancelled' || target === 'Returned') && this.order()?.paidAt)) {
      fields.add('refundedAmount').add('cancellationFee');
    }
    return fields;
  }

  /**
   * מציג הזמנה (חדשה או מעודכנת). תיבת ההערות מתאפסת לערך השמור רק בהזמנה אחרת, או כשאין בה שינוי שלא נשמר —
   * כך הערה שהוקלדה לא נמחקת כששומרים משהו אחר.
   */
  private show(order: AdminOrderDetails, replaceNotes = false): void {
    const keepTyped = !replaceNotes && this.order()?.id === order.id && this.notesChanged();
    this.order.set(order);
    if (!keepTyped) this.notes.set(order.internalNotes ?? '');
  }

  /** טוען את היסטוריית הסטטוסים; כישלון רק משאיר אותה ריקה. */
  private loadHistory(id: number): void {
    this.history.set(null);
    this.api
      .history(id)
      .pipe(catchError(() => of([])))
      .subscribe((history) => {
        if (this.order()?.id === id) this.history.set(history);
      });
  }
}
