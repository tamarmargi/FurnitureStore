import { HttpClient, HttpContext } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { SKIP_LOADING } from '../core/loading.interceptor';
import { CartSummary } from '../models/cart.model';

@Injectable({ providedIn: 'root' })
export class CartApiService {
  private readonly http = inject(HttpClient);

  /** מחזיר את הסל לתג בכותרת, כקריאת רקע בלי פס טעינה. */
  getSummary(): Observable<CartSummary> {
    return this.http.get<CartSummary>('/api/cart', {
      context: new HttpContext().set(SKIP_LOADING, true),
    });
  }
}
