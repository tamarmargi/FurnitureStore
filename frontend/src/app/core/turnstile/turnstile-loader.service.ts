import { DOCUMENT, inject, Injectable } from '@angular/core';

/** The part of Cloudflare's Turnstile script the forms use (explicit rendering). */
export interface TurnstileApi {
  render(container: HTMLElement, options: TurnstileOptions): string;
  reset(widgetId: string): void;
  remove(widgetId: string): void;
}

export interface TurnstileOptions {
  sitekey: string;
  callback: (token: string) => void;
  'expired-callback': () => void;
  'error-callback': () => void;
  language: string;
  appearance: 'always' | 'execute' | 'interaction-only';
}

export const TURNSTILE_SCRIPT_URL =
  'https://challenges.cloudflare.com/turnstile/v0/api.js?render=explicit';

/**
 * Loads Cloudflare's Turnstile script once, the first time a form needs it (never on the server). Remembers when
 * Cloudflare did not answer in time, so the next forms on the page do not wait again.
 */
@Injectable({ providedIn: 'root' })
export class TurnstileLoader {
  private readonly document = inject(DOCUMENT);
  private loading: Promise<TurnstileApi> | null = null;

  /** Cloudflare did not answer in time on this page: the forms send without the check. */
  unreachable = false;

  /** מחזיר את ה-API של Turnstile, וטוען את הסקריפט רק בפעם הראשונה. נכשל אם הסקריפט לא נטען. */
  load(): Promise<TurnstileApi> {
    this.loading ??= new Promise<TurnstileApi>((resolve, reject) => {
      const script = this.document.createElement('script');
      script.src = TURNSTILE_SCRIPT_URL;
      script.async = true;
      script.onload = () => {
        const api = (this.document.defaultView as { turnstile?: TurnstileApi } | null)?.turnstile;
        if (api) resolve(api);
        else reject(new Error('Turnstile did not start.'));
      };
      script.onerror = () => {
        script.remove();
        reject(new Error('Turnstile could not be loaded.'));
      };
      this.document.head.appendChild(script);
    }).catch((error: unknown) => {
      // The next form may try again (for example after the connection came back).
      this.loading = null;
      throw error;
    });
    return this.loading;
  }
}
