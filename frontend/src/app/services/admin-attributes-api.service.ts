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
}
