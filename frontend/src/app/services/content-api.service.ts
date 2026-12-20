import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { Banner, ContentPage, SiteInfo } from '../models/site.model';

@Injectable({ providedIn: 'root' })
export class ContentApiService {
  private readonly http = inject(HttpClient);

  /** מחזיר את פרטי החנות וההודעות בפס העליון (GET /api/site). */
  getSite(): Observable<SiteInfo> {
    return this.http.get<SiteInfo>('/api/site');
  }

  /** מחזיר את הבאנרים שמוצגים עכשיו בדף הבית, לפי הסדר. */
  getBanners(): Observable<Banner[]> {
    return this.http.get<Banner[]>('/api/banners');
  }

  /** מחזיר עמוד תוכן לפי ה-Slug. 404 כשאין כזה או שהוא עוד ריק. */
  getPage(slug: string): Observable<ContentPage> {
    return this.http.get<ContentPage>(`/api/pages/${encodeURIComponent(slug)}`);
  }
}
