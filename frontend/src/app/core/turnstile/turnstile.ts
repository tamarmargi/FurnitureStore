import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  inject,
  output,
  viewChild,
} from '@angular/core';
import { TURNSTILE_SITE_KEY } from './turnstile-site-key';
import { TurnstileApi, TurnstileLoader } from './turnstile-loader.service';

/**
 * off = no site key yet; waiting = the check is running; ready = a token is ready; failed = Cloudflare could not be
 * reached (the form then sends without a token, D33: a real customer is never lost).
 */
export type TurnstileStatus = 'off' | 'waiting' | 'ready' | 'failed';

/** After this long without an answer the check counts as failed, so the form does not wait forever. */
export const TURNSTILE_TIMEOUT_MS = 15000;

/**
 * The Cloudflare Turnstile check on a form (F39): it runs in the background, and at most asks for one tick — no
 * picture puzzles. Rendered in the browser only; without a site key it does nothing (status "off"). A form sent
 * without a token (Cloudflare blocked or too slow) is still saved and emailed to the store, marked as suspected spam
 * there only — the customer sees nothing different (D33, D53).
 */
@Component({
  selector: 'app-turnstile',
  template: `<div #box class="box"></div>`,
  styles: `
    .box:empty {
      display: none;
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Turnstile {
  private readonly siteKey = inject(TURNSTILE_SITE_KEY);
  private readonly loader = inject(TurnstileLoader);
  private readonly box = viewChild.required<ElementRef<HTMLElement>>('box');
  private api: TurnstileApi | null = null;
  private widgetId: string | null = null;
  private timer: ReturnType<typeof setTimeout> | null = null;
  private destroyed = false;

  readonly status = output<TurnstileStatus>();
  readonly token = output<string | null>();

  /** בדפדפן בלבד: טוען את Turnstile ומציג את הבדיקה; בלי מפתח מדווח "off". מסיר את הבדיקה כשהטופס נסגר. */
  constructor() {
    afterNextRender(() => void this.start());
    inject(DestroyRef).onDestroy(() => {
      this.destroyed = true;
      this.clearTimer();
      if (this.api && this.widgetId) this.api.remove(this.widgetId);
    });
  }

  /** מתחיל בדיקה חדשה (אחרי שליחה, כי כל טוקן משמש פעם אחת). */
  reset(): void {
    if (!this.api || !this.widgetId) return;
    this.token.emit(null);
    this.wait();
    this.api.reset(this.widgetId);
  }

  /** טוען את הסקריפט ומציג את הבדיקה בתוך הטופס. */
  private async start(): Promise<void> {
    if (!this.siteKey) {
      this.status.emit('off');
      return;
    }
    if (this.loader.unreachable) {
      this.fail();
      return;
    }
    this.wait();
    try {
      const api = await this.loader.load();
      if (this.destroyed) return;
      this.api = api;
      this.widgetId = api.render(this.box().nativeElement, {
        sitekey: this.siteKey,
        language: 'he',
        appearance: 'interaction-only',
        callback: (token) => {
          this.clearTimer();
          this.token.emit(token);
          this.status.emit('ready');
        },
        // Turnstile refreshes an expired token by itself; until then there is none to send.
        'expired-callback': () => {
          this.token.emit(null);
          this.wait();
        },
        'error-callback': () => this.fail(),
      });
    } catch {
      if (!this.destroyed) this.fail();
    }
  }

  /** מסמן שהבדיקה רצה, ומפסיק לחכות אחרי 15 שניות (וזוכר זאת, כדי שהטפסים הבאים לא יחכו שוב). */
  private wait(): void {
    this.status.emit('waiting');
    this.clearTimer();
    this.timer = setTimeout(() => {
      this.loader.unreachable = true;
      this.fail();
    }, TURNSTILE_TIMEOUT_MS);
  }

  /** הבדיקה לא הצליחה: הטופס יישלח בלי טוקן. */
  private fail(): void {
    this.clearTimer();
    this.token.emit(null);
    this.status.emit('failed');
  }

  /** מבטל את ההמתנה לתשובה. */
  private clearTimer(): void {
    if (this.timer) clearTimeout(this.timer);
    this.timer = null;
  }
}
