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
import { ActivatedRoute, Router } from '@angular/router';
import { catchError, map, of, switchMap } from 'rxjs';
import { ApiError } from '../../../../../core/api-error';
import { telLink } from '../../../../../core/layout/site-links';
import { ToastService } from '../../../../../core/toast/toast.service';
import { AdminLead, LeadStatus } from '../../../../../models/admin-lead.model';
import { AdminLeadsApiService } from '../../../../../services/admin-leads-api.service';
import { Icon } from '../../../../../shared/components/icon/icon';
import { HasUnsavedChanges } from '../../../../../shared/unsaved-changes.guard';
import { conflictCurrent, DraftForm, errorMessage } from '../../../admin-forms';
import { formatDateTime } from '../../../orders/order-labels';
import { changedByText, formatPhone, LEAD_STATUS_LABELS, LEAD_STATUSES, LEAD_TYPE_LABELS } from '../../lead-labels';
import { LeadsListState } from '../../leads-list.state';
import { ConfirmService } from '../../../../../shared/confirm/confirm.service';

/** The longest internal note the server keeps. */
export const MAX_NOTE_LENGTH = 2000;

/** What she can change on a lead. */
export interface LeadDraft {
  status: LeadStatus;
  isSpam: boolean;
  note: string;
}

/** הטופס מתוך הפנייה כפי שהשרת החזיר. */
export function toLeadDraft(lead: AdminLead): LeadDraft {
  return { status: lead.status, isSpam: lead.isSpam, note: lead.internalNote ?? '' };
}

/**
 * A lead in a side panel over the list (T-24 admin client, F31, D66): who wrote (phone to call, email to write), what
 * about (the product with a link to it and what was picked, the city and the size wanted for a quote), the message,
 * when the contact consent was given, and the status history; she sets the status (new, in progress, closed), marks
 * or clears suspected spam and keeps an internal note, all saved together. Deleting asks first and cannot be undone.
 * A 409 keeps her changes and offers loading the current lead; leaving with unsaved changes asks first.
 */
