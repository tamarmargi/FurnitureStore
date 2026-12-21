import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { catchError, map, Observable, of, throwError } from 'rxjs';
import { ApiError } from '../core/api-error';
import { CategoryNode } from '../models/category.model';

@Injectable({ providedIn: 'root' })
export class CategoriesApiService {
  private readonly http = inject(HttpClient);

  /** מחזיר את עץ הקטגוריות המוצגות, עם "החל מ" לכל קטגוריה. */
  getTree(): Observable<CategoryNode[]> {
    return this.http.get<CategoryNode[]>('/api/categories/tree');
  }

  /**
   * הנתיב הנוכחי של קטגוריה שהכתובת שלה השתנתה או שנמחקה (D36), למשל "bedroom/beds"; null כשאין הפניה (404).
   * שגיאה אחרת נזרקת הלאה.
   */
  getRedirect(path: string): Observable<string | null> {
    return this.http
      .get<{ path: string }>('/api/categories/redirect', { params: { path } })
      .pipe(
        map((r) => r.path),
        catchError((error: unknown) =>
          error instanceof ApiError && error.status === 404 ? of(null) : throwError(() => error),
        ),
      );
  }
}
