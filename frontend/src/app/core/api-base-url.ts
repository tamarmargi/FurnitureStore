import { InjectionToken } from '@angular/core';

/**
 * Where `/api/...` requests go. Empty in the browser (same origin: the dev proxy or the reverse proxy);
 * an absolute URL on the SSR server, which has no origin of its own (`API_BASE_URL`, app.config.server.ts).
 */
export const API_BASE_URL = new InjectionToken<string>('API_BASE_URL', {
  providedIn: 'root',
  factory: () => '',
});
