import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { UploadedImage } from '../models/admin-product-edit.model';

/** The folders images are uploaded to (D40). */
export type ImageFolder = 'products' | 'banners' | 'categories' | 'showroom' | 'swatches';

/** Image upload (T-53 server, D40): JPEG, PNG or WebP, up to 10 files of up to 20 MB; resized on the server. */
@Injectable({ providedIn: 'root' })
export class AdminImagesApiService {
  private readonly http = inject(HttpClient);

  /** מעלה תמונות לתיקייה; מחזיר כתובת לכל תמונה לפי הסדר. */
  upload(files: File[], folder: ImageFolder): Observable<UploadedImage[]> {
    const body = new FormData();
    for (const file of files) body.append('files', file, file.name);
    return this.http.post<UploadedImage[]>('/api/admin/images', body, { params: { folder } });
  }
}
