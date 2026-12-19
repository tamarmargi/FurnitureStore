import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { SiteInfo } from '../models/site.model';

@Injectable({ providedIn: 'root' })
export class ContentApiService {
  private readonly http = inject(HttpClient);

  /** מחזיר את פרטי החנות וההודעות בפס העליון (GET /api/site). */
  getSite(): Observable<SiteInfo> {
    return this.http.get<SiteInfo>('/api/site');
  }
}
