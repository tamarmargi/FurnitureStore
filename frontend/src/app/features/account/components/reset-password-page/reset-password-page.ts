import { afterNextRender, ChangeDetectionStrategy, Component, ElementRef, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { SITE_LINKS } from '../../../../core/layout/site-links';
import { AccountApiService } from '../../../../services/account-api.service';
import { fieldError, serverErrorsOf } from '../../../../shared/form-errors';
import { PASSWORD_MESSAGES, PASSWORD_VALIDATORS } from '../register-form/register-form';
import { PASSWORD_MIN_LENGTH } from '../../../../models/account.model';

/**
 * A new password from the emailed link, /account/reset-password?uid=…&token=… (D21, D56): the same password rule as
 * registration, typed twice. A link that is broken or expired says so and offers a new one. Also how a new admin
 * sets her first password (D42).
 */
@Component({
  selector: 'app-reset-password-page',
  imports: [ReactiveFormsModule, RouterLink],
  template: `
    <div class="container page">
      <div class="card">
        <h1>בחירת סיסמה חדשה</h1>
        @if (!link) {
          <p class="form-error" role="alert">הקישור אינו שלם. פתחו אותו שוב מהמייל, או בקשו קישור חדש.</p>
          <a class="link" [routerLink]="links.forgotPassword">לבקשת קישור חדש</a>
        } @else if (done()) {
          <p class="done" role="status">הסיסמה עודכנה. אפשר להתחבר עם הסיסמה החדשה.</p>
          <a class="btn btn-primary go" [routerLink]="links.login">להתחברות</a>
        } @else {
          <form class="form" [formGroup]="form" (ngSubmit)="submit()" novalidate>
            <div class="field">
              <label for="reset-password">סיסמה חדשה</label>
              <input
                id="reset-password"
                formControlName="password"
                type="password"
                autocomplete="new-password"
                dir="ltr"
                maxlength="100"
                aria-required="true"
                [attr.aria-invalid]="errorOf('password') ? 'true' : null"
                [attr.aria-describedby]="
                  errorOf('password') ? 'reset-hint reset-password-error' : 'reset-hint'
                "
              />
              <p class="hint" id="reset-hint">לפחות {{ minLength }} תווים, עם ספרה אחת לפחות.</p>
              @if (errorOf('password'); as e) {
                <p class="error" id="reset-password-error">{{ e }}</p>
              }
            </div>
            <div class="field">
              <label for="reset-confirm">הסיסמה שוב</label>
              <input
                id="reset-confirm"
                formControlName="confirm"
                type="password"
                autocomplete="new-password"
                dir="ltr"
                maxlength="100"
                aria-required="true"
                [attr.aria-invalid]="errorOf('confirm') ? 'true' : null"
                [attr.aria-describedby]="errorOf('confirm') ? 'reset-confirm-error' : null"
              />
              @if (errorOf('confirm'); as e) {
                <p class="error" id="reset-confirm-error">{{ e }}</p>
              }
            </div>
            @if (formError(); as e) {
              <p class="form-error" role="alert">{{ e }}</p>
              @if (linkExpired()) {
                <a class="link" [routerLink]="links.forgotPassword">לבקשת קישור חדש</a>
              }
            }
            <button type="submit" class="btn btn-primary go" [disabled]="sending()">
              {{ sending() ? 'שומר…' : 'שמירת הסיסמה' }}
            </button>
          </form>
        }
      </div>
    </div>
  `,
  styleUrls: ['../../account-forms.scss', '../account-page-layout.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ResetPasswordPage {
  private readonly api = inject(AccountApiService);

  protected readonly links = SITE_LINKS;
  protected readonly minLength = PASSWORD_MIN_LENGTH;
  /** The user id and token from the link; null when the link is incomplete. */
  protected readonly link = readLink(inject(ActivatedRoute).snapshot.queryParamMap);
  protected readonly submitted = signal(false);
  protected readonly sending = signal(false);
  protected readonly done = signal(false);
  protected readonly formError = signal<string | null>(null);
  protected readonly linkExpired = signal(false);
  protected readonly serverErrors = signal<Record<string, string>>({});
  protected readonly form = inject(FormBuilder).nonNullable.group({
    password: ['', PASSWORD_VALIDATORS],
    confirm: [''],
  });

  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  /**
   * אחרי שהקישור נקרא, מוחק את הטוקן משורת הכתובת, מההיסטוריה ומהכתובת שה-Router זוכר (הוא פרטי וחד-פעמי).
   */
  constructor() {
    const router = inject(Router);
    const route = inject(ActivatedRoute);
    afterNextRender(() =>
      void router.navigate([], { relativeTo: route, queryParams: {}, replaceUrl: true, scroll: 'manual' }),
    );
  }

  /** הודעת השגיאה של שדה; "הסיסמה שוב" חייבת להיות זהה לראשונה. */
  protected errorOf(field: 'password' | 'confirm'): string | null {
    if (field === 'password') {
      return fieldError(this.form.controls.password, this.submitted(), PASSWORD_MESSAGES, this.serverErrors()['newPassword']);
    }
    const confirm = this.form.controls.confirm;
    if (!(confirm.touched || this.submitted())) return null;
    if (!confirm.value) return 'יש להקליד את הסיסמה שוב.';
    return confirm.value === this.form.controls.password.value ? null : 'הסיסמאות אינן זהות.';
  }

  /** בודק ושומר את הסיסמה החדשה. */
  protected submit(): void {
    if (this.sending() || !this.link) return;
    this.submitted.set(true);
    if (this.form.invalid || this.errorOf('confirm')) {
      queueMicrotask(() => this.host.nativeElement.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus());
      return;
    }
    this.sending.set(true);
    this.formError.set(null);
    this.linkExpired.set(false);
    this.serverErrors.set({});
    this.api
      .resetPassword({ ...this.link, newPassword: this.form.controls.password.value })
      .subscribe({
        next: () => {
          this.sending.set(false);
          this.done.set(true);
        },
        error: (error: unknown) => {
          this.sending.set(false);
          const { byField, message } = serverErrorsOf(error, ['newPassword', 'token', 'userId'], 'לא הצלחנו לשמור. נסו שוב.');
          const { newPassword, ...linkErrors } = byField;
          this.serverErrors.set(newPassword ? { newPassword } : {});
          this.linkExpired.set(!newPassword || Object.keys(linkErrors).length > 0);
          this.formError.set(newPassword ? 'יש לתקן את השדות המסומנים.' : message);
        },
      });
  }
}

/** קורא מהקישור את מזהה המשתמש והטוקן; null כשאחד מהם חסר או לא תקין. */
function readLink(params: { get(name: string): string | null }): { userId: number; token: string } | null {
  const userId = Number(params.get('uid'));
  const token = params.get('token');
  return Number.isInteger(userId) && userId > 0 && token ? { userId, token } : null;
}
