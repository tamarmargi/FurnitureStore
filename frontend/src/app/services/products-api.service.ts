import { HttpClient, HttpContext, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { ProductList } from '../models/facets.model';
import { ProductQuery, SORT_OPTIONS } from '../models/product-query.model';
import { ProductDetails } from '../models/product-details.model';
import { ProductCard } from '../models/product.model';
import { Suggestions } from '../models/suggestion.model';
import { SKIP_LOADING } from '../core/loading.interceptor';

export const PAGE_SIZE = 16;
/** The API's largest page; restoring several loaded pages uses it to need fewer requests. */
export const MAX_PAGE_SIZE = 48;

@Injectable({ providedIn: 'root' })
export class ProductsApiService {
  private readonly http = inject(HttpClient);

  /** מחזיר עמוד אחד של מוצרים לפי השאילתה, בעמוד ובגודל שניתנו במפורש (query.page לא משמש כאן). */
  getProducts(query: ProductQuery, page: number, pageSize: number): Observable<ProductList> {
    return this.http.get<ProductList>('/api/products', {
      params: toApiParams(query, page, pageSize),
    });
  }

  /** "מבצעי השבוע" לדף הבית: עד 8 מוצרים, קודם אלה שהמנהלת סימנה ואחריהם מוצרים במבצע (D54). */
  getWeeklyDeals(): Observable<ProductCard[]> {
    return this.http.get<ProductCard[]>('/api/home/deals');
  }

  /** מחזיר עמוד מוצר לפי ה-Slug, עם מטריצת הווריאציות המלאה. 404 כשהמוצר לא קיים או מוסתר. */
  getProduct(slug: string): Observable<ProductDetails> {
    return this.http.get<ProductDetails>(`/api/products/${encodeURIComponent(slug)}`);
  }

  /** הצעות לחיפוש בזמן הקלדה (לפחות 2 תווים), כקריאת רקע בלי פס הטעינה העליון. */
  suggest(q: string): Observable<Suggestions> {
    return this.http.get<Suggestions>('/api/products/suggest', {
      params: { q },
      context: new HttpContext().set(SKIP_LOADING, true),
    });
  }
}

/** בונה את פרמטרי ה-API מהשאילתה: מאפיינים ומותגים כפרמטר חוזר, ומיון כ-sort ו-dir. */
export function toApiParams(query: ProductQuery, page: number, pageSize: number): HttpParams {
  const sort = SORT_OPTIONS.find((o) => o.key === query.sort) ?? SORT_OPTIONS[0];
  let params = new HttpParams().set('page', page).set('pageSize', pageSize);
  if (query.category) params = params.set('category', query.category);
  if (query.q) params = params.set('q', query.q);
  if (query.priceMin !== null) params = params.set('priceMin', query.priceMin);
  if (query.priceMax !== null) params = params.set('priceMax', query.priceMax);
  for (const a of query.attr) params = params.append('attr', a);
  for (const b of query.brand) params = params.append('brand', b);
  if (query.inStock) params = params.set('inStock', true);
  if (query.onSale) params = params.set('onSale', true);
  if (sort.key !== 'recommended') params = params.set('sort', sort.sort);
  if (sort.dir) params = params.set('dir', sort.dir);
  return params;
}
