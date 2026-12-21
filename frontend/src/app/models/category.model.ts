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
  /** Banner and top text for the category page (T-21); null when the owner has not filled them. */
  bannerUrl: string | null;
  topText: string | null;
  /** Title and description for search engines (T-50); null when the owner has not filled them. */
  seoTitle: string | null;
  seoDescription: string | null;
}
