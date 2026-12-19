/** A category in GET /api/categories/tree (F01). `path` is the slug chain from the root, e.g. "bedroom/separate-beds". */
export interface CategoryNode {
  id: number;
  name: string;
  slug: string;
  path: string;
  imageUrl: string | null;
  showInMenu: boolean;
  /** "החל מ-X ₪", or null when no product in it has a price. */
  fromPrice: number | null;
  children: CategoryNode[];
}
