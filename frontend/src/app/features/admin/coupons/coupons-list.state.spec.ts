import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, ParamMap, provideRouter, Router } from '@angular/router';
import { BehaviorSubject, of } from 'rxjs';
import { Paged } from '../../../models/admin-common.model';
import { AdminCoupon, AdminCouponQuery } from '../../../models/admin-coupon.model';
import { AdminCouponsApiService } from '../../../services/admin-coupons-api.service';
import { CouponsListState } from './coupons-list.state';

describe('CouponsListState', () => {
  let query: BehaviorSubject<ParamMap>;
  let queries: AdminCouponQuery[];
  let page: (q: AdminCouponQuery) => Paged<AdminCoupon>;

  beforeEach(() => {
    query = new BehaviorSubject(convertToParamMap({ state: 'active' }));
    queries = [];
    page = (q) => ({ items: [], page: q.page ?? 1, pageSize: 25, total: 0, hasMore: false });
    TestBed.configureTestingModule({
      providers: [
        CouponsListState,
        provideRouter([]),
        { provide: ActivatedRoute, useValue: { queryParamMap: query } },
        {
          provide: AdminCouponsApiService,
          useValue: {
            list: (q: AdminCouponQuery) => {
              queries.push(q);
              return of(page(q));
            },
          },
        },
      ],
    });
  });

  it('does not reload when only the panel’s ?copy= changes', () => {
    TestBed.inject(CouponsListState);
    query.next(convertToParamMap({ state: 'active', copy: '5' }));
    query.next(convertToParamMap({ state: 'active' }));
    expect(queries.length).toBe(1);

    query.next(convertToParamMap({ state: 'inactive' }));
    expect(queries.length).toBe(2);
  });

  it('moves to the last page when the page in the address is past the end', () => {
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    page = (q) => ({ items: [], page: q.page ?? 1, pageSize: 25, total: 30, hasMore: false });
    query.next(convertToParamMap({ page: '3' }));
    TestBed.inject(CouponsListState);

    expect(navigate).toHaveBeenCalledWith([], expect.objectContaining({ queryParams: { page: 2 } }));
  });
});
