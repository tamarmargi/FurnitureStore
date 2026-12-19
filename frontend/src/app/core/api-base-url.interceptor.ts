import { HttpInterceptorFn } from '@angular/common/http';
import { inject, REQUEST_CONTEXT } from '@angular/core';
import { timeout } from 'rxjs';
import { API_BASE_URL } from './api-base-url';
import { SsrRequestContext } from './ssr-request-context';

/** A page render must not hang on a slow API. */
export const SSR_API_TIMEOUT_MS = 8000;

/** בשרת ה-SSR מוסיף לקריאות /api את כתובת ה-API, את X-Forwarded-For של הלקוח ו-timeout של 8 שניות. */
export const apiBaseUrlInterceptor: HttpInterceptorFn = (req, next) => {
  const baseUrl = inject(API_BASE_URL);
  if (!baseUrl || !req.url.startsWith('/api/')) {
    return next(req);
  }
  // On the SSR server every API call comes from one address. Forwarding the customer's address chain keeps the
  // API's per-client rate limits per customer (the API trusts it only from ReverseProxy:KnownNetworks, D43, D47).
  const context = inject(REQUEST_CONTEXT, { optional: true }) as SsrRequestContext | null;
  const forwarded = req.clone({
    url: baseUrl + req.url,
    setHeaders: context?.forwardedFor ? { 'X-Forwarded-For': context.forwardedFor } : {},
  });
  return next(forwarded).pipe(timeout(SSR_API_TIMEOUT_MS));
};
