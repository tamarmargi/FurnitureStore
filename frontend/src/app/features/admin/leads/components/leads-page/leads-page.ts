import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { debounceTime, filter, map, Subject } from 'rxjs';
import { searchBox } from '../../../admin-forms';
import { formatDateTime } from '../../../orders/order-labels';
import { SEARCH_DEBOUNCE_MS } from '../../../orders/components/orders-page/orders-page';
import { formatPhone, LEAD_STATUS_LABELS, LEAD_TABS, LEAD_TYPE_FILTERS, LEAD_TYPE_LABELS, LeadTypeFilter } from '../../lead-labels';
import { LeadsListState } from '../../leads-list.state';

/**
 * The leads screen, /admin/leads (T-24 admin client, F31, D66): the leads from the site — product questions, quote
 * requests and the contact form — newest first, with status tabs (new first), a type filter, a search by phone or
 * name and paging, all on the server. Leads marked as suspected spam stay in the same list with a tag. A lead opens in
 * a side panel over the list (/admin/leads/{id}), so the list and its filters stay as they were.
 */
@Component({
  selector: 'app-leads-page',
  imports: [RouterLink, RouterLinkActive, RouterOutlet],
  templateUrl: './leads-page.html',
  styleUrls: ['../../../coupons/components/coupons-page/coupons-page.scss', './leads-page.scss'],
  providers: [LeadsListState],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class LeadsPage {
  protected readonly list = inject(LeadsListState);
  protected readonly tabs = LEAD_TABS;
  protected readonly typeFilters = LEAD_TYPE_FILTERS;
  protected readonly typeLabels = LEAD_TYPE_LABELS;
  protected readonly statusLabels = LEAD_STATUS_LABELS;
  protected readonly formatPhone = formatPhone;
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

  /** מסנן לפי סוג הפנייה. */
  protected onType(value: string): void {
    void this.list.update({ type: (value || null) as LeadTypeFilter | null });
  }

  /** עובר לעמוד אחר ברשימה. */
  protected goToPage(page: number): void {
    void this.list.update({ page });
  }
}
