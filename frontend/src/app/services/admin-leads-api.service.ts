import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { Paged } from '../models/admin-common.model';
import { AdminLead, AdminLeadListItem, AdminLeadQuery, UpdateLeadRequest } from '../models/admin-lead.model';

/** Leads in the admin area (F31, D66). */
@Injectable({ providedIn: 'root' })
export class AdminLeadsApiService {
  private readonly http = inject(HttpClient);
  private readonly base = '/api/admin/leads';

  /** עמוד של פניות, החדשות קודם, לפי סטטוס, סוג וחיפוש (טלפון או שם). */
  list(query: AdminLeadQuery): Observable<Paged<AdminLeadListItem>> {
    let params = new HttpParams();
    if (query.status) params = params.set('status', query.status);
    if (query.type) params = params.set('type', query.type);
    if (query.spam !== null && query.spam !== undefined) params = params.set('spam', query.spam);
    if (query.q) params = params.set('q', query.q);
    if (query.page && query.page > 1) params = params.set('page', query.page);
    if (query.pageSize) params = params.set('pageSize', query.pageSize);
    return this.http.get<Paged<AdminLeadListItem>>(this.base, { params });
  }

  /** פנייה מלאה עם ההיסטוריה. */
  get(id: number): Observable<AdminLead> {
    return this.http.get<AdminLead>(`${this.base}/${id}`);
  }

  /** שומר סטטוס, ספאם והערה. 409 עם current. */
  update(id: number, request: UpdateLeadRequest): Observable<AdminLead> {
    return this.http.put<AdminLead>(`${this.base}/${id}`, request);
  }

  /** מוחק פנייה. 409 עם current. */
  delete(id: number, rowVersion: string): Observable<void> {
    return this.http.delete<void>(`${this.base}/${id}`, { params: { rowVersion } });
  }
}
