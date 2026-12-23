import { DOCUMENT } from '@angular/common';
import { afterNextRender, ChangeDetectionStrategy, Component, inject, Injector, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Router } from '@angular/router';
import { catchError, map, Observable, of, Subject, switchMap } from 'rxjs';
import { ApiError } from '../../../../../core/api-error';
import { AuthService } from '../../../../../core/auth.service';
import { SITE_LINKS } from '../../../../../core/layout/site-links';
import { ToastService } from '../../../../../core/toast/toast.service';
import { AdminUser } from '../../../../../models/admin-user.model';
import { AdminUsersApiService } from '../../../../../services/admin-users-api.service';
import { errorMessage } from '../../../admin-forms';
import { formatDateTime } from '../../../orders/order-labels';
import { ConfirmService } from '../../../../../shared/confirm/confirm.service';

/** A simple email check before sending (the server checks it fully). */
const EMAIL = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;

/** A field of the add form. */
export type NewAdminField = 'name' | 'email';

/** מצב המנהל במילים: ממתין לקביעת סיסמה, נעול עד שעה מסוימת, או פעיל. */
export function userState(user: AdminUser, now = new Date()): { label: string; warn: boolean } {
  if (user.lockedOutUntil && new Date(user.lockedOutUntil) > now) {
    return { label: `נעול עד ${formatDateTime(user.lockedOutUntil)}`, warn: true };
  }
  if (!user.hasPassword) return { label: 'ממתין לקביעת סיסמה', warn: true };
  return { label: 'פעיל', warn: false };
}

/** בדיקות לפני שליחה: שם (2 עד 100 תווים) ומייל. מחזיר את הבעיה הראשונה והשדה שלה, או null. */
export function checkNewAdmin(name: string, email: string): { field: NewAdminField; message: string } | null {
  if (name.trim().length < 2) return { field: 'name', message: 'יש להזין שם.' };
  if (name.trim().length > 100) return { field: 'name', message: 'השם ארוך מדי.' };
  if (!EMAIL.test(email.trim())) return { field: 'email', message: 'כתובת המייל לא תקינה.' };
  return null;
}

/** השדה בטופס שהשרת מצביע עליו (FullName או Email), או null לשגיאה שאינה של שדה (403, רשת, שרת). */
export function serverField(error: unknown): NewAdminField | null {
  if (!(error instanceof ApiError)) return null;
  const keys = Object.keys(error.errors).map((k) => k.toLowerCase());
  if (keys.includes('fullname')) return 'name';
  if (keys.includes('email')) return 'email';
  return null;
}

/**
 * The admin users, /admin/users (T-48 client, F33, D42, D67): a short form at the top adds an admin by name and email
 * (a new account, or an existing customer gets admin rights) and emails them a link to set a password; the list shows
 * each admin with their state — waiting for a password (with "send the invite again", which only resends and never
 * gives rights back), locked after wrong passwords, or active. "Unlock and sign out" clears a lockout and signs them
 * out on every device (not offered before a password is set: it would cancel the invite link); on her own row it
 * says she is signed out too, and then signs her out at once. Removing takes away admin rights only (the account stays
 * a customer); she cannot remove herself, so the last admin always stays. Each action asks first.
 */
