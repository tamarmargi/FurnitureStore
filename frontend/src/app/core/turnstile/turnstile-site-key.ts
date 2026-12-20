import {
  EnvironmentProviders,
  inject,
  InjectionToken,
  makeStateKey,
  provideAppInitializer,
  TransferState,
} from '@angular/core';

const SITE_KEY_STATE = makeStateKey<string>('turnstileSiteKey');

/**
 * The public Cloudflare Turnstile site key (F39). Empty until the store has one: the forms then send without the
 * check, and the server does not mark them as spam (D33). The SSR server reads it from the TURNSTILE_SITE_KEY
 * environment variable and hands it to the browser with the page, so changing it needs no new build.
 */
export const TURNSTILE_SITE_KEY = new InjectionToken<string>('TURNSTILE_SITE_KEY', {
  providedIn: 'root',
  factory: () => inject(TransferState).get(SITE_KEY_STATE, ''),
});

/** בשרת: קורא את מפתח Turnstile מהסביבה ומעביר אותו לדפדפן עם העמוד. */
export function provideTurnstileSiteKey(siteKey: string): EnvironmentProviders {
  return provideAppInitializer(() => inject(TransferState).set(SITE_KEY_STATE, siteKey.trim()));
}
