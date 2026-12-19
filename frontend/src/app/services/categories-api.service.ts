import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { CategoryNode } from '../models/category.model';

@Injectable({ providedIn: 'root' })
export class CategoriesApiService {
  private readonly http = inject(HttpClient);

  /** מחזיר את עץ הקטגוריות המוצגות, עם "החל מ" לכל קטגוריה. */
  getTree(): Observable<CategoryNode[]> {
    return this.http.get<CategoryNode[]>('/api/categories/tree');
  }
}
