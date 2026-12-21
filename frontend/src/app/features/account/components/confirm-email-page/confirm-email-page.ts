import { DOCUMENT } from '@angular/common';
import { afterNextRender, ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { ApiError } from '../../../../core/api-error';
import { AuthService } from '../../../../core/auth.service';
import { SITE_LINKS } from '../../../../core/layout/site-links';
import { AccountApiService } from '../../../../services/account-api.service';

type ConfirmState = 'working' | 'done' | 'invalid' | 'error';

/**
 * Confirms a new email from the emailed link, /account/confirm-email#uid=…&email=…&token=… (D44, D56). The details
 * are in the fragment, so they never reach a server log; the page reads them in the browser, removes them from the
 * address, and confirms. The change signs the account out everywhere, so the customer signs in again with the new
 * email.
 */
@Component({
  selector: 'app-confirm-email-page',
  imports: [RouterLink],
  template: `
    <div class="container page">
      <div class="card" aria-live="polite">
        <h1>אישור כתובת המייל</h1>
        @switch (state()) {
          @case ('done') {
            <p class="done">כתובת המייל עודכנה. יש להתחבר מחדש עם הכתובת החדשה.</p>
            <a class="btn btn-primary go" [routerLink]="links.login">להתחברות</a>
          }
          @case ('invalid') {
            <p class="form-error">{{ message() }}</p>
            <a class="link" [routerLink]="links.account">לאזור האישי</a>
          }
          @case ('error') {
            <p class="form-error">לא הצלחנו לאשר את הכתובת. בדקו את החיבור ונסו שוב.</p>
          }
          @default {
            <p class="hint">מאשרים את הכתובת…</p>
          }
        }
      </div>
    </div>
  `,
  styleUrls: ['../../account-forms.scss', '../account-page-layout.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ConfirmEmailPage {
  private readonly api = inject(AccountApiService);
  private readonly auth = inject(AuthService);
  private readonly document = inject(DOCUMENT);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);

  protected readonly links = SITE_LINKS;
  protected readonly state = signal<ConfirmState>('working');
  protected readonly message = signal('');

  /** בדפדפן קורא את פרטי הקישור מה-fragment, מוחק אותם מהכתובת ושולח לאישור. */
  constructor() {
    afterNextRender(() => {
      const location = this.document.defaultView?.location;
      const params = new URLSearchParams(location?.hash.replace(/^#/, '') ?? '');
      // The token is one-use and private: it must not stay in the address bar, the history or the router's address.
      void this.router.navigate([], {
        relativeTo: this.route,
        fragment: undefined,
        replaceUrl: true,
        scroll: 'manual',
      });
      const userId = Number(params.get('uid'));
      const newEmail = params.get('email');
      const token = params.get('token');
      if (!Number.isInteger(userId) || userId <= 0 || !newEmail || !token) {
        this.invalid('הקישור אינו שלם. פתחו אותו שוב מהמייל, או בקשו החלפה חדשה מהאזור האישי.');
        return;
      }
      this.api.confirmEmailChange({ userId, newEmail, token }).subscribe({
        next: () => {
          this.auth.markSignedOut();
          this.state.set('done');
        },
        error: (error: unknown) => {
          if (error instanceof ApiError && (error.status === 400 || error.status === 409)) {
            this.invalid(error.title);
          } else {
            this.state.set('error');
          }
        },
      });
    });
  }

  /** מציג שהקישור לא תקין, עם ההסבר. */
  private invalid(message: string): void {
    this.message.set(message);
    this.state.set('invalid');
  }
}
