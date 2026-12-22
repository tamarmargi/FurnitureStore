import { convertToParamMap } from '@angular/router';
import { AdminCategoryNode } from '../../../models/admin-product.model';
import { discountText, flattenCategories, normalizeCode, randomCode, usageText, validityText, CODE_PATTERN } from './coupon-labels';
import { parseCouponAddress, toCouponAddress } from './coupons-list.state';

describe('coupon labels', () => {
  it('writes the discount, dates and use', () => {
    expect(discountText({ type: 'Percent', value: 15 })).toBe('15%');
    expect(discountText({ type: 'FixedAmount', value: 1500 })).toBe('1,500 ₪');
    expect(validityText({ validFrom: null, validTo: null })).toBe('תמיד');
    expect(validityText({ validFrom: '2026-12-01', validTo: '2026-12-31' })).toBe('01.12.2026 – 31.12.2026');
    expect(usageText({ usedCount: 3, usageLimit: 50 })).toBe('3 מתוך 50');
    expect(usageText({ usedCount: 3, usageLimit: null })).toBe('3');
  });

  it('makes a readable random code that the server accepts', () => {
    const code = randomCode('FINISH', () => 0.5);
    expect(code).toMatch(/^FINISH-[A-Z2-9]{4}$/);
    expect(CODE_PATTERN.test(code)).toBe(true);
    expect(randomCode('FINISH', () => 0)).toBe('FINISH-AAAA');
    for (let i = 0; i < 50; i++) expect(randomCode()).not.toMatch(/-.*[01OIL]/);
  });

  it('cleans a code like the server', () => {
    expect(normalizeCode('  summer-10 ')).toBe('SUMMER-10');
  });

  it('accepts codes like the server: dashes only between letters or digits', () => {
    for (const ok of ['SALE', 'SUMMER-10', 'A-B-C-D']) expect(CODE_PATTERN.test(ok)).toBe(true);
    for (const bad of ['-SALE', 'SALE-', 'AB--CD', '----', 'ABC', 'A'.repeat(31), 'SALE 10']) expect(CODE_PATTERN.test(bad)).toBe(false);
  });

  it('lists the category tree in order with its levels', () => {
    const node = (id: number, name: string, children: AdminCategoryNode[] = []) => ({ id, name, children }) as AdminCategoryNode;
    expect(flattenCategories([node(1, 'סלון', [node(2, 'ספות')]), node(3, 'חדר שינה')])).toEqual([
      { id: 1, name: 'סלון', level: 0 },
      { id: 2, name: 'ספות', level: 1 },
      { id: 3, name: 'חדר שינה', level: 0 },
    ]);
  });
});

describe('coupon list address', () => {
  it('reads the filters and ignores bad values', () => {
    expect(parseCouponAddress(convertToParamMap({ q: ' summer ', state: 'active', page: '3' }))).toEqual({ q: 'SUMMER', state: 'active', page: 3 });
    expect(parseCouponAddress(convertToParamMap({ state: 'x', page: '-1' }))).toEqual({ q: null, state: null, page: 1 });
  });

  it('writes only what is not the default', () => {
    expect(toCouponAddress({ q: null, state: null, page: 1 })).toEqual({});
    expect(toCouponAddress({ q: 'SUM', state: 'inactive', page: 2 })).toEqual({ q: 'SUM', state: 'inactive', page: 2 });
  });
});
