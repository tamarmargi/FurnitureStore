import { computed, inject, Injectable, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { catchError, concatMap, finalize, from, map, of, Subject, switchMap, tap } from 'rxjs';
import { AdminBanner, SaveBannerRequest } from '../../../models/admin-content.model';
import { AdminContentApiService } from '../../../services/admin-content-api.service';
import { moveItem } from '../../../shared/move-item';
import { conflictCurrent, errorMessage } from './content-forms';

/** The gap between banners' sort numbers, so a new banner can go last without renumbering. */
export const SORT_STEP = 10;

/** בקשת שמירה של באנר כפי שהוא, עם סדר אחר (לשינוי הסדר מהרשימה). */
export function toBannerRequest(b: AdminBanner, sortOrder = b.sortOrder): SaveBannerRequest {
  return {
    title: b.title,
    text: b.text,
    buttonText: b.buttonText,
    linkUrl: b.linkUrl,
    desktopImageUrl: b.desktopImageUrl,
    mobileImageUrl: b.mobileImageUrl,
    startsOn: b.startsOn,
    endsOn: b.endsOn,
    sortOrder,
    isActive: b.isActive,
    rowVersion: b.rowVersion,
  };
}

/**
 * The banner list (T-46 client, D35, D64). There are few banners and the server returns them whole, in display order;
 * the side panel reloads the list after every change (only the latest load is kept). Moving a banner renumbers the
 * list (0, 10, 20…) and saves only the banners whose number changed, one after the other, taking each saved banner's
 * new row version at once; the arrows stay locked until the list is reloaded. If one save fails (someone else changed
 * that banner) the rest are not sent and the saved order is shown.
 */
@Injectable()
export class BannersListState {
  private readonly api = inject(AdminContentApiService);
  private readonly reloads = new Subject<void>();

  readonly items = signal<AdminBanner[] | null>(null);
  readonly failed = signal(false);
  readonly loading = signal(false);
  private readonly saving = signal(false);
  /** Saving a new order, or reloading after it: the order cannot change meanwhile. */
  readonly reordering = computed(() => this.saving() || (this.loading() && this.items() !== null));
  readonly error = signal<string | null>(null);

  /** טוען את הבאנרים; כל טעינה חדשה מבטלת טעינה קודמת שעוד לא חזרה. */
  constructor() {
    this.reloads
      .pipe(
        switchMap(() =>
          this.api.listBanners().pipe(
            map((items) => ({ items })),
            catchError(() => of(null)),
          ),
        ),
        takeUntilDestroyed(),
      )
      .subscribe((result) => {
        this.loading.set(false);
        if (result) this.items.set(result.items);
        else this.failed.set(true);
      });
    this.reload();
  }

  /** טוען שוב את הרשימה (אחרי שמירה, מחיקה או שינוי סדר). */
  reload(): void {
    this.failed.set(false);
    this.loading.set(true);
    this.reloads.next();
  }

  /** מספר הסדר לבאנר חדש: אחרי האחרון; null כשהרשימה עוד לא נטענה. */
  nextSortOrder(): number | null {
    const items = this.items();
    if (!items) return null;
    return items.length ? Math.min(10_000, Math.max(...items.map((b) => b.sortOrder)) + SORT_STEP) : 0;
  }

  /** מעביר באנר למקום אחר ושומר את הסדר החדש (רק הבאנרים שהמספר שלהם השתנה). */
  move(fromIndex: number, to: number): void {
    const items = this.items();
    if (!items || this.reordering() || fromIndex === to) return;
    const ordered = moveItem(items, fromIndex, to);
    const changed = ordered
      .map((banner, i) => ({ banner, sortOrder: i * SORT_STEP }))
      .filter((c) => c.banner.sortOrder !== c.sortOrder);
    this.items.set(ordered.map((b, i) => ({ ...b, sortOrder: i * SORT_STEP })));
    if (!changed.length) return;
    this.saving.set(true);
    this.error.set(null);
    from(changed)
      .pipe(
        concatMap((c) => this.api.updateBanner(c.banner.id, toBannerRequest(c.banner, c.sortOrder))),
        // The saved banner has a new row version: take it now, so a next move does not send the old one.
        tap((saved) => this.items.update((list) => list?.map((b) => (b.id === saved.id ? saved : b)) ?? list)),
        finalize(() => {
          this.saving.set(false);
          this.reload();
        }),
      )
      .subscribe({
        error: (e: unknown) =>
          this.error.set(
            conflictCurrent(e)
              ? 'באנר השתנה בינתיים במקום אחר, ולכן הסדר לא נשמר עד הסוף. מוצג הסדר השמור; אפשר לסדר שוב.'
              : `${errorMessage(e, 'שמירת הסדר נכשלה.')} מוצג הסדר השמור.`,
          ),
      });
  }
}
