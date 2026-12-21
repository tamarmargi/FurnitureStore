import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { authInterceptor } from './auth.interceptor';
import { AuthService } from './auth.service';

describe('authInterceptor', () => {
  let http: HttpClient;
  let backend: HttpTestingController;
  let calls: string[];

  beforeEach(() => {
    calls = [];
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([authInterceptor])),
        provideHttpClientTesting(),
        {
          provide: AuthService,
          useValue: { markSignedOut: () => calls.push('signed out'), load: () => calls.push('load') },
        },
      ],
    });
    http = TestBed.inject(HttpClient);
    backend = TestBed.inject(HttpTestingController);
  });

  /** שולח בקשה ועונה עליה בסטטוס הנתון. */
  function answer(url: string, status: number): void {
    http.get(url).subscribe({ error: () => {} });
    backend.expectOne(url).flush(null, { status, statusText: 'x' });
  }

  it('marks the user signed out on a 401', () => {
    answer('/api/cart', 401);

    expect(calls).toEqual(['signed out']);
  });

  it('asks again who is signed in on a 403 from the admin API', () => {
    answer('/api/admin/dashboard', 403);

    expect(calls).toEqual(['load']);
  });

  it('leaves the sign-in state alone on any other answer', () => {
    answer('/api/products', 403);
    answer('/api/admin/dashboard', 500);

    expect(calls).toEqual([]);
  });
});
