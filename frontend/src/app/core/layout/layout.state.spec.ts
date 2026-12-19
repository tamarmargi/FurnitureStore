import { CategoryNode } from '../../models/category.model';
import { menuOnly } from './layout.state';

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
