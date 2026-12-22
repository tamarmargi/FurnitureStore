import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { AddAdminUserRequest, AdminUser } from '../models/admin-user.model';

/** The store's admin users (T-48 server, D42). */
@Injectable({ providedIn: 'root' })
export class AdminUsersApiService {
  private readonly http = inject(HttpClient);
  private readonly base = '/api/admin/users';

  /** כל המנהלים. */
  list(): Observable<AdminUser[]> {
    return this.http.get<AdminUser[]>(this.base);
  }

  /** מוסיף מנהל ושולח לו מייל לקביעת סיסמה (למייל של מנהל שעוד לא קבע סיסמה — שולח שוב). 422 כשהמייל כבר של מנהל. */
  add(request: AddAdminUserRequest): Observable<AdminUser> {
    return this.http.post<AdminUser>(this.base, request);
  }

  /** מסיר את הרשאת הניהול (החשבון נשאר כלקוח). 422 להסרה עצמית או של המנהל האחרון. */
  remove(id: number): Observable<void> {
    return this.http.delete<void>(`${this.base}/${id}`);
  }

  /** שולח שוב את מייל ההזמנה למנהל שעוד לא קבע סיסמה, בלי להעניק הרשאה. 404 כשהוא כבר לא מנהל, 422 כשיש לו סיסמה. */
  resendInvite(id: number): Observable<AdminUser> {
    return this.http.post<AdminUser>(`${this.base}/${id}/invite`, null);
  }

  /** מבטל נעילה ומנתק מכל המכשירים. */
  unlock(id: number): Observable<AdminUser> {
    return this.http.post<AdminUser>(`${this.base}/${id}/unlock`, null);
  }
}
