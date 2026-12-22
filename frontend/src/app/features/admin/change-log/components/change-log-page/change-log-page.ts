import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { debounceTime, filter, map, Subject } from 'rxjs';
import { searchBox } from '../../../admin-forms';
import { formatDateTime } from '../../../orders/order-labels';
import { SEARCH_DEBOUNCE_MS } from '../../../orders/components/orders-page/orders-page';
import { actionLabel, CHANGE_LOG_TYPES, entryLink, fieldLabel, typeLabel } from '../../change-log-labels';
import { ChangeLogListState } from '../../change-log-list.state';

/**
 * The change log, /admin/change-log (R7, F26, D70): every change in the admin area over the last 90 days, newest
 * first — the kind of item, its name (a link to where it is edited, unless it was deleted), the action, who and when,
 * and each changed field with its value before and after. Filters for the kind, part of the name and a date range, and
 * paging, all in the address and run on the server.
 */
@Component({
  selector: 'app-change-log-page',
  imports: [RouterLink],
  templateUrl: './change-log-page.html',
  styleUrls: ['../../../coupons/components/coupons-page/coupons-page.scss', './change-log-page.scss'],
  providers: [ChangeLogListState],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ChangeLogPage {
  protected readonly list = inject(ChangeLogListState);
  protected readonly types = CHANGE_LOG_TYPES;
  protected readonly typeLabel = typeLabel;
  protected readonly actionLabel = actionLabel;
  protected readonly fieldLabel = fieldLabel;
  protected readonly entryLink = entryLink;
  protected readonly formatDateTime = formatDateTime;
  private readonly searches = new Subject<string>();
  /** The search box's text as typed (the address updates it only when they differ). */
  protected readonly searchText = searchBox(() => this.list.filters().q);

  /** מחפש אחרי הפסקה קצרה בהקלדה, כדי לשלוח בקשה אחת. */
  constructor() {
    this.searches
      .pipe(
        debounceTime(SEARCH_DEBOUNCE_MS),
        map((q) => q.trim() || null),
        filter((q) => q !== this.list.filters().q),
        takeUntilDestroyed(),
      )
      .subscribe((q) => void this.list.update({ q }));
  }

  /** שולח את טקסט החיפוש לחיפוש המושהה. */
  protected onSearch(value: string): void {
    this.searchText.set(value);
    this.searches.next(value);
  }

  /** מסנן לפי סוג הפריט. */
  protected onType(value: string): void {
    void this.list.update({ type: value || null });
  }

  /** קובע את תחילת הטווח או את סופו. */
  protected onDate(key: 'from' | 'to', value: string): void {
    void this.list.update({ [key]: value || null });
  }

  /** עובר לעמוד אחר. */
  protected goToPage(page: number): void {
    void this.list.update({ page });
  }
}
