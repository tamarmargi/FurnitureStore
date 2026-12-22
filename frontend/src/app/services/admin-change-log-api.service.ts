import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { ChangeLogEntry, ChangeLogQuery } from '../models/admin-change-log.model';
import { Paged } from '../models/admin-common.model';

/** The admin change log (R7, D70). */
@Injectable({ providedIn: 'root' })
export class AdminChangeLogApiService {
  private readonly http = inject(HttpClient);

  /** עמוד של היומן, מהחדש לישן, לפי סוג, שם וטווח תאריכים. */
  list(query: ChangeLogQuery): Observable<Paged<ChangeLogEntry>> {
    let params = new HttpParams();
    if (query.type) params = params.set('type', query.type);
    if (query.q) params = params.set('q', query.q);
    if (query.from) params = params.set('from', query.from);
    if (query.to) params = params.set('to', query.to);
    if (query.page && query.page > 1) params = params.set('page', query.page);
    if (query.pageSize) params = params.set('pageSize', query.pageSize);
    return this.http.get<Paged<ChangeLogEntry>>('/api/admin/change-log', { params });
  }
}
