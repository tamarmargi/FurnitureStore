import { HttpClient, HttpContext } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { SKIP_LOADING } from '../core/loading.interceptor';
import { AddCartItemRequest, Cart } from '../models/cart.model';

/** The cart API (R4). Every change answers with the whole cart, priced again on the server. */
@Injectable({ providedIn: 'root' })
export class CartApiService {
  private readonly http = inject(HttpClient);

  /** מחזיר את הסל עם המחירים העדכניים, כקריאת רקע בלי פס הטעינה העליון. */
  getCart(): Observable<Cart> {
    return this.http.get<Cart>('/api/cart', {
      context: new HttpContext().set(SKIP_LOADING, true),
    });
  }

  /** מוסיף שורה לסל; השרת מחשב את המחיר ומחזיר את הסל המעודכן. 409 כשאין מספיק במלאי. */
  addItem(request: AddCartItemRequest): Observable<Cart> {
    return this.http.post<Cart>('/api/cart/items', request);
  }

  /** משנה כמות של שורה. 409 כשהכמות לא זמינה במלאי, 404 כשהשורה כבר לא בסל. */
  updateQuantity(lineId: number, quantity: number): Observable<Cart> {
    return this.http.patch<Cart>(`/api/cart/items/${lineId}`, { quantity });
  }

  /** מסיר שורה מהסל. */
  removeItem(lineId: number): Observable<Cart> {
    return this.http.delete<Cart>(`/api/cart/items/${lineId}`);
  }

  /** מחיל קוד קופון. 422 עם הסיבה כשהקוד לא מתאים. */
  applyCoupon(code: string): Observable<Cart> {
    return this.http.post<Cart>('/api/cart/coupon', { code });
  }

  /** מסיר את הקופון מהסל. */
  removeCoupon(): Observable<Cart> {
    return this.http.delete<Cart>('/api/cart/coupon');
  }
}
