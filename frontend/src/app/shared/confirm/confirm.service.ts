import { DOCUMENT } from '@angular/common';
import { inject, Injectable, signal } from '@angular/core';

/** A question waiting for an answer in the confirm window. */
export interface ConfirmRequest {
  message: string;
  /** The confirm button's text (default "אישור"). */
  confirmLabel: string;
  /** A deleting or irreversible action: the confirm button is red. */
  danger: boolean;
  resolve: (answer: boolean) => void;
}

/**
 * Asks the admin or the customer to confirm in a window inside the page (D71), instead of the browser's own confirm(),
 * which some browsers and embedded browser panes block or hide (then nothing seemed to happen). The window is drawn by
 * <app-confirm-host> in the app shell (D71, D81); where no host is on the page (unit tests), the browser's confirm()
 * answers. Only one question at a time: a new one answers the previous with "no".
 */
@Injectable({ providedIn: 'root' })
export class ConfirmService {
  private readonly document = inject(DOCUMENT);
  /** The question on screen, for the host. */
  readonly pending = signal<ConfirmRequest | null>(null);
  /** Set by the host while it is on the page. */
  hostReady = false;

  /** שואל שאלת אישור ומחזיר true רק כשהמנהלת אישרה (ביטול, Escape או סגירה = false). */
  ask(message: string, options: { confirmLabel?: string; danger?: boolean } = {}): Promise<boolean> {
    if (!this.hostReady) {
      return Promise.resolve(!!this.document.defaultView?.confirm(message));
    }

    this.pending()?.resolve(false);
    return new Promise<boolean>((resolve) =>
      this.pending.set({
        message,
        confirmLabel: options.confirmLabel ?? 'אישור',
        danger: options.danger ?? false,
        resolve,
      }),
    );
  }

  /** התשובה מהחלון: סוגרת את השאלה ומחזירה את התשובה למי ששאל. */
  answer(value: boolean): void {
    const request = this.pending();
    if (!request) return;
    this.pending.set(null);
    request.resolve(value);
  }
}
