import { CategoryNode } from '../../models/category.model';
import { findCategory, menuOnly } from './layout.state';

/** יוצר קטגוריה לבדיקה, עם סימון "מוצג בתפריט" ותתי-קטגוריות. */
function node(id: number, showInMenu: boolean, children: CategoryNode[] = []): CategoryNode {
  return {
    id,
    name: `c${id}`,
    slug: `c${id}`,
    path: `c${id}`,
    imageUrl: null,
    showInMenu,
    fromPrice: null,
    children,
    bannerUrl: null,
    topText: null,
    seoTitle: null,
    seoDescription: null,
  };
}

describe('menuOnly', () => {
  it('removes categories hidden from the menu at every level', () => {
    const tree = [
      node(1, true, [node(2, true, [node(3, false), node(4, true)]), node(5, false)]),
      node(6, false),
    ];

    const menu = menuOnly(tree);

    expect(menu.map((n) => n.id)).toEqual([1]);
    expect(menu[0].children.map((n) => n.id)).toEqual([2]);
    expect(menu[0].children[0].children.map((n) => n.id)).toEqual([4]);
  });
});

describe('findCategory', () => {
  const tree = [
    { ...node(1, true), path: 'bedroom', children: [{ ...node(2, false), path: 'bedroom/beds' }] },
    { ...node(3, true), path: 'bedroom-extra' },
  ];

  it('finds a nested category with its ancestors, also when hidden from the menu', () => {
    const found = findCategory(tree, 'bedroom/beds');

    expect(found?.node.id).toBe(2);
    expect(found?.ancestors.map((a) => a.id)).toEqual([1]);
  });

  it('does not confuse a path that only starts with the same letters', () => {
    expect(findCategory(tree, 'bedroom-extra')?.node.id).toBe(3);
  });

  it('returns null for an unknown path', () => {
    expect(findCategory(tree, 'bedroom/nope')).toBeNull();
  });
});