@Component({
  selector: 'app-users-page',
  templateUrl: './users-page.html',
  styleUrls: ['../../../coupons/components/coupons-page/coupons-page.scss', './users-page.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class UsersPage {
  private readonly api = inject(AdminUsersApiService);
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly toast = inject(ToastService);
  private readonly document = inject(DOCUMENT);
  private readonly confirmer = inject(ConfirmService);
  private readonly injector = inject(Injector);
  private readonly loads = new Subject<void>();
  protected readonly formatDateTime = formatDateTime;
  protected readonly userState = userState;

  protected readonly users = signal<AdminUser[] | null>(null);
  protected readonly failed = signal(false);
  protected readonly name = signal('');
  protected readonly email = signal('');
  protected readonly adding = signal(false);
  protected readonly formError = signal<{ field: NewAdminField | null; message: string } | null>(null);
  /** The admin whose action is running (one at a time). */
  protected readonly busy = signal<number | null>(null);
  protected readonly actionError = signal<string | null>(null);

  /** טוען את המנהלים; טעינה חדשה מבטלת טעינה קודמת שעוד לא חזרה. */
  constructor() {
    this.loads
      .pipe(
        switchMap(() =>
          this.api.list().pipe(
            map((users) => ({ users })),
            catchError(() => of(null)),
          ),
        ),
        takeUntilDestroyed(),
      )
      .subscribe((result) => {
        if (result) this.users.set(result.users);
        else this.failed.set(true);
      });
    this.load();
  }

  /** טוען (או טוען שוב) את הרשימה. */
  protected load(): void {
    this.failed.set(false);
    this.loads.next();
  }

  /** שינוי בשדה בטופס: שגיאה שסימנה את השדה הזה נמחקת. */
  protected edit(field: NewAdminField, value: string): void {
    (field === 'name' ? this.name : this.email).set(value);
    if (this.formError()?.field === field) this.formError.set(null);
  }

  /** מוסיף מנהל אחרי בדיקה ושולח לו מייל הזמנה; מייל של מנהל שממתין לסיסמה רק שולח את ההזמנה שוב. */
  protected add(): void {
    if (this.adding()) return;
    const problem = checkNewAdmin(this.name(), this.email());
    if (problem) {
      this.formError.set(problem);
      this.focus(`new-admin-${problem.field}`);
      return;
    }
    const existing = new Set((this.users() ?? []).map((u) => u.id));
    this.adding.set(true);
    this.formError.set(null);
    this.api.add({ fullName: this.name().trim(), email: this.email().trim() }).subscribe({
      next: (user) => {
        this.adding.set(false);
        this.name.set('');
        this.email.set('');
        this.toast.show(
          existing.has(user.id)
            ? `${user.fullName} כבר ברשימה. נשלח שוב מייל לקביעת סיסמה.`
            : `${user.fullName} נוסף/ה. נשלח מייל לקביעת סיסמה.`,
        );
        this.load();
        this.focus('new-admin-name');
      },
      error: (e: unknown) => {
        this.adding.set(false);
        const field = serverField(e);
        this.formError.set({ field, message: errorMessage(e, 'ההוספה נכשלה.') });
        this.focus(field ? `new-admin-${field}` : 'new-admin-name');
      },
    });
  }

  /** שולח שוב את מייל ההזמנה למנהל שעוד לא קבע סיסמה (בלי להעניק הרשאה מחדש). */
  protected resend(user: AdminUser): void {
    this.run(user, () => this.api.resendInvite(user.id), () => this.toast.show(`נשלח שוב מייל לקביעת סיסמה ל-${user.fullName}.`));
  }

  /** מבטל נעילה ומנתק מכל המכשירים, אחרי אישור; בשורה שלה — מנתק אותה ומעביר להתחברות. */
  protected async unlock(user: AdminUser): Promise<void> {
    const question = user.isCurrentUser
      ? 'לנתק אותך מכל המכשירים, כולל המסך הזה? אחר כך תתחברי שוב עם סיסמה וקוד.'
      : `לבטל את הנעילה ולנתק את ${user.fullName} מכל המכשירים? הכניסה הבאה תהיה עם סיסמה וקוד.`;
    if (!(await this.confirmer.ask(question, { confirmLabel: user.isCurrentUser ? 'ניתוק' : 'ביטול נעילה וניתוק' }))) return;
    this.run(user, () => this.api.unlock(user.id), () => {
      if (user.isCurrentUser) this.signOutHere();
      else this.toast.show(`הנעילה בוטלה ו${user.fullName} נותק/ה מכל המכשירים.`);
    });
  }

  /** מסיר הרשאת ניהול אחרי אישור (החשבון נשאר כלקוח). */
  protected async remove(user: AdminUser): Promise<void> {
    const sure = await this.confirmer.ask(`להסיר את הרשאת הניהול של ${user.fullName}? החשבון יישאר כחשבון לקוח.`,
      { confirmLabel: 'הסרת ההרשאה', danger: true });
    if (!sure) return;
    this.run(user, () => this.api.remove(user.id), () => this.toast.show(`ההרשאה של ${user.fullName} הוסרה.`));
  }

  /** מריץ פעולה אחת בכל פעם על מנהל (הבקשה נוצרת רק אם אין פעולה שרצה), ואחריה (גם בכישלון) מרענן את הרשימה. */
  private run(user: AdminUser, call: () => Observable<unknown>, done: () => void): void {
    if (this.busy() !== null) return;
    this.busy.set(user.id);
    this.actionError.set(null);
    call().subscribe({
      next: () => {
        this.busy.set(null);
        done();
        this.load();
      },
      error: (e: unknown) => {
        this.busy.set(null);
        this.actionError.set(errorMessage(e, 'הפעולה נכשלה.'));
        this.load();
      },
    });
  }

  /** אחרי שניתקה את עצמה: מתנתקת גם כאן מיד ועוברת להתחברות (ובחזרה למסך הזה). */
  private signOutHere(): void {
    const login = () =>
      void this.router.navigate([SITE_LINKS.login], { queryParams: { returnUrl: this.router.url }, replaceUrl: true });
    this.auth.signOut().subscribe({ next: login, error: login });
  }

  /** מעביר את הפוקוס לשדה אחרי שהתצוגה התעדכנה (אחרי שהטופס כבר לא נעול). */
  private focus(id: string): void {
    afterNextRender(() => this.document.getElementById(id)?.focus(), { injector: this.injector });
  }
}
