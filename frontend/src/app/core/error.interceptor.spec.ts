import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ApiError } from './api-error';
import { errorInterceptor } from './error.interceptor';

describe('errorInterceptor', () => {
  let http: HttpClient;
  let backend: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([errorInterceptor])),
        provideHttpClientTesting(),
      ],
    });
    http = TestBed.inject(HttpClient);
    backend = TestBed.inject(HttpTestingController);
  });

  afterEach(() => backend.verify());

  it('rethrows an HTTP failure as ApiError', () => {
    let received: unknown;
    http.get('/api/site').subscribe({ error: (e) => (received = e) });

    backend
      .expectOne('/api/site')
      .flush(
        { title: 'אירעה שגיאה בשרת. נסו שוב בעוד רגע.' },
        { status: 500, statusText: 'Server Error' },
      );

    expect(received).toBeInstanceOf(ApiError);
    expect((received as ApiError).status).toBe(500);
    expect((received as ApiError).title).toBe('אירעה שגיאה בשרת. נסו שוב בעוד רגע.');
  });

  it('passes successful responses through unchanged', () => {
    let received: unknown;
    http.get('/api/site').subscribe((body) => (received = body));

    backend.expectOne('/api/site').flush({ storeName: 'פיניש' });

    expect(received).toEqual({ storeName: 'פיניש' });
  });
});
