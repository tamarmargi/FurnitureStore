import { DOCUMENT } from '@angular/common';
import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  computed,
  DestroyRef,
  ElementRef,
  inject,
  Injector,
  signal,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router } from '@angular/router';
import { catchError, distinctUntilChanged, map, merge, of, switchMap } from 'rxjs';
import { ApiError } from '../../../../../core/api-error';
import { ToastService } from '../../../../../core/toast/toast.service';
import { AdminCoupon, CouponType, SaveCouponRequest } from '../../../../../models/admin-coupon.model';
import { AdminCategoriesApiService } from '../../../../../services/admin-categories-api.service';
import { AdminCouponsApiService } from '../../../../../services/admin-coupons-api.service';
import { Icon } from '../../../../../shared/components/icon/icon';
import { HasUnsavedChanges } from '../../../../../shared/unsaved-changes.guard';
import { conflictCurrent, DraftForm, errorMessage } from '../../../admin-forms';
import { formatDateTime } from '../../../orders/order-labels';
import {
  CODE_PATTERN,
  COUPON_STATE_LABELS,
  COUPON_TYPES,
  flattenCategories,
  normalizeCode,
  randomCode,
} from '../../coupon-labels';
import { CouponsListState } from '../../coupons-list.state';
import { ConfirmService } from '../../../../../shared/confirm/confirm.service';

/** The coupon in the form; numbers as typed (empty = none). */
export interface CouponDraft {
  code: string;
  type: CouponType;
  value: string;
  minOrderAmount: string;
  categoryId: number | null;
  validFrom: string;
  validTo: string;
  usageLimit: string;
  isActive: boolean;
}

/** A form field, by the server's name for it (the keys of a 400/422 `errors`). */
export type CouponField = 'Code' | 'Value' | 'MinOrderAmount' | 'CategoryId' | 'ValidFrom' | 'ValidTo' | 'UsageLimit';

/** A problem found before sending: the message and the field to fix. */
export interface CouponProblem {
  field: CouponField;
  message: string;
}

const FIELDS: readonly CouponField[] = ['Code', 'Value', 'MinOrderAmount', 'CategoryId', 'ValidFrom', 'ValidTo', 'UsageLimit'];
/** A non-negative amount with up to two decimals, as the server stores it (precision 12, scale 2). */
const AMOUNT = /^\d{1,10}(\.\d{1,2})?$/;
const MIN_DATE = '2020-01-01';
const MAX_DATE = '2100-12-31';

/** טופס ריק לקופון חדש: אחוז הנחה, כל החנות, פעיל. */
export function emptyCoupon(): CouponDraft {
  return {
    code: '',
    type: 'Percent',
    value: '',
    minOrderAmount: '',
    categoryId: null,
    validFrom: '',
    validTo: '',
    usageLimit: '',
    isActive: true,
  };
}

/** הטופס מתוך הקופון כפי שהשרת החזיר. */
export function toCouponDraft(c: AdminCoupon): CouponDraft {
  return {
    code: c.code,
    type: c.type,
    value: String(c.value),
    minOrderAmount: c.minOrderAmount === null ? '' : String(c.minOrderAmount),
    categoryId: c.categoryId,
    validFrom: c.validFrom ?? '',
    validTo: c.validTo ?? '',
    usageLimit: c.usageLimit === null ? '' : String(c.usageLimit),
    isActive: c.isActive,
  };
}

/** שכפול: אותם תנאים, בלי קוד, פעיל. */
export function copyCoupon(c: AdminCoupon): CouponDraft {
  return { ...toCouponDraft(c), code: '', isActive: true };
}

/** מספר מהשדה, או null כשהשדה ריק. */
function toNumber(value: string): number | null {
  return value.trim() === '' ? null : Number(value);
}

/** בקשת השמירה מהטופס: קוד באותיות גדולות, ושדה ריק = null. */
export function toSaveCoupon(d: CouponDraft, rowVersion: string | null): SaveCouponRequest {
  return {
    code: normalizeCode(d.code),
    type: d.type,
    value: toNumber(d.value),
    minOrderAmount: toNumber(d.minOrderAmount),
    categoryId: d.categoryId,
    validFrom: d.validFrom || null,
    validTo: d.validTo || null,
    usageLimit: toNumber(d.usageLimit),
    isActive: d.isActive,
    rowVersion,
  };
}

/**
 * בדיקות לפני שליחה, כמו בשרת: קוד, ערך לפי הסוג (עד שתי ספרות אחרי הנקודה, נבדק על הטקסט כדי לא ליפול על שברים
 * עשרוניים), מינימום, תאריכים בין 2020 ל-2100 ובסדר הנכון, ומכסה. מחזיר את הבעיה הראשונה והשדה שלה, או null.
 */
