import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { AdminCategoryNode } from '../models/admin-product.model';

/** The admin category tree (T-43 server): every category, also hidden ones, with product counts. */
@Injectable({ providedIn: 'root' })
export class AdminCategoriesApiService {
  private readonly http = inject(HttpClient);

  /** כל עץ הקטגוריות, כולל מוסתרות. */
  tree(): Observable<AdminCategoryNode[]> {
    return this.http.get<AdminCategoryNode[]>('/api/admin/categories');
  }
}
