import { TransferState } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideTurnstileSiteKey, TURNSTILE_SITE_KEY } from './turnstile-site-key';

describe('TURNSTILE_SITE_KEY', () => {
  it('is empty until the store has a key', () => {
    expect(TestBed.inject(TURNSTILE_SITE_KEY)).toBe('');
  });

  it('carries the key the SSR server read to the browser with the page', () => {
    TestBed.configureTestingModule({ providers: [provideTurnstileSiteKey(' key-1 ')] });

    expect(JSON.parse(TestBed.inject(TransferState).toJson())).toEqual({ turnstileSiteKey: 'key-1' });
    expect(TestBed.inject(TURNSTILE_SITE_KEY)).toBe('key-1');
  });
});
