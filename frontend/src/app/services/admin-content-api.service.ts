import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import {
  AdminBanner,
  AdminContentPage,
  AdminContentPageSummary,
  SaveBannerRequest,
  StoreDetails,
  TopBar,
  UpdateContentPageRequest,
  UpdateStoreDetailsRequest,
  UpdateTopBarRequest,
} from '../models/admin-content.model';

/** The site's content (T-46 server, D35): store details, the top bar, banners and the five content pages. */
@Injectable({ providedIn: 'root' })
export class AdminContentApiService {
  private readonly http = inject(HttpClient);
  private readonly base = '/api/admin/content';

  /** פרטי החנות. */
  getStoreDetails(): Observable<StoreDetails> {
    return this.http.get<StoreDetails>(`${this.base}/store-details`);
  }

  /** שומר את פרטי החנות. 409 עם current. */
  updateStoreDetails(request: UpdateStoreDetailsRequest): Observable<StoreDetails> {
    return this.http.put<StoreDetails>(`${this.base}/store-details`, request);
  }

  /** הודעות הפס העליון. */
  getTopBar(): Observable<TopBar> {
    return this.http.get<TopBar>(`${this.base}/top-bar`);
  }

  /** שומר את כל הודעות הפס העליון לפי הסדר. 409 עם current. */
  updateTopBar(request: UpdateTopBarRequest): Observable<TopBar> {
    return this.http.put<TopBar>(`${this.base}/top-bar`, request);
  }

  /** כל הבאנרים לפי סדר ההצגה. */
  listBanners(): Observable<AdminBanner[]> {
    return this.http.get<AdminBanner[]>(`${this.base}/banners`);
  }

  /** באנר אחד. */
  getBanner(id: number): Observable<AdminBanner> {
    return this.http.get<AdminBanner>(`${this.base}/banners/${id}`);
  }

  /** יוצר באנר. */
  createBanner(request: SaveBannerRequest): Observable<AdminBanner> {
    return this.http.post<AdminBanner>(`${this.base}/banners`, request);
  }

  /** שומר באנר. 409 עם current. */
  updateBanner(id: number, request: SaveBannerRequest): Observable<AdminBanner> {
    return this.http.put<AdminBanner>(`${this.base}/banners/${id}`, request);
  }

  /** מוחק באנר. 409 עם current כשהשתנה בינתיים. */
  deleteBanner(id: number, rowVersion: string): Observable<void> {
    return this.http.delete<void>(`${this.base}/banners/${id}`, { params: { rowVersion } });
  }

  /** חמשת עמודי התוכן, ולכל אחד אם הוא עדיין ריק. */
  listPages(): Observable<AdminContentPageSummary[]> {
    return this.http.get<AdminContentPageSummary[]>(`${this.base}/pages`);
  }

  /** עמוד תוכן לעריכה. */
  getPage(slug: string): Observable<AdminContentPage> {
    return this.http.get<AdminContentPage>(`${this.base}/pages/${encodeURIComponent(slug)}`);
  }

  /** שומר עמוד תוכן (השרת מסנן את ה-HTML). 409 עם current. */
  updatePage(slug: string, request: UpdateContentPageRequest): Observable<AdminContentPage> {
    return this.http.put<AdminContentPage>(`${this.base}/pages/${encodeURIComponent(slug)}`, request);
  }
}