@Component({
  selector: 'app-lead-panel',
  imports: [Icon],
  templateUrl: './lead-panel.html',
  styleUrls: ['../../../coupons/components/coupon-panel/coupon-panel.scss', './lead-panel.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class LeadPanel implements HasUnsavedChanges {
  private readonly api = inject(AdminLeadsApiService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly toast = inject(ToastService);
  private readonly list = inject(LeadsListState, { optional: true });
  private readonly document = inject(DOCUMENT);
  private readonly confirmer = inject(ConfirmService);
  private readonly dialog = viewChild<ElementRef<HTMLDialogElement>>('dialog');
  private readonly opener = this.document.activeElement as HTMLElement | null;
  protected readonly statuses = LEAD_STATUSES;
  protected readonly statusLabels = LEAD_STATUS_LABELS;
  protected readonly typeLabels = LEAD_TYPE_LABELS;
  protected readonly maxNote = MAX_NOTE_LENGTH;
  protected readonly formatDateTime = formatDateTime;
  protected readonly formatPhone = formatPhone;
  protected readonly telLink = telLink;
  protected readonly changedByText = changedByText;

  protected readonly status = signal<'loading' | 'ready' | 'notFound' | 'error'>('loading');
  protected readonly saved = signal<AdminLead | null>(null);
  protected readonly form = new DraftForm<LeadDraft>({ status: 'New', isSpam: false, note: '' });
  protected readonly saving = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly conflict = signal<AdminLead | null>(null);
  private closing = false;

  /** The product-page choices as label/value pairs. */
  protected readonly options = computed(() => Object.entries(this.saved()?.options ?? {}));

  /** טוען את הפנייה לפי הכתובת, פותח את החלון ומחזיר את הפוקוס בסגירה. */
  constructor() {
    this.route.paramMap
      .pipe(
        map((params) => Number(params.get('id'))),
        switchMap((id) => {
          this.error.set(null);
          this.conflict.set(null);
          if (id === this.saved()?.id) return of(null);
          this.status.set('loading');
          return this.api.get(id).pipe(
            map((lead) => ({ lead, failed: null as number | null })),
            catchError((e: unknown) => of({ lead: null, failed: e instanceof ApiError ? e.status : 0 })),
          );
        }),
        takeUntilDestroyed(),
      )
      .subscribe((result) => {
        if (!result) return;
        if (result.lead) {
          this.adopt(result.lead);
          this.status.set('ready');
        } else this.status.set(result.failed === 404 ? 'notFound' : 'error');
      });

    afterNextRender(() => this.show());
    inject(DestroyRef).onDestroy(() => {
      if (this.opener?.isConnected) this.opener.focus();
    });
  }

  /** האם אפשר לצאת (Guard היציאה). */
  canLeave(): Promise<boolean> {
    return this.form.canLeave();
  }

  /** שומר סטטוס, ספאם והערה יחד; בהתנגשות השינויים נשארים במסך. */
  protected save(): void {
    const saved = this.saved();
    if (!saved) return;
    const d = this.form.draft();
    this.saving.set(true);
    this.error.set(null);
    this.api
      .update(saved.id, { status: d.status, isSpam: d.isSpam, internalNote: d.note.trim() || null, rowVersion: saved.rowVersion })
      .subscribe({
        next: (lead) => {
          this.saving.set(false);
          this.adopt(lead);
          this.list?.reload();
          this.toast.show('הפנייה נשמרה.');
        },
        error: (e: unknown) => {
          this.saving.set(false);
          const current = conflictCurrent<AdminLead>(e);
          if (current) this.conflict.set(current);
          else if (e instanceof ApiError && e.status === 404) this.gone();
          else this.error.set(errorMessage(e, 'השמירה נכשלה.'));
        },
      });
  }

  /** טוען את הגרסה העדכנית אחרי התנגשות (השינויים שלא נשמרו נמחקים). */
  protected loadCurrent(): void {
    const current = this.conflict();
    if (current) this.adopt(current);
  }

  /**
   * מוחק את הפנייה אחרי אישור וחוזר לרשימה. בהתנגשות: עם שינויים שלא נשמרו — הם נשארים ומוצעת טעינת הגרסה העדכנית;
   * בלי — הגרסה העדכנית מוצגת, והיא מחליטה שוב.
   */
  protected async remove(): Promise<void> {
    const saved = this.saved();
    if (!saved) return;
    const sure = await this.confirmer.ask(`למחוק את הפנייה של ${saved.name}? הפרטים יימחקו לגמרי ואי אפשר לבטל.`,
      { confirmLabel: 'מחיקה', danger: true });
    if (!sure) return;
    this.saving.set(true);
    this.error.set(null);
    this.api.delete(saved.id, saved.rowVersion).subscribe({
      next: () => {
        this.saving.set(false);
        this.list?.reload();
        this.toast.show('הפנייה נמחקה.');
        this.form.reset(this.form.draft());
        this.close();
      },
      error: (e: unknown) => {
        this.saving.set(false);
        const current = conflictCurrent<AdminLead>(e);
        if (current) {
          if (this.form.dirty()) this.conflict.set(current);
          else {
            this.adopt(current);
            this.error.set('הפנייה השתנתה בינתיים במקום אחר. מוצגת הגרסה העדכנית; בדקו לפני שמוחקים.');
          }
          return;
        }
        if (e instanceof ApiError && e.status === 404) this.gone();
        else this.error.set(errorMessage(e, 'המחיקה נכשלה.'));
      },
    });
  }

  /** הפנייה כבר נמחקה (בלשונית אחרת): אין מה לשמור, הרשימה נטענת שוב והחלון נסגר. */
  private gone(): void {
    this.list?.reload();
    this.toast.show('הפנייה כבר נמחקה.');
    this.form.reset(this.form.draft());
    this.close();
  }

  /** סוגר וחוזר לרשימה (ה-Guard שואל על שינויים שלא נשמרו); בזמן שמירה לא נסגר, ואם נשארים — החלון נשאר פתוח. */
  protected close(): void {
    if (this.closing || this.saving()) return;
    this.closing = true;
    void this.router.navigate(['..'], { relativeTo: this.route, queryParamsHandling: 'preserve' }).then((moved) => {
      if (moved) return;
      this.closing = false;
      this.show();
    });
  }

  /** הדפדפן סגר את החלון בעצמו: בזמן שמירה פותחים אותו שוב, אחרת חוזרים לרשימה דרך הכתובת. */
  protected onClosed(): void {
    if (this.saving()) this.show();
    else if (!this.closing) this.close();
  }

  /** Escape סוגר דרך הכתובת (ושואל אם יש שינויים). */
  protected onCancel(event: Event): void {
    event.preventDefault();
    if (!this.saving()) this.close();
  }

  /** פותח את החלון (גם מחדש, אחרי שהדפדפן סגר אותו והיציאה בוטלה). */
  private show(): void {
    const dialog = this.dialog()?.nativeElement;
    if (dialog && !dialog.open) dialog.showModal();
  }

  /** מכניס פנייה מהשרת לטופס. */
  private adopt(lead: AdminLead): void {
    this.saved.set(lead);
    this.form.reset(toLeadDraft(lead));
    this.conflict.set(null);
  }
}