export function checkCoupon(d: CouponDraft): CouponProblem | null {
  const problem = (field: CouponField, message: string) => ({ field, message });
  if (!d.code.trim()) return problem('Code', 'חסר קוד הקופון.');
  if (!CODE_PATTERN.test(normalizeCode(d.code))) {
    return problem('Code', 'הקוד יכול להכיל 4 עד 30 אותיות באנגלית, ספרות ומקפים (למשל SUMMER-10).');
  }
  const valueText = d.value.trim();
  if (!valueText) return problem('Value', 'חסר ערך ההנחה.');
  if (!AMOUNT.test(valueText)) return problem('Value', 'הערך צריך להיות מספר, עם עד שתי ספרות אחרי הנקודה.');
  const value = Number(valueText);
  if (d.type === 'Percent' && (value < 1 || value > 90)) return problem('Value', 'הנחה באחוזים חייבת להיות בין 1 ל-90.');
  if (d.type === 'FixedAmount' && (value < 1 || value > 100_000)) {
    return problem('Value', 'הנחה בסכום חייבת להיות בין 1 ל-100,000 ₪.');
  }
  const minText = d.minOrderAmount.trim();
  if (minText && (!AMOUNT.test(minText) || Number(minText) < 1 || Number(minText) > 1_000_000)) {
    return problem('MinOrderAmount', 'סכום המינימום חייב להיות בין 1 ל-1,000,000 ₪, עם עד שתי ספרות אחרי הנקודה.');
  }
  if (d.validFrom && (d.validFrom < MIN_DATE || d.validFrom > MAX_DATE)) {
    return problem('ValidFrom', 'תאריך ההתחלה חייב להיות בין 2020 ל-2100.');
  }
  if (d.validTo && (d.validTo < MIN_DATE || d.validTo > MAX_DATE)) {
    return problem('ValidTo', 'תאריך הסיום חייב להיות בין 2020 ל-2100.');
  }
  if (d.validFrom && d.validTo && d.validTo < d.validFrom) return problem('ValidTo', 'תאריך הסיום מוקדם מתאריך ההתחלה.');
  const limit = toNumber(d.usageLimit);
  if (limit !== null && (!Number.isInteger(limit) || limit < 1 || limit > 1_000_000)) {
    return problem('UsageLimit', 'המכסה חייבת להיות מספר שלם בין 1 ל-1,000,000.');
  }
  return null;
}

/** השדה של שגיאת השרת הראשונה (400/422), אם הוא שדה בטופס. */
function serverField(error: unknown): CouponField | null {
  if (!(error instanceof ApiError)) return null;
  const key = Object.keys(error.errors)[0]?.toLowerCase();
  return FIELDS.find((f) => f.toLowerCase() === key) ?? null;
}

/**
 * A coupon in a side panel over the list (T-47 client, F32, D41, D65): code (typed, or a random readable one), percent
 * or fixed amount, the minimum order, the category it applies to (with its subcategories) or the whole store, the
 * dates (Israel days, last day included), a usage limit, and on or off. "שכפול" opens a new coupon with the same
 * terms and no code. A coupon used by an order cannot be deleted — the panel offers switching it off instead and
 * says how many orders used it; deleting an unused one asks first. A problem (found here or by the server) marks its
 * field and moves the focus there. A 409 keeps her changes and offers loading the current coupon; leaving with
 * unsaved changes asks first.
 */
