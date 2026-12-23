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
import { ToastService } from '../../../../../core/toast/toast.service';
import { AdminBanner, SaveBannerRequest } from '../../../../../models/admin-content.model';
import { AdminContentApiService } from '../../../../../services/admin-content-api.service';
import { Icon } from '../../../../../shared/components/icon/icon';
import { HasUnsavedChanges } from '../../../../../shared/unsaved-changes.guard';
import { formatDateTime } from '../../../orders/order-labels';
import { BannersListState } from '../../banners-list.state';
import { conflictCurrent, DraftForm, errorMessage, isSafeUrl, orNull } from '../../../admin-forms';
import { ImageField } from '../image-field/image-field';
import { ConfirmService } from '../../../../../shared/confirm/confirm.service';

/** The banner in the form (empty text = none). */
export interface BannerDraft {
  title: string;
  text: string;
  buttonText: string;
  linkUrl: string;
  desktopImageUrl: string;
  mobileImageUrl: string;
  startsOn: string;
  endsOn: string;
  isActive: boolean;
}

/** טופס ריק לבאנר חדש (פעיל, בלי תאריכים). */
export function emptyBanner(): BannerDraft {
  return {
    title: '',
    text: '',
    buttonText: '',
    linkUrl: '',
    desktopImageUrl: '',
    mobileImageUrl: '',
    startsOn: '',
    endsOn: '',
    isActive: true,
  };
}

/** הטופס מתוך הבאנר כפי שהשרת החזיר. */
export function toBannerDraft(b: AdminBanner): BannerDraft {
  return {
    title: b.title ?? '',
    text: b.text ?? '',
    buttonText: b.buttonText ?? '',
    linkUrl: b.linkUrl ?? '',
    desktopImageUrl: b.desktopImageUrl,
    mobileImageUrl: b.mobileImageUrl,
    startsOn: b.startsOn ?? '',
    endsOn: b.endsOn ?? '',
    isActive: b.isActive,
  };
}

/** בקשת השמירה מהטופס: שדה ריק = null, והסדר נשמר כמו שהוא (משתנה רק מהרשימה). */
export function toSaveBanner(d: BannerDraft, sortOrder: number, rowVersion: string | null): SaveBannerRequest {
  return {
    title: orNull(d.title),
    text: orNull(d.text),
    buttonText: orNull(d.buttonText),
    linkUrl: orNull(d.linkUrl),
    desktopImageUrl: d.desktopImageUrl.trim(),
    mobileImageUrl: d.mobileImageUrl.trim(),
    startsOn: d.startsOn || null,
    endsOn: d.endsOn || null,
    sortOrder,
    isActive: d.isActive,
    rowVersion,
  };
}

/** בדיקות לפני שליחה, כמו בשרת: שתי תמונות, קישורים תקינים, כפתור עם קישור ותאריכים בסדר הנכון. */
export function checkBanner(d: BannerDraft): string | null {
  if (!d.desktopImageUrl.trim()) return 'חסרה תמונה למחשב.';
  if (!d.mobileImageUrl.trim()) return 'חסרה תמונה למובייל.';
  if (!isSafeUrl(d.desktopImageUrl.trim()) || !isSafeUrl(d.mobileImageUrl.trim())) {
    return 'קישור תמונה חייב להתחיל ב-https:// או ב-/.';
  }
  const link = d.linkUrl.trim();
  if (link && !isSafeUrl(link)) return 'הקישור חייב להתחיל ב-https:// או ב-/.';
  if (d.buttonText.trim() && !link) return 'כפתור צריך קישור.';
  if (d.startsOn && d.endsOn && d.endsOn < d.startsOn) return 'תאריך הסיום לפני תאריך ההתחלה.';
  return null;
}

/**
 * A banner in a side panel over the list (T-46 client, F28, D35, D64): title, text, a button with its link, a
 * picture for computers and one for phones (upload or link), the dates it shows (Israel dates, both days included;
 * empty = no limit) and on or off. A 409 keeps her changes and offers loading the current banner; deleting asks
 * first; leaving with unsaved changes asks first.
 */
