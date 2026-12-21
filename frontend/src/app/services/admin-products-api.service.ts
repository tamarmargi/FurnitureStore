import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { BulkUpdateResult, Paged } from '../models/admin-common.model';
import {
  AdminProductListItem,
  AdminProductQuery,
  BulkProductRequest,
} from '../models/admin-product.model';

/** Admin product management (T-41 server, D38): the list and actions on several products. */
@Injectable({ providedIn: 'root' })
export class AdminProductsApiService {
  private readonly http = inject(HttpClient);

  /** עמוד אחד של מוצרים, כולל טיוטות ומוסתרים, לפי הסינון (רץ בשרת). */
  list(query: AdminProductQuery): Observable<Paged<AdminProductListItem>> {
    return this.http.get<Paged<AdminProductListItem>>('/api/admin/products', {
      params: toProductParams(query),
    });
  }

  /** מריץ פעולה על עד 100 מוצרים; כל מוצר מקבל תוצאה משלו. */
  bulk(request: BulkProductRequest): Observable<BulkUpdateResult> {
    return this.http.post<BulkUpdateResult>('/api/admin/products/bulk', request);
  }
}

/** בונה את פרמטרי הרשימה בשביל ה-API: סטטוס כפרמטר חוזר, ובלי שדות ריקים. */
export function toProductParams(query: AdminProductQuery): HttpParams {
  let params = new HttpParams().set('page', query.page);
  if (query.q) params = params.set('q', query.q);
  if (query.categoryId !== null) params = params.set('categoryId', query.categoryId);
  for (const status of query.status) params = params.append('status', status);
  if (query.stock) params = params.set('stock', query.stock);
  if (query.sort) params = params.set('sort', query.sort);
  if (query.dir) params = params.set('dir', query.dir);
  return params;
}
