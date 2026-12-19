import { HttpClient, HttpContext } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { SKIP_LOADING } from '../core/loading.interceptor';
import { CurrentUser } from '../models/user.model';

@Injectable({ providedIn: 'root' })
export class AccountApiService {
  private readonly http = inject(HttpClient);

  /** מחזיר את המשתמש המחובר. כשאין התחברות השרת עונה 401. */
  me(): Observable<CurrentUser> {
    return this.http.get<CurrentUser>('/api/account/me', {
      context: new HttpContext().set(SKIP_LOADING, true),
    });
  }
}
