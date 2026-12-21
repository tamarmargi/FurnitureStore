import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import {
  AdminAttribute,
  AdminAttributeListItem,
  SaveAttributeRequest,
} from '../models/admin-category.model';

/** The attribute library (T-49 server, D37). */
@Injectable({ providedIn: 'root' })
export class AdminAttributesApiService {
  private readonly http = inject(HttpClient);

  /** כל המאפיינים בספרייה, עם מספר הערכים, הקטגוריות והמוצרים. */
  list(): Observable<AdminAttributeListItem[]> {
    return this.http.get<AdminAttributeListItem[]>('/api/admin/attributes');
  }

  /** מאפיין עם הערכים שלו. */
  get(id: number): Observable<AdminAttribute> {
    return this.http.get<AdminAttribute>(`/api/admin/attributes/${id}`);
  }

  /** יוצר מאפיין עם הערכים שלו. 422 כשהקוד תפוס. */
  create(request: SaveAttributeRequest): Observable<AdminAttribute> {
    return this.http.post<AdminAttribute>('/api/admin/attributes', request);
  }

  /** שומר מאפיין וכל הערכים שלו (ערך שלא נשלח נמחק, אם אף מוצר לא משתמש בו). 409 עם current, 422 כשאסור. */
  update(id: number, request: SaveAttributeRequest): Observable<AdminAttribute> {
    return this.http.put<AdminAttribute>(`/api/admin/attributes/${id}`, request);
  }

  /** מוחק מאפיין שאף מוצר לא משתמש בו. 422 כשהוא בשימוש. */
  delete(id: number, rowVersion: string): Observable<void> {
    return this.http.delete<void>(`/api/admin/attributes/${id}`, { params: { rowVersion } });
  }
}
