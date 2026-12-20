import { PLATFORM_ID, TransferState } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { firstValueFrom, of, throwError } from 'rxjs';
import { ApiError } from './api-error';
import { TransferCache } from './transfer-cached';

/** יוצר TransferCache לשרת או לדפדפן, עם TransferState משותף שמדמה את העמוד שעובר ביניהם. */
function cacheOn(platform: 'server' | 'browser', state: TransferState): TransferCache {
  TestBed.resetTestingModule();
  TestBed.configureTestingModule({
    providers: [
      { provide: PLATFORM_ID, useValue: platform },
      { provide: TransferState, useValue: state },
    ],
  });
  return TestBed.inject(TransferCache);
}

describe('TransferCache', () => {
  it('reuses the answer the server rendered, once, instead of calling the API again', async () => {
    const state = new TransferState();
    await firstValueFrom(cacheOn('server', state).wrap('k', of({ n: 1 })));

    const browser = cacheOn('browser', state);
    const api = vi.fn(() => of({ n: 2 }));

    expect(await firstValueFrom(browser.wrap('k', api()))).toEqual({ n: 1 });
    expect(await firstValueFrom(browser.wrap('k', of({ n: 2 })))).toEqual({ n: 2 });
  });

  it('passes a server failure on with its body, so the browser shows the same error page', async () => {
    const state = new TransferState();
    const failure = new ApiError(400, 'הקלט אינו תקין.', null, { Category: ['x'] }, 't1', {
      raw: true,
    });
    await expect(
      firstValueFrom(
        cacheOn('server', state).wrap(
          'k',
          throwError(() => failure),
        ),
      ),
    ).rejects.toBe(failure);

    const error = await firstValueFrom(cacheOn('browser', state).wrap('k', of(1))).catch((e) => e);

    expect(error).toBeInstanceOf(ApiError);
    expect(error).toMatchObject({
      status: 400,
      errors: { Category: ['x'] },
      traceId: 't1',
      body: { raw: true },
    });
  });
});