@Component({
  selector: 'app-coupon-panel',
  imports: [Icon],
  templateUrl: './coupon-panel.html',
  styleUrl: './coupon-panel.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CouponPanel implements HasUnsavedChanges {
  private readonly api = inject(AdminCouponsApiService);
  private readonly categoriesApi = inject(AdminCategoriesApiService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly toast = inject(ToastService);
  private readonly list = inject(CouponsListState, { optional: true });
  private readonly document = inject(DOCUMENT);
  private readonly confirmer = inject(ConfirmService);
  private readonly injector = inject(Injector);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly dialog = viewChild<ElementRef<HTMLDialogElement>>('dialog');
  private readonly opener = this.document.activeElement as HTMLElement | null;
  protected readonly types = COUPON_TYPES;
  protected readonly stateLabels = COUPON_STATE_LABELS;
  protected readonly formatDateTime = formatDateTime;

  protected readonly status = signal<'loading' | 'ready' | 'notFound' | 'error'>('loading');
  protected readonly saved = signal<AdminCoupon | null>(null);
  /** The coupon this new one copies, to say so. */
  protected readonly copiedFrom = signal<string | null>(null);
  /** The name of the category the loaded (or copied) coupon applies to, to show it before the tree arrives. */
  private readonly loadedCategory = signal<{ id: number; name: string } | null>(null);
  protected readonly form = new DraftForm<CouponDraft>(emptyCoupon());
  protected readonly saving = signal(false);
  protected readonly error = signal<string | null>(null);
  /** The field the error is about (aria-invalid, focus). */
  protected readonly errorField = signal<CouponField | null>(null);
  protected readonly conflict = signal<AdminCoupon | null>(null);
  protected readonly categories = signal<{ id: number; name: string; level: number }[] | null>(null);
  protected readonly categoriesFailed = signal(false);
  private closing = false;

  protected readonly isNew = computed(() => this.saved() === null);
  /**
   * "—" before each level, so the tree shows in a plain list. While the tree loads (or if it failed) the coupon's own
   * category is still listed, so the select never shows "the whole store" for a coupon limited to a category.
   */
  protected readonly categoryOptions = computed(() => {
    const options = (this.categories() ?? []).map((c) => ({ id: c.id, label: `${'— '.repeat(c.level)}${c.name}` }));
    const id = this.form.draft().categoryId;
    if (id !== null && !options.some((o) => o.id === id)) {
      const loaded = this.loadedCategory();
      options.unshift({ id, label: loaded?.id === id ? loaded.name : `קטגוריה ${id}` });
    }
    return options;
  });

  /** טוען את הקופון לפי הכתובת ("new", או "new?copy=" לשכפול) ואת הקטגוריות, ופותח את החלון. */
  constructor() {
    // Both maps change on one navigation, one after the other: read both from the snapshot (already up to date), so
    // a half-updated address (a new id with the old ?copy=, or the reverse) never loads anything.
    merge(this.route.paramMap, this.route.queryParamMap)
      .pipe(
        map(() => ({
          id: this.route.snapshot.paramMap.get('id'),
          copy: Number(this.route.snapshot.queryParamMap.get('copy')) || null,
        })),
        distinctUntilChanged((a, b) => a.id === b.id && a.copy === b.copy),
        switchMap(({ id, copy }) => {
          this.setError(null);
          this.conflict.set(null);
          const isNew = id === 'new' || id === null;
          if (isNew && !copy) return of({ coupon: null, copy: false, failed: null as number | null });
          if (!isNew && Number(id) === this.saved()?.id) return of(null);
          this.status.set('loading');
          return this.api.get(isNew ? copy! : Number(id)).pipe(
            map((coupon) => ({ coupon, copy: isNew, failed: null as number | null })),
            catchError((e: unknown) => of({ coupon: null, copy: false, failed: e instanceof ApiError ? e.status : 0 })),
          );
        }),
        takeUntilDestroyed(),
      )
      .subscribe((result) => {
        if (!result) return;
        if (result.failed !== null) {
          this.status.set(result.failed === 404 ? 'notFound' : 'error');
          return;
        }
        const coupon = result.coupon;
        this.copiedFrom.set(result.copy ? (coupon?.code ?? null) : null);
        this.loadedCategory.set(coupon?.categoryId ? { id: coupon.categoryId, name: coupon.categoryName ?? '' } : null);
        if (coupon && !result.copy) this.adopt(coupon);
        else {
          this.saved.set(null);
          // A copy starts "dirty" from an empty form, so leaving it asks first.
          this.form.reset(emptyCoupon());
          if (coupon) this.form.draft.set(copyCoupon(coupon));
        }
        this.status.set('ready');
      });

    this.categoriesApi
      .tree()
      .pipe(takeUntilDestroyed())
      .subscribe({
        next: (tree) => this.categories.set(flattenCategories(tree)),
        error: () => this.categoriesFailed.set(true),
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

  /** ממלא קוד אקראי קריא. */
  protected generate(): void {
    this.form.patch({ code: randomCode() });
  }

  /** בודק ושומר (יצירה או עדכון); קופון חדש עובר לכתובת שלו. */
  protected save(): void {
    const d = this.form.draft();
    const problem = checkCoupon(d);
    if (problem) {
      this.setError(problem.message, problem.field);
      return;
    }
    const saved = this.saved();
    this.saving.set(true);
    this.setError(null);
    const request = toSaveCoupon(d, saved?.rowVersion ?? null);
    const call = saved ? this.api.update(saved.id, request) : this.api.create(request);
    call.subscribe({
      next: (coupon) => {
        this.saving.set(false);
        this.adopt(coupon);
        this.copiedFrom.set(null);
        this.list?.reload();
        this.toast.show(saved ? 'הקופון נשמר.' : `הקופון ${coupon.code} נוצר.`);
        if (!saved) {
          void this.router.navigate(['..', coupon.id], {
            relativeTo: this.route,
            replaceUrl: true,
            queryParams: { copy: null },
            queryParamsHandling: 'merge',
          });
        }
      },
      error: (e: unknown) => {
        this.saving.set(false);
        const current = conflictCurrent<AdminCoupon>(e);
        if (current) this.conflict.set(current);
        else this.setError(errorMessage(e, 'השמירה נכשלה.'), serverField(e));
      },
    });
  }

  /** טוען את הגרסה העדכנית אחרי התנגשות (השינויים שלא נשמרו נמחקים). */
  protected loadCurrent(): void {
    const current = this.conflict();
    if (current) this.adopt(current);
  }

  /** פותח קופון חדש עם אותם תנאים (ה-Guard שואל אם יש שינויים שלא נשמרו). */
  protected duplicate(): void {
    const saved = this.saved();
    if (!saved) return;
    void this.router.navigate(['..', 'new'], {
      relativeTo: this.route,
      queryParams: { copy: saved.id },
      queryParamsHandling: 'merge',
    });
  }

  /**
   * מוחק קופון שאף הזמנה לא השתמשה בו, אחרי אישור, וחוזר לרשימה. בהתנגשות: עם שינויים שלא נשמרו — הם נשארים
   * ומוצעת טעינת הגרסה העדכנית; בלי — הגרסה העדכנית מוצגת. כשהשרת אומר שכבר שימש בהזמנות, הקופון נטען שוב כדי
   * להציע השבתה במקום מחיקה.
   */
  protected async remove(): Promise<void> {
    const saved = this.saved();
    if (!saved || saved.orderCount > 0) return;
    if (!(await this.confirmer.ask(`למחוק את הקופון ${saved.code}? אי אפשר לבטל.`, { confirmLabel: 'מחיקה', danger: true }))) {
      return;
    }
    this.saving.set(true);
    this.setError(null);
    this.api.delete(saved.id, saved.rowVersion).subscribe({
      next: () => {
        this.saving.set(false);
        this.list?.reload();
        this.toast.show('הקופון נמחק.');
        this.form.reset(this.form.draft());
        this.close();
      },
      error: (e: unknown) => {
        this.saving.set(false);
        const current = conflictCurrent<AdminCoupon>(e);
        if (current) {
          if (this.form.dirty()) this.conflict.set(current);
          else {
            this.adopt(current);
            this.setError('הקופון השתנה בינתיים במקום אחר. מוצגת הגרסה העדכנית; בדקו לפני שמוחקים.');
          }
          return;
        }
        this.setError(errorMessage(e, 'המחיקה נכשלה.'));
        if (e instanceof ApiError && e.status === 422) this.refreshUsage(saved.id);
      },
    });
  }

  /** סוגר וחוזר לרשימה (ה-Guard שואל על שינויים שלא נשמרו); בזמן שמירה לא נסגר, ואם נשארים — החלון נשאר פתוח. */
  protected close(): void {
    if (this.closing || this.saving()) return;
    this.closing = true;
    void this.router
      .navigate(['..'], { relativeTo: this.route, queryParams: { copy: null }, queryParamsHandling: 'merge' })
      .then((moved) => {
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

  /** מציג שגיאה, מסמן את השדה שלה ומעביר אליו את הפוקוס (או מנקה את שניהם). */
  private setError(message: string | null, field: CouponField | null = null): void {
    this.error.set(message);
    this.errorField.set(field);
    if (!field) return;
    afterNextRender(() => this.host.nativeElement.querySelector<HTMLElement>(`#coupon-${field}`)?.focus(), {
      injector: this.injector,
    });
  }

  /** טוען שוב את מספרי השימוש (אחרי שהשרת סירב למחוק קופון שכבר שימש), בלי לגעת בטופס. */
  private refreshUsage(id: number): void {
    this.api.get(id).subscribe({
      next: (coupon) => {
        if (this.saved()?.id === id) this.saved.set({ ...this.saved()!, orderCount: coupon.orderCount, usedCount: coupon.usedCount });
      },
    });
  }

  /** מכניס קופון מהשרת לטופס. */
  private adopt(coupon: AdminCoupon): void {
    this.saved.set(coupon);
    this.loadedCategory.set(coupon.categoryId ? { id: coupon.categoryId, name: coupon.categoryName ?? '' } : null);
    this.form.reset(toCouponDraft(coupon));
    this.conflict.set(null);
  }
}
