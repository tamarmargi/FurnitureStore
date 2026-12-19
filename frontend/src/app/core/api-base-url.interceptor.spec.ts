import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { REQUEST_CONTEXT } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { API_BASE_URL } from './api-base-url';
import { apiBaseUrlInterceptor } from './api-base-url.interceptor';

/** מקים HttpClient עם ה-interceptor, כתובת API ו-forwardedFor נתונים, ומחזיר אותו עם ה-backend המדומה. */
function setup(baseUrl: string, forwardedFor?: string) {
  TestBed.configureTestingModule({
    providers: [
      provideHttpClient(withInterceptors([apiBaseUrlInterceptor])),
      provideHttpClientTesting(),
      { provide: API_BASE_URL, useValue: baseUrl },
      { provide: REQUEST_CONTEXT, useValue: { forwardedFor } },
    ],
  });
  return { http: TestBed.inject(HttpClient), backend: TestBed.inject(HttpTestingController) };
}

describe('apiBaseUrlInterceptor', () => {
  it('sends API calls to the absolute API address on the server, with the customer address', () => {
    const { http, backend } = setup('http://api.internal:5000', '203.0.113.7, 10.0.0.2');
    http.get('/api/site').subscribe();

    const req = backend.expectOne('http://api.internal:5000/api/site');
    expect(req.request.headers.get('X-Forwarded-For')).toBe('203.0.113.7, 10.0.0.2');
    req.flush({});
    backend.verify();
  });

  it('leaves calls unchanged in the browser (no base address)', () => {
    const { http, backend } = setup('');
    http.get('/api/site').subscribe();

    const req = backend.expectOne('/api/site');
    expect(req.request.headers.has('X-Forwarded-For')).toBe(false);
    req.flush({});
    backend.verify();
  });

  it('does not touch non-API addresses', () => {
    const { http, backend } = setup('http://api.internal:5000');
    http.get('/brand/logo-full.webp').subscribe();

    backend.expectOne('/brand/logo-full.webp').flush('');
    backend.verify();
  });
});
