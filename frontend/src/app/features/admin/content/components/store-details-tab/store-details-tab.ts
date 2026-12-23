import { FormControl } from '@angular/forms';
import { ChangeDetectionStrategy, Component, computed, ElementRef, inject, Injector, signal } from '@angular/core';
import { ToastService } from '../../../../../core/toast/toast.service';
import { StoreDetails } from '../../../../../models/admin-content.model';
import { AdminContentApiService } from '../../../../../services/admin-content-api.service';
import { AdminImagesApiService } from '../../../../../services/admin-images-api.service';
import { moveItem } from '../../../../../shared/move-item';
import { HasUnsavedChanges } from '../../../../../shared/unsaved-changes.guard';
import { formatDateTime } from '../../../orders/order-labels';
import { emailLike } from '../../../../../shared/validators';
import { conflictCurrent, DraftForm, errorMessage, focusMoved, isSafeUrl } from '../../../admin-forms';
import { MAX_IMAGE_BYTES } from '../image-field/image-field';

/** The most showroom pictures the server keeps. */
export const MAX_SHOWROOM_IMAGES = 20;

/** The store details in the form. */
export interface StoreDetailsDraft {
  address: string;
  phone: string;
  email: string;
  openingHours: string;
  showroomImages: string[];
}

/** הטופס מתוך פרטי החנות כפי שהשרת החזיר. */
export function toStoreDraft(s: StoreDetails): StoreDetailsDraft {
  return {
    address: s.address,
    phone: s.phone,
    email: s.email ?? '',
    openingHours: s.openingHours,
    showroomImages: [...s.showroomImages],
  };
}

/**
 * Store details, /admin/content/store (T-46 client, F28, D35, D64, D71): the address, phone, email and opening hours shown in the
 * footer, the contact page and Google, and the showroom pictures (uploaded or by link, in order). A 409 keeps her
 * changes on screen and offers loading the current version; leaving with unsaved changes asks first.
 */
@Component({
  selector: 'app-store-details-tab',
  templateUrl: './store-details-tab.html',
  styleUrls: ['../../content-forms.scss', './store-details-tab.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class StoreDetailsTab implements HasUnsavedChanges {
  private readonly api = inject(AdminContentApiService);
  private readonly images = inject(AdminImagesApiService);
  private readonly toast = inject(ToastService);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly injector = inject(Injector);
  protected readonly formatDateTime = formatDateTime;
  protected readonly max = MAX_SHOWROOM_IMAGES;

  protected readonly status = signal<'loading' | 'ready' | 'error'>('loading');
  protected readonly saved = signal<StoreDetails | null>(null);
  protected readonly form = new DraftForm<StoreDetailsDraft>({
    address: '',
    phone: '',
    email: '',
    openingHours: '',
    showroomImages: [],
  });
  protected readonly saving = signal(false);
  protected readonly uploading = signal(false);
  protected readonly error = signal<string | null>(null);
  /** The store email is not an email address: said beside the field, not sent. */
  protected readonly emailBad = signal(false);
  protected readonly conflict = signal<StoreDetails | null>(null);
  protected readonly newUrl = signal('');
  protected readonly full = computed(() => this.form.draft().showroomImages.length >= MAX_SHOWROOM_IMAGES);

  /** טוען את פרטי החנות. */
  constructor() {
    this.load();
  }

  /** טוען (או טוען שוב אחרי כישלון). */
  protected load(): void {
    this.status.set('loading');
    this.api.getStoreDetails().subscribe({
      next: (details) => {
        this.adopt(details);
        this.status.set('ready');
      },
      error: () => this.status.set('error'),
    });
  }

  /** האם אפשר לצאת (Guard היציאה). */
  canLeave(): Promise<boolean> {
    return this.form.canLeave();
  }

  /** מוסיף תמונה לפי קישור. */
  protected addUrl(): void {
    const url = this.newUrl().trim();
    if (!url || this.full() || this.uploading()) return;
    if (!isSafeUrl(url)) {
      this.error.set('קישור התמונה חייב להתחיל ב-https:// או ב-/.');
      return;
    }
    this.error.set(null);
    this.form.patch({ showroomImages: [...this.form.draft().showroomImages, url] });
    this.newUrl.set('');
  }

  /** מעלה תמונות (עד המקום שנשאר) ומוסיף אותן בסוף. */
  protected upload(input: HTMLInputElement): void {
    const room = MAX_SHOWROOM_IMAGES - this.form.draft().showroomImages.length;
    const files = [...(input.files ?? [])];
    input.value = '';
    if (!files.length || room <= 0) return;
    const big = files.find((f) => f.size > MAX_IMAGE_BYTES);
    if (big) {
      this.error.set(`הקובץ ${big.name} גדול מ-20MB.`);
      return;
    }
    if (files.length > room) {
      this.error.set(`אפשר להוסיף עוד ${room} תמונות בלבד.`);
      return;
    }
    this.error.set(null);
    this.uploading.set(true);
    this.images.upload(files, 'showroom').subscribe({
      next: (uploaded) => {
        this.uploading.set(false);
        // Count the room again: the list may have changed meanwhile.
        const images = this.form.draft().showroomImages;
        const added = uploaded.map((u) => u.url).slice(0, Math.max(0, MAX_SHOWROOM_IMAGES - images.length));
        if (added.length < uploaded.length) this.error.set(`נוספו רק ${added.length} תמונות: אפשר עד ${MAX_SHOWROOM_IMAGES}.`);
        this.form.patch({ showroomImages: [...images, ...added] });
      },
      error: (e: unknown) => {
        this.uploading.set(false);
        this.error.set(errorMessage(e, 'ההעלאה נכשלה.'));
      },
    });
  }

  /** מזיז תמונה מקום אחד קדימה או אחורה, והפוקוס עובר איתה. */
  protected move(index: number, by: -1 | 1): void {
    this.form.patch({ showroomImages: moveItem(this.form.draft().showroomImages, index, index + by) });
    focusMoved(this.host.nativeElement, this.injector, index + by, by);
  }

  /** מסיר תמונה מהרשימה (היא יורדת מהאתר רק בשמירה). */
  protected remove(index: number): void {
    this.form.patch({ showroomImages: this.form.draft().showroomImages.filter((_, i) => i !== index) });
  }

  /** שומר (מייל לא תקין מסומן ליד השדה ולא נשלח); בהתנגשות השינויים נשארים במסך ומוצעת טעינת הגרסה העדכנית. */
  protected save(): void {
    const d = this.form.draft();
    this.emailBad.set(!!emailLike(new FormControl(d.email, { nonNullable: true })));
    if (this.emailBad()) {
      this.host.nativeElement.querySelector<HTMLInputElement>('#store-email')?.focus();
      return;
    }
    this.saving.set(true);
    this.error.set(null);
    this.api
      .updateStoreDetails({
        address: d.address.trim(),
        phone: d.phone.trim(),
        email: d.email.trim(),
        openingHours: d.openingHours.trim(),
        showroomImages: d.showroomImages,
        rowVersion: this.saved()?.rowVersion ?? null,
      })
      .subscribe({
        next: (details) => {
          this.saving.set(false);
          this.adopt(details);
          this.toast.show('פרטי החנות נשמרו.');
        },
        error: (e: unknown) => {
          this.saving.set(false);
          const current = conflictCurrent<StoreDetails>(e);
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

  /** מכניס את הפרטים מהשרת לטופס. */
  private adopt(details: StoreDetails): void {
    this.saved.set(details);
    this.form.reset(toStoreDraft(details));
    this.conflict.set(null);
  }
}
