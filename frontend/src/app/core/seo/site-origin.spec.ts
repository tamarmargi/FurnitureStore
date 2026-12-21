import { absoluteUrl, originOf } from './site-origin';

describe('originOf', () => {
  it('keeps only the protocol and host of an http(s) address', () => {
    expect(originOf(' https://finish.co.il/some/page?x=1 ')).toBe('https://finish.co.il');
    expect(originOf('http://localhost:4200')).toBe('http://localhost:4200');
  });

  it('ignores an empty, broken or non-web address', () => {
    expect(originOf(undefined)).toBeNull();
    expect(originOf('')).toBeNull();
    expect(originOf('not a url')).toBeNull();
    expect(originOf('javascript:alert(1)')).toBeNull();
  });
});

describe('absoluteUrl', () => {
  it('puts the site address before a path, and keeps a full address as it is', () => {
    expect(absoluteUrl('https://shop.test', '/media/a.webp')).toBe('https://shop.test/media/a.webp');
    expect(absoluteUrl('https://shop.test', 'https://cdn.test/a.webp')).toBe('https://cdn.test/a.webp');
    expect(absoluteUrl('https://shop.test', null)).toBeNull();
  });
});
