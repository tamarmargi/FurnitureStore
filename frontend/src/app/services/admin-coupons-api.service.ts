import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { Paged } from '../models/admin-common.model';
import { AdminCoupon, AdminCouponQuery, SaveCouponRequest } from '../models/admin-coupon.model';

/** Coupons (T-47 server, D41). */
@Injectable({ providedIn: 'root' })
export class AdminCouponsApiService {
  private readonly http = inject(HttpClient);
  private readonly base = '/api/admin/coupons';

  /** עמוד של קופונים, החדשים קודם, לפי תחילת הקוד והמצב. */
  list(query: AdminCouponQuery): Observable<Paged<AdminCoupon>> {
    let params = new HttpParams();
    if (query.q) params = params.set('q', query.q);
    if (query.state) params = params.set('state', query.state);
    if (query.page && query.page > 1) params = params.set('page', query.page);
    if (query.pageSize) params = params.set('pageSize', query.pageSize);
    return this.http.get<Paged<AdminCoupon>>(this.base, { params });
  }

  /** קופון לעריכה. */
  get(id: number): Observable<AdminCoupon> {
    return this.http.get<AdminCoupon>(`${this.base}/${id}`);
  }

  /** יוצר קופון. 422 כשהקוד תפוס או שהקטגוריה לא קיימת. */
  create(request: SaveCouponRequest): Observable<AdminCoupon> {
    return this.http.post<AdminCoupon>(this.base, request);
  }

  /** שומר קופון. 409 עם current, 422 כשאסור. */
  update(id: number, request: SaveCouponRequest): Observable<AdminCoupon> {
    return this.http.put<AdminCoupon>(`${this.base}/${id}`, request);
  }

  /** מוחק קופון שאף הזמנה לא השתמשה בו. 409 עם current, 422 כשכבר שימש. */
  delete(id: number, rowVersion: string): Observable<void> {
    return this.http.delete<void>(`${this.base}/${id}`, { params: { rowVersion } });
  }
}
