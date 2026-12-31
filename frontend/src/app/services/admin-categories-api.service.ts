import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { map, Observable } from 'rxjs';
import {
  AdminCategory,
  CategoryAttributes,
  SaveCategoryAttributesRequest,
  SaveCategoryRequest,
} from '../models/admin-category.model';
import { AdminCategoryNode } from '../models/admin-product.model';

/** The admin category tree and category management (T-43 server, D36). */
@Injectable({ providedIn: 'root' })
export class AdminCategoriesApiService {
  private readonly http = inject(HttpClient);

  /** כל עץ הקטגוריות, כולל מוסתרות. */
  tree(): Observable<AdminCategoryNode[]> {
    return this.http.get<AdminCategoryNode[]>('/api/admin/categories');
  }

  /** קטגוריה לעריכה. */
  get(id: number): Observable<AdminCategory> {
    return this.http.get<AdminCategory>(`/api/admin/categories/${id}`);
  }

  /** כתובת מוצעת מהשם, שעוד לא תפוסה אצל אותו אב. */
  suggestSlug(name: string, parentId: number | null, excludeId: number | null): Observable<string> {
    let params = new HttpParams().set('name', name);
    if (parentId !== null) params = params.set('parentId', parentId);
    if (excludeId !== null) params = params.set('excludeId', excludeId);
    return this.http
      .get<{ slug: string }>('/api/admin/categories/slug', { params })
      .pipe(map((r) => r.slug));
  }

  /** יוצר קטגוריה. 422 כשהעומק עובר 3 או שהכתובת תפוסה. */
  create(request: SaveCategoryRequest): Observable<AdminCategory> {
    return this.http.post<AdminCategory>('/api/admin/categories', request);
  }

  /** שומר קטגוריה (גם העברה לאב אחר ושינוי כתובת). 409 עם current כשהשתנתה בינתיים. */
  update(id: number, request: SaveCategoryRequest): Observable<AdminCategory> {
    return this.http.put<AdminCategory>(`/api/admin/categories/${id}`, request);
  }

  /** מוחק קטגוריה; היעד חובה כשיש בה מוצרים, תתי-קטגוריות או קופונים (הם עוברים אליו). */
  delete(id: number, rowVersion: string, targetCategoryId: number | null): Observable<void> {
    let params = new HttpParams().set('rowVersion', rowVersion);
    if (targetCategoryId !== null) params = params.set('targetCategoryId', targetCategoryId);
    return this.http.delete<void>(`/api/admin/categories/${id}`, { params });
  }

  /** סדר חדש לתתי-הקטגוריות של אב אחד; מחזיר את העץ. 409 עם העץ העדכני כשהרשימה לא תואמת. */
  reorder(parentId: number | null, ids: number[]): Observable<AdminCategoryNode[]> {
    return this.http.put<AdminCategoryNode[]>('/api/admin/categories/order', { parentId, ids });
  }

  /** המאפיינים של קטגוריה: מהאבות (לקריאה בלבד) ושלה. */
  attributes(id: number): Observable<CategoryAttributes> {
    return this.http.get<CategoryAttributes>(`/api/admin/categories/${id}/attributes`);
  }

  /** שומר את כל המאפיינים של הקטגוריה, לפי הסדר. */
  saveAttributes(id: number, request: SaveCategoryAttributesRequest): Observable<CategoryAttributes> {
    return this.http.put<CategoryAttributes>(`/api/admin/categories/${id}/attributes`, request);
  }
}
