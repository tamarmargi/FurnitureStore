import { Injectable, signal } from '@angular/core';

/** How long a short message stays on screen. */
export const TOAST_MS = 6000;

/**
 * A short message at the bottom of the screen ("השאלה נשלחה", T-25), read aloud by screen readers. One message at a
 * time: a new one replaces the old and restarts the timer.
 */
@Injectable({ providedIn: 'root' })
export class ToastService {
  private timer: ReturnType<typeof setTimeout> | null = null;

  readonly message = signal<string | null>(null);

  /** מציג הודעה קצרה ומעלים אותה אחרי כמה שניות. */
  show(text: string): void {
    this.message.set(text);
    if (this.timer) clearTimeout(this.timer);
    this.timer = setTimeout(() => this.dismiss(), TOAST_MS);
  }

  /** מעלים את ההודעה מיד. */
  dismiss(): void {
    if (this.timer) clearTimeout(this.timer);
    this.timer = null;
    this.message.set(null);
  }
}
