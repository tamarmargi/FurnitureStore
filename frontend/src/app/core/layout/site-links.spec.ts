import { safeReturnUrl } from './site-links';

describe('safeReturnUrl', () => {
  it('keeps a page of the site, with its query', () => {
    expect(safeReturnUrl('/checkout')).toBe('/checkout');
    expect(safeReturnUrl('/category/sofas?sort=price')).toBe('/category/sofas?sort=price');
  });

  it('never sends to another site', () => {
    expect(safeReturnUrl('https://evil.example')).toBe('/account');
    expect(safeReturnUrl('//evil.example/x')).toBe('/account');
    expect(safeReturnUrl('/\\evil.example')).toBe('/account');
    expect(safeReturnUrl('javascript:alert(1)')).toBe('/account');
  });

  it('goes to the account area without a return page, or from the sign-in pages themselves', () => {
    expect(safeReturnUrl(null)).toBe('/account');
    expect(safeReturnUrl('')).toBe('/account');
    expect(safeReturnUrl('/account/login?returnUrl=/x')).toBe('/account');
    expect(safeReturnUrl('/account/register')).toBe('/account');
  });
});
