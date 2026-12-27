import { HttpClient, HttpContext } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { map, Observable } from 'rxjs';
import { SKIP_LOADING } from '../core/loading.interceptor';
import {
  ConfirmEmailChangeRequest,
  LoginRequest,
  LoginResponse,
  RegisterRequest,
  ResetPasswordRequest,
  SaveAddressRequest,
  UpdateProfileRequest,
} from '../models/account.model';
import { AccountProfile } from '../models/order.model';
import { CurrentUser } from '../models/user.model';

/** The account API (F19–F21, D21, D43, D44): sign-in, registration, password reset and the account area. */
@Injectable({ providedIn: 'root' })
export class AccountApiService {
  private readonly http = inject(HttpClient);

  /** מחזיר את המשתמש המחובר. כשאין התחברות השרת עונה 401. */
  me(): Observable<CurrentUser> {
    return this.http.get<CurrentUser>('/api/account/me', {
      context: new HttpContext().set(SKIP_LOADING, true),
    });
  }

  /** התחברות. מחזיר משתמש, או requiresTwoFactor כשנשלח קוד למנהלת. 401 עם requiresBotCheck כשצריך את Turnstile. */
  login(request: LoginRequest): Observable<LoginResponse> {
    return this.http.post<LoginResponse>('/api/account/login', request);
  }

  /** השלב השני של התחברות מנהלת: הקוד מהמייל. 401 לקוד שגוי או שפג. */
  verifyCode(code: string, rememberMe: boolean): Observable<CurrentUser> {
    return this.http.post<CurrentUser>('/api/account/login/two-factor', { code, rememberMe });
  }

  /** הרשמה ומחובר מיד. 409 כשהמייל כבר רשום. */
  register(request: RegisterRequest): Observable<CurrentUser> {
    return this.http.post<CurrentUser>('/api/account/register', request);
  }

  /** התנתקות (204 גם כשלא היה מחובר). */
  logout(): Observable<void> {
    return this.http.post('/api/account/logout', null).pipe(map(() => undefined));
  }

  /** בקשה לקישור איפוס סיסמה. תמיד 202, גם כשהמייל לא רשום (לא מגלים מי רשום). */
  forgotPassword(email: string): Observable<void> {
    return this.http.post('/api/account/forgot-password', { email }).pipe(map(() => undefined));
  }

  /** סיסמה חדשה לפי הקישור מהמייל. 400 לקישור לא תקין או שפג. */
  resetPassword(request: ResetPasswordRequest): Observable<void> {
    return this.http.post('/api/account/reset-password', request).pipe(map(() => undefined));
  }

  /** הפרטים והכתובת השמורה של הלקוח המחובר (D44). 401 כשאין התחברות. */
  profile(): Observable<AccountProfile> {
    return this.http.get<AccountProfile>('/api/account/profile', {
      context: new HttpContext().set(SKIP_LOADING, true),
    });
  }

  /** עדכון שם וטלפון; מחזיר את הפרטים המעודכנים. */
  updateProfile(request: UpdateProfileRequest): Observable<AccountProfile> {
    return this.http.put<AccountProfile>('/api/account/profile', request);
  }

  /** שמירת הכתובת להובלה; מחזיר את הפרטים המעודכנים. */
  saveAddress(request: SaveAddressRequest): Observable<AccountProfile> {
    return this.http.put<AccountProfile>('/api/account/address', request);
  }

  /** מחיקת הכתובת השמורה; מחזיר את הפרטים המעודכנים. */
  deleteAddress(): Observable<AccountProfile> {
    return this.http.delete<AccountProfile>('/api/account/address');
  }

  /** בקשה להחלפת המייל: קישור אישור נשלח לכתובת החדשה. 409 כשהיא תפוסה, 403 לחשבון ניהול, 429 אחרי 3 בשעה. */
  requestEmailChange(newEmail: string): Observable<void> {
    return this.http.post('/api/account/email-change', { newEmail }).pipe(map(() => undefined));
  }

  /**
   * מחיקת החשבון עם הסיסמה (D81). 204 והשרת כבר ניתק את העוגייה; 400 לסיסמה שגויה, 409 כשיש הזמנה בתהליך, 403 לחשבון
   * ניהול, 429 כשהחשבון ננעל.
   */
  deleteAccount(password: string): Observable<void> {
    return this.http.post('/api/account/delete', { password }).pipe(map(() => undefined));
  }

  /** אישור החלפת המייל מהקישור. אחרי האישור נכנסים מחדש עם המייל החדש. */
  confirmEmailChange(request: ConfirmEmailChangeRequest): Observable<void> {
    return this.http.post('/api/account/email-change/confirm', request).pipe(map(() => undefined));
  }
}
