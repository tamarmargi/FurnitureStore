import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { debounceTime, filter, map, Subject } from 'rxjs';
import { searchBox } from '../../../admin-forms';
import { SEARCH_DEBOUNCE_MS } from '../../../orders/components/orders-page/orders-page';
import { COUPON_STATE_LABELS, COUPON_TABS, discountText, usageText, validityText } from '../../coupon-labels';
import { CouponsListState } from '../../coupons-list.state';

/**
 * The coupons screen, /admin/coupons (T-47 client, F32, D41, D65): every coupon with its code, discount, where it
 * applies, minimum order, dates, use and state; tabs for usable now or not, a search by the start of the code, and
 * paging, all on the server. A coupon opens in a side panel over the list (/admin/coupons/{id}, "new", or
 * "new?copy={id}" to duplicate one), so the list and its filters stay as they were.
 */
@Component({
  selector: 'app-coupons-page',
  imports: [RouterLink, RouterLinkActive, RouterOutlet],
  templateUrl: './coupons-page.html',
  styleUrl: './coupons-page.scss',
  providers: [CouponsListState],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CouponsPage {
  protected readonly list = inject(CouponsListState);
  protected readonly tabs = COUPON_TABS;
  protected readonly stateLabels = COUPON_STATE_LABELS;
  protected readonly discountText = discountText;
  protected readonly validityText = validityText;
  protected readonly usageText = usageText;
  private readonly searches = new Subject<string>();
  /** The search box's text as typed (the address, in capitals, updates it only when they differ). */
  protected readonly searchText = searchBox(() => this.list.filters().q, (text) => text.trim().toUpperCase() || null);

  /** מחפש אחרי הפסקה קצרה בהקלדה, כדי לשלוח בקשה אחת. */
  constructor() {
    this.searches
      .pipe(
        debounceTime(SEARCH_DEBOUNCE_MS),
        map((q) => q.trim().toUpperCase() || null),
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

  /** עובר לעמוד אחר ברשימה. */
  protected goToPage(page: number): void {
    void this.list.update({ page });
  }
}