@Component({
  selector: 'app-banner-panel',
  imports: [Icon, ImageField],
  templateUrl: './banner-panel.html',
  styleUrls: ['../../content-forms.scss', './banner-panel.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class BannerPanel implements HasUnsavedChanges {
  private readonly api = inject(AdminContentApiService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly toast = inject(ToastService);
  private readonly list = inject(BannersListState, { optional: true });
  private readonly document = inject(DOCUMENT);
  private readonly confirmer = inject(ConfirmService);
  private readonly dialog = viewChild<ElementRef<HTMLDialogElement>>('dialog');
  private readonly opener = this.document.activeElement as HTMLElement | null;
  protected readonly formatDateTime = formatDateTime;

  protected readonly status = signal<'loading' | 'ready' | 'notFound' | 'error'>('loading');
  protected readonly saved = signal<AdminBanner | null>(null);
  protected readonly form = new DraftForm<BannerDraft>(emptyBanner());
  protected readonly saving = signal(false);
  /** How many of the two pictures are uploading. */
  protected readonly uploads = signal(0);
  protected readonly error = signal<string | null>(null);
  protected readonly conflict = signal<AdminBanner | null>(null);
  private closing = false;

  protected readonly isNew = computed(() => this.saved() === null);
  /** Where a new banner goes (after the last one); null until the list has loaded, so creating waits for it. */
  protected readonly newSortOrder = computed(() => (this.list ? this.list.nextSortOrder() : 0));

  /** טוען את הבאנר לפי הכתובת ("new" = חדש), פותח את החלון ומחזיר את הפוקוס בסגירה. */
  constructor() {
    this.route.paramMap
      .pipe(
        map((params) => params.get('id')),
        switchMap((id) => {
          this.error.set(null);
          this.conflict.set(null);
          if (id === 'new' || id === null) return of({ banner: null, failed: null as number | null });
          if (Number(id) === this.saved()?.id) return of(null);
          this.status.set('loading');
          return this.api.getBanner(Number(id)).pipe(
            map((banner) => ({ banner, failed: null as number | null })),
            catchError((e: unknown) => of({ banner: null, failed: e instanceof ApiError ? e.status : 0 })),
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
        if (result.banner) this.adopt(result.banner);
        else {
          this.saved.set(null);
          this.form.reset(emptyBanner());
        }
        this.status.set('ready');
      });

    afterNextRender(() => this.show());
    inject(DestroyRef).onDestroy(() => {
      if (this.opener?.isConnected) this.opener.focus();
    });
  }

  /** האם אפשר לצאת (Guard היציאה): שואל כשתמונה עדיין עולה או כשיש שינויים שלא נשמרו. */
  async canLeave(): Promise<boolean> {
    if (this.uploads() > 0) {
      return this.confirmer.ask('תמונה עדיין עולה ולא תישמר. לסגור בכל זאת?', { confirmLabel: 'סגירה' });
    }
    return this.form.canLeave();
  }

  /** סופר העלאות שרצות (שתי התמונות יכולות לעלות יחד). */
  protected onBusy(busy: boolean): void {
    this.uploads.update((n) => Math.max(0, n + (busy ? 1 : -1)));
  }

  /** בודק ושומר (יצירה או עדכון); באנר חדש עובר לכתובת שלו. */
  protected save(): void {
    const d = this.form.draft();
    const problem = checkBanner(d);
    if (problem) {
      this.error.set(problem);
      return;
    }
    const saved = this.saved();
    const sortOrder = saved?.sortOrder ?? this.newSortOrder();
    if (sortOrder === null) return;
    this.saving.set(true);
    this.error.set(null);
    const request = toSaveBanner(d, sortOrder, saved?.rowVersion ?? null);
    const call = saved ? this.api.updateBanner(saved.id, request) : this.api.createBanner(request);
    call.subscribe({
      next: (banner) => {
        this.saving.set(false);
        this.adopt(banner);
        this.list?.reload();
        this.toast.show(saved ? 'הבאנר נשמר.' : 'הבאנר נוצר.');
        if (!saved) void this.router.navigate(['..', banner.id], { relativeTo: this.route, replaceUrl: true });
      },
      error: (e: unknown) => {
        this.saving.set(false);
        const current = conflictCurrent<AdminBanner>(e);
        if (current) this.conflict.set(current);
        else this.error.set(errorMessage(e, 'השמירה נכשלה.'));
      },
    });
  }

  /** טוען את הגרסה העדכנית אחרי התנגשות (השינויים שלא נשמרו נמחקים). */
  protected loadCurrent(): void {
    const current = this.conflict();
    if (current) this.adopt(current);
  }

  /** מוחק את הבאנר אחרי אישור וחוזר לרשימה. */
  protected async remove(): Promise<void> {
    const saved = this.saved();
    if (!saved) return;
    const name = saved.title ? `"${saved.title}"` : 'הזה';
    const sure = await this.confirmer.ask(`למחוק את הבאנר ${name}? אי אפשר לבטל. (אפשר גם רק לכבות אותו.)`,
      { confirmLabel: 'מחיקה', danger: true });
    if (!sure) return;
    this.saving.set(true);
    this.error.set(null);
    this.api.deleteBanner(saved.id, saved.rowVersion).subscribe({
      next: () => {
        this.saving.set(false);
        this.list?.reload();
        this.toast.show('הבאנר נמחק.');
        this.form.reset(this.form.draft());
        this.close();
      },
      error: (e: unknown) => {
        this.saving.set(false);
        const current = conflictCurrent<AdminBanner>(e);
        if (current) {
          // Nothing of hers is lost by showing the current banner here: she decides again.
          this.adopt(current);
          this.error.set('הבאנר השתנה בינתיים במקום אחר. מוצגת הגרסה העדכנית; בדקו לפני שמוחקים.');
          return;
        }
        this.error.set(errorMessage(e, 'המחיקה נכשלה.'));
      },
    });
  }

  /** סוגר וחוזר לרשימה (ה-Guard שואל על שינויים שלא נשמרו); בזמן שמירה לא נסגר, ואם נשארים — החלון נשאר פתוח. */
  protected close(): void {
    // While saving, closing would leave the save to finish on a closed panel (and a new banner reopen it).
    if (this.closing || this.saving()) return;
    this.closing = true;
    void this.router.navigate(['..'], { relativeTo: this.route }).then((moved) => {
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

  /** מכניס באנר מהשרת לטופס. */
  private adopt(banner: AdminBanner): void {
    this.saved.set(banner);
    this.form.reset(toBannerDraft(banner));
    this.conflict.set(null);
  }
}
