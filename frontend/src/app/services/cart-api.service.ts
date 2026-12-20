import { HttpClient, HttpContext } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { SKIP_LOADING } from '../core/loading.interceptor';
import { AddCartItemRequest, CartSummary } from '../models/cart.model';

@Injectable({ providedIn: 'root' })
export class CartApiService {
  private readonly http = inject(HttpClient);

  /** מוסיף שורה לסל; השרת מחשב את המחיר ומחזיר את הסל המעודכן. 409 כשאין מספיק במלאי. */
  addItem(request: AddCartItemRequest): Observable<CartSummary> {
    return this.http.post<CartSummary>('/api/cart/items', request);
  }

  /** מחזיר את הסל לתג בכותרת, כקריאת רקע בלי פס טעינה. */
  getSummary(): Observable<CartSummary> {
    return this.http.get<CartSummary>('/api/cart', {
      context: new HttpContext().set(SKIP_LOADING, true),
    });
  }
}
