import { HttpClient, HttpContext } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { SKIP_LOADING } from '../core/loading.interceptor';
import { Checkout, CreateOrderRequest, OrderStatus, PaymentRequest } from '../models/order.model';

/** The orders API (R5, F16, F18): creating the order from the cart, its payment window, and the order status page. */
@Injectable({ providedIn: 'root' })
export class OrdersApiService {
  private readonly http = inject(HttpClient);

  /**
   * יוצר הזמנה ממתינה לתשלום מהסל, עם סכום נעול. 400 לטופס לא תקין; 409 כשהסל ריק, כשיש בו פריט שאי אפשר לקנות
   * או כשהתאחד עם פריטים מהחשבון (עם הסל המעודכן ב-body.cart).
   */
  create(request: CreateOrderRequest): Observable<Checkout> {
    return this.http.post<Checkout>('/api/orders', request);
  }

  /**
   * חלון התשלום להזמנה שממתינה לתשלום (D82): כשהפתיחה בקופה נכשלה. 409 כשהיא כבר שולמה או בוטלה, 503 כשנדרים פלוס
   * עוד לא זמינה.
   */
  openPayment(token: string): Observable<PaymentRequest> {
    return this.http.post<PaymentRequest>(`/api/orders/${encodeURIComponent(token)}/payment`, null);
  }

  /** מצב ההזמנה לפי הטוקן שבקישור, כקריאת רקע (נשאל שוב כל כמה שניות). 404 כשאין כזו או שהקישור ישן. */
  getStatus(token: string): Observable<OrderStatus> {
    return this.http.get<OrderStatus>(`/api/orders/${encodeURIComponent(token)}/status`, {
      context: new HttpContext().set(SKIP_LOADING, true),
    });
  }
}
