import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { map, Observable } from 'rxjs';
import { CreateLeadRequest } from '../models/lead.model';

/** The leads API (T-24): questions, quote requests and contact messages from the site. */
@Injectable({ providedIn: 'root' })
export class LeadsApiService {
  private readonly http = inject(HttpClient);

  /** שולח פנייה. 202 כשנשמרה; 400 עם שגיאות לפי שדה; 429 כשנשלחו יותר מדי פניות מאותה כתובת. */
  create(request: CreateLeadRequest): Observable<void> {
    return this.http.post('/api/leads', request).pipe(map(() => undefined));
  }
}
