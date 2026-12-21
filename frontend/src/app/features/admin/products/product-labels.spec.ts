import { categoryNode, productRow } from './admin-product.fixtures';
import { categoryOptions, changedPrice, priceExample, salePrice } from './product-labels';

describe('bulk price formulas (the same as the server)', () => {
  it('changes a price by a percent, rounded to a whole shekel, half away from zero, at least 1', () => {
    expect(changedPrice(1000, 10)).toBe(1100);
    expect(changedPrice(1005, 10)).toBe(1106); // 1105.5 → 1106
    expect(changedPrice(999, -5)).toBe(949); // 949.05
    expect(changedPrice(10, -90)).toBe(1);
    expect(changedPrice(0, 50)).toBe(0);
  });

  it('rounds an exact half shekel up, where plain floating point would round it down', () => {
    expect(changedPrice(2990, 15)).toBe(3439); // 3438.5
    expect(salePrice(45, 30)).toBe(32); // 31.5
    expect(changedPrice(999.9, 10)).toBe(1100); // 1099.89
    expect(changedPrice(1001, 12.5)).toBe(1126); // 1126.125
  });

  it('gives a sale price, or none when rounding leaves it at the price', () => {
    expect(salePrice(3000, 15)).toBe(2550);
    expect(salePrice(1, 10)).toBeNull();
  });
});

describe('priceExample', () => {
  const products = [
    productRow(1, { saleType: 'Quote', minPrice: null, maxPrice: null, effectiveMinPrice: null }),
    productRow(2, { name: 'ספה פראג', minPrice: 3000 }),
  ];

  it("shows the first product with a price, before and after", () => {
    expect(priceExample('changePrice', 10, products)).toEqual({ name: 'ספה פראג', before: 3000, after: 3300 });
    expect(priceExample('setSale', 20, products)).toEqual({ name: 'ספה פראג', before: 3000, after: 2400 });
  });

  it('skips a product the sale would not change and shows the next one', () => {
    expect(priceExample('setSale', 10, [productRow(3, { minPrice: 1 }), productRow(4, { name: 'כורסה', minPrice: 500 })])).toEqual({
      name: 'כורסה',
      before: 500,
      after: 450,
    });
  });

  it('has nothing to show without a percent, a priced product, or for other actions', () => {
    expect(priceExample('changePrice', null, products)).toBeNull();
    expect(priceExample('changePrice', 10, [products[0]])).toBeNull();
    expect(priceExample('hide', 10, products)).toBeNull();
  });
});

describe('categoryOptions', () => {
  it('flattens the tree in order, indenting each level and marking hidden categories', () => {
    const tree = [categoryNode(1, 'סלון', [categoryNode(2, 'ספות', [categoryNode(3, 'פינתיות')])]), categoryNode(4, 'ישן', [], false)];

    expect(categoryOptions(tree)).toEqual([
      { id: 1, label: 'סלון', name: 'סלון', depth: 0 },
      { id: 2, label: '— ספות', name: 'ספות', depth: 1 },
      { id: 3, label: '— — פינתיות', name: 'פינתיות', depth: 2 },
      { id: 4, label: 'ישן (מוסתרת)', name: 'ישן (מוסתרת)', depth: 0 },
    ]);
  });
});
