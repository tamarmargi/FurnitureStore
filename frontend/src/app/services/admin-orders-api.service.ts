import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { map, Observable } from 'rxjs';
import {
  AdminOrderDetails,
  AdminOrderListItem,
  AdminOrderQuery,
  BulkUpdateResult,
  OrderHistoryEntry,
  OrderStatusName,
  Paged,
  UpdateOrderDetailsRequest,
  UpdateOrderStatusRequest,
} from '../models/admin-order.model';

/** Admin order management (T-44 server, D31): list, order screen, status changes and bulk updates. */
@Injectable({ providedIn: 'root' })
export class AdminOrdersApiService {
  private readonly http = inject(HttpClient);

  /** עמוד אחד של הזמנות לפי הסינון (הסינון והדפדוף רצים בשרת). */
  list(query: AdminOrderQuery): Observable<Paged<AdminOrderListItem>> {
    return this.http.get<Paged<AdminOrderListItem>>('/api/admin/orders', {
      params: toOrderParams(query),
    });
  }

  /** הזמנה אחת לפי המזהה. */
  get(id: number): Observable<AdminOrderDetails> {
    return this.http.get<AdminOrderDetails>(`/api/admin/orders/${id}`);
  }

  /** היסטוריית הסטטוסים של הזמנה. */
  history(id: number): Observable<OrderHistoryEntry[]> {
    return this.http.get<OrderHistoryEntry[]>(`/api/admin/orders/${id}/history`);
  }

  /** חלונות השעות לתיאום הובלה (ריק עד שבעלת החנות תגדיר אותם). */
  deliveryWindows(): Observable<string[]> {
    return this.http
      .get<{ windows: string[] }>('/api/admin/orders/delivery-windows')
      .pipe(map((r) => r.windows));
  }

  /** מעביר הזמנה לסטטוס חדש. 409 עם current כשמישהו עדכן לפני כן, 422 כשהמעבר לא מותר. */
  updateStatus(id: number, request: UpdateOrderStatusRequest): Observable<AdminOrderDetails> {
    return this.http.patch<AdminOrderDetails>(`/api/admin/orders/${id}/status`, request);
  }

  /** מעדכן הערות פנימיות, מועד הובלה או החזר כספי. */
  updateDetails(id: number, request: UpdateOrderDetailsRequest): Observable<AdminOrderDetails> {
    return this.http.patch<AdminOrderDetails>(`/api/admin/orders/${id}`, request);
  }

  /** מעביר עד 100 הזמנות לסטטוס חדש; כל הזמנה מקבלת תוצאה משלה. */
  bulkStatus(
    newStatus: OrderStatusName,
    items: { id: number; rowVersion: string }[],
  ): Observable<BulkUpdateResult> {
    return this.http.post<BulkUpdateResult>('/api/admin/orders/status-bulk', { newStatus, items });
  }
}

/** בונה את פרמטרי הרשימה בשביל ה-API: סטטוס כפרמטר חוזר, ובלי שדות ריקים. */
export function toOrderParams(query: AdminOrderQuery): HttpParams {
  let params = new HttpParams().set('page', query.page);
  for (const status of query.status) params = params.append('status', status);
  if (query.q) params = params.set('q', query.q);
  if (query.from) params = params.set('from', query.from);
  if (query.to) params = params.set('to', query.to);
  if (query.sort) params = params.set('sort', query.sort);
  if (query.dir) params = params.set('dir', query.dir);
  return params;
}
