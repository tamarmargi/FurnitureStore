import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, ParamMap, provideRouter, Router } from '@angular/router';
import { BehaviorSubject, of } from 'rxjs';
import { AdminCoupon, AdminCouponQuery } from '../../../../../models/admin-coupon.model';
import { AdminCouponsApiService } from '../../../../../services/admin-coupons-api.service';
import { SEARCH_DEBOUNCE_MS } from '../../../orders/components/orders-page/orders-page';
import { CouponsPage } from './coupons-page';

/** קופון לבדיקה. */
function coupon(id: number, overrides: Partial<AdminCoupon> = {}): AdminCoupon {
  return {
    id,
    code: `SUMMER-${id}`,
    type: 'Percent',
    value: 10,
    minOrderAmount: null,
    categoryId: null,
    categoryName: null,
    validFrom: null,
    validTo: null,
    usageLimit: null,
    usedCount: 0,
    isActive: true,
    state: 'Active',
    orderCount: 0,
    updatedAt: '2026-12-01T10:00:00Z',
    rowVersion: `c${id}`,
    ...overrides,
  };
}

describe('CouponsPage', () => {
  let fixture: ComponentFixture<CouponsPage>;
  let query: BehaviorSubject<ParamMap>;
  let queries: AdminCouponQuery[];
  const el = () => fixture.nativeElement as HTMLElement;

  beforeEach(async () => {
    query = new BehaviorSubject(convertToParamMap({ state: 'active' }));
    queries = [];
    TestBed.configureTestingModule({
      imports: [CouponsPage],
      providers: [
        provideRouter([]),
        { provide: ActivatedRoute, useValue: { queryParamMap: query } },
        {
          provide: AdminCouponsApiService,
          useValue: {
            list: (q: AdminCouponQuery) => {
              queries.push(q);
              return of({
                items: [
                  coupon(1, { type: 'FixedAmount', value: 200, categoryName: 'ספות', minOrderAmount: 3000, usageLimit: 50, usedCount: 7 }),
                  coupon(2, { state: 'Expired', validTo: '2026-11-30' }),
                ],
                page: 1,
                pageSize: 25,
                total: 2,
                hasMore: false,
              });
            },
          },
        },
      ],
    });
    fixture = TestBed.createComponent(CouponsPage);
    await fixture.whenStable();
  });

  it('loads the list for the filters in the address and shows each coupon', () => {
    expect(queries).toEqual([{ q: null, state: 'active', page: 1, pageSize: 25 }]);
    const rows = [...el().querySelectorAll('tbody tr')];
    expect(rows[0].textContent).toContain('200 ₪');
    expect(rows[0].textContent).toContain('ספות');
    expect(rows[0].textContent).toContain('7 מתוך 50');
    expect(rows[1].textContent).toContain('כל החנות');
    expect(rows[1].querySelector('.tag')?.textContent).toBe('פג תוקף');
    expect(el().querySelector('.tabs a.on')?.textContent?.trim()).toBe('אפשר להשתמש עכשיו');
  });

  it('searches by the start of the code, in capitals, after a pause', async () => {
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    vi.useFakeTimers();
    const search = el().querySelector<HTMLInputElement>('input[type="search"]')!;
    search.value = 'sum';
    search.dispatchEvent(new Event('input'));
    expect(navigate).not.toHaveBeenCalled();
    vi.advanceTimersByTime(SEARCH_DEBOUNCE_MS);
    vi.useRealTimers();

    expect(navigate).toHaveBeenCalledWith([], expect.objectContaining({ queryParams: { q: 'SUM', state: 'active' } }));
  });
});
