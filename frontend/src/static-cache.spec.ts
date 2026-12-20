import { cacheControlFor } from './static-cache';

const YEAR = 'public, max-age=31536000, immutable';
const DAY = 'public, max-age=86400';

describe('cacheControlFor', () => {
  it('caches build files with a content hash for a year, also when the hash holds "-" or "_"', () => {
    expect(cacheControlFor('/srv/browser/chunk-D7Wrj5Rn.js')).toBe(YEAR);
    expect(cacheControlFor('/srv/browser/chunk-BAK-4Ixv.js')).toBe(YEAR);
    expect(cacheControlFor('/srv/browser/styles-AUOXR7T2.css')).toBe(YEAR);
    expect(cacheControlFor('/srv/browser/fonts/assistant-hebrew-400-normal-W4E7U2NK.woff2')).toBe(
      YEAR,
    );
  });

  it('caches files with a fixed name for a day', () => {
    expect(cacheControlFor('/srv/browser/brand/logo-full.webp')).toBe(DAY);
    expect(cacheControlFor('/srv/browser/favicon-32.png')).toBe(DAY);
  });
});
