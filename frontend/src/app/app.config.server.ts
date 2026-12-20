import { ApplicationConfig, mergeApplicationConfig } from '@angular/core';
import { provideServerRendering, withRoutes } from '@angular/ssr';
import { appConfig } from './app.config';
import { serverRoutes } from './app.routes.server';
import { API_BASE_URL } from './core/api-base-url';
import { provideTurnstileSiteKey } from './core/turnstile/turnstile-site-key';

/** Where the SSR server reaches the API. Locally the API runs on the port from the README (--urls http://localhost:5281). */
const apiBaseUrl = (process.env['API_BASE_URL'] ?? 'http://localhost:5281').replace(/\/+$/, '');

const serverConfig: ApplicationConfig = {
  providers: [
    provideServerRendering(withRoutes(serverRoutes)),
    { provide: API_BASE_URL, useValue: apiBaseUrl },
    // The public Cloudflare Turnstile key (F39); empty until the store has one (T-71).
    provideTurnstileSiteKey(process.env['TURNSTILE_SITE_KEY'] ?? ''),
  ],
};

export const config = mergeApplicationConfig(appConfig, serverConfig);
