import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { map, Observable } from 'rxjs';
import {
  AdminProduct,
  ProductFormAttribute,
  ProductHistoryEntry,
  SaveProductRequest,
  UploadedImage,
  VariantCombination,
} from '../models/admin-product-edit.model';

/** The product edit form's server calls (T-42 server, D39, D40). */
@Injectable({ providedIn: 'root' })
export class AdminProductEditApiService {
  private readonly http = inject(HttpClient);

  /** מוצר לטופס העריכה. */
  get(id: number): Observable<AdminProduct> {
    return this.http.get<AdminProduct>(`/api/admin/products/${id}`);
  }

  /** יוצר מוצר (טיוטה או מפורסם). */
  create(request: SaveProductRequest): Observable<AdminProduct> {
    return this.http.post<AdminProduct>('/api/admin/products', request);
  }

  /** שומר את כל הטופס. 409 עם current כשהמוצר השתנה בינתיים, 422 כששדה חובה לפרסום חסר. */
  update(id: number, request: SaveProductRequest): Observable<AdminProduct> {
    return this.http.put<AdminProduct>(`/api/admin/products/${id}`, request);
  }

  /** מוחק מוצר לצמיתות. */
  delete(id: number, rowVersion: string): Observable<void> {
    return this.http.delete<void>(`/api/admin/products/${id}`, { params: { rowVersion } });
  }

  /** משכפל לטיוטה חדשה ומחזיר את העותק. */
  duplicate(id: number): Observable<AdminProduct> {
    return this.http.post<AdminProduct>(`/api/admin/products/${id}/duplicate`, {});
  }

  /** יומן השינויים של 90 הימים האחרונים. */
  history(id: number): Observable<ProductHistoryEntry[]> {
    return this.http.get<ProductHistoryEntry[]>(`/api/admin/products/${id}/history`);
  }

  /** משחזר גרסה מהיומן (הכול חוץ ממלאי וסטטוס). */
  restore(id: number, entryId: number, rowVersion: string): Observable<AdminProduct> {
    return this.http.post<AdminProduct>(`/api/admin/products/${id}/history/${entryId}/restore`, { rowVersion });
  }

  /** כתובת מוצעת מהשם, שעוד לא תפוסה. */
  suggestSlug(name: string, excludeId: number | null): Observable<string> {
    let params = new HttpParams().set('name', name);
    if (excludeId !== null) params = params.set('excludeId', excludeId);
    return this.http
      .get<{ slug: string }>('/api/admin/products/slug', { params })
      .pipe(map((r) => r.slug));
  }

  /** "צור את כל השילובים": כל הצירופים של הערכים שנבחרו, עם מק"ט מוצע. */
  combinations(
    sku: string,
    attributes: { attributeId: number; optionIds: number[] }[],
  ): Observable<VariantCombination[]> {
    return this.http.post<VariantCombination[]>('/api/admin/products/variant-combinations', { sku, attributes });
  }

  /** שדות הטופס לפי הקטגוריות (הראשונה = הראשית): מאפייני מידע, וריאציה ואפשרויות מחיר. */
  formFields(categoryIds: number[]): Observable<ProductFormAttribute[]> {
    let params = new HttpParams();
    for (const id of categoryIds) params = params.append('categoryId', id);
    return this.http
      .get<{ attributes: ProductFormAttribute[] }>('/api/admin/attributes/product-form', { params })
      .pipe(map((r) => r.attributes));
  }

  /** מעלה תמונות למוצרים; מחזיר כתובת לכל תמונה לפי הסדר. */
  uploadImages(files: File[]): Observable<UploadedImage[]> {
    const body = new FormData();
    for (const file of files) body.append('files', file, file.name);
    return this.http.post<UploadedImage[]>('/api/admin/images', body, { params: { folder: 'products' } });
  }
}
