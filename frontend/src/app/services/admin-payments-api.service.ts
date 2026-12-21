import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { AdminPayment, Paged } from '../models/admin-order.model';

/** Which transactions to list: open alerts (default), resolved ones, or all. */
export type PaymentListState = 'open' | 'resolved' | 'all';

/** Payments to check (T-45 server, D34): transactions that need the admin, and closing an alert. */
@Injectable({ providedIn: 'root' })
export class AdminPaymentsApiService {
  private readonly http = inject(HttpClient);

  /** עמוד אחד של עסקאות לפי המצב. */
  list(state: PaymentListState, page: number): Observable<Paged<AdminPayment>> {
    return this.http.get<Paged<AdminPayment>>('/api/admin/payments', { params: { state, page } });
  }

  /** סוגר התראה על עסקה, עם הערה על מה שנעשה (רשות). 409 עם current כשהעסקה השתנתה בינתיים. */
  resolve(id: number, rowVersion: string, note: string | null): Observable<AdminPayment> {
    return this.http.patch<AdminPayment>(`/api/admin/payments/${id}/resolve`, { rowVersion, note });
  }
}
