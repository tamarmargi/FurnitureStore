import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { firstValueFrom } from 'rxjs';
import { ApiError } from '../core/api-error';
import { errorInterceptor } from '../core/error.interceptor';
import { CategoriesApiService } from './categories-api.service';

describe('CategoriesApiService.getRedirect', () => {
  let api: CategoriesApiService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(withInterceptors([errorInterceptor])), provideHttpClientTesting()],
    });
    api = TestBed.inject(CategoriesApiService);
    http = TestBed.inject(HttpTestingController);
  });

  it("gives the category's new path", async () => {
    const result = firstValueFrom(api.getRedirect('old-beds'));

    http.expectOne('/api/categories/redirect?path=old-beds').flush({ path: 'bedroom/beds' });

    expect(await result).toBe('bedroom/beds');
  });

  it('gives null when there is no redirect (404)', async () => {
    const result = firstValueFrom(api.getRedirect('nothing'));

    http
      .expectOne('/api/categories/redirect?path=nothing')
      .flush({ title: 'אין הפניה' }, { status: 404, statusText: 'Not Found' });

    expect(await result).toBeNull();
  });

  it('passes any other failure on', async () => {
    const result = firstValueFrom(api.getRedirect('x'));

    http.expectOne('/api/categories/redirect?path=x').flush(null, { status: 500, statusText: 'Error' });

    await expect(result).rejects.toBeInstanceOf(ApiError);
  });
});
