/** Product statuses as the API names them (F26). */
export type ProductStatusName = 'Draft' | 'Published' | 'Hidden';

/** A row in GET /api/admin/products (T-41, D38). */
export interface AdminProductListItem {
  id: number;
  name: string;
  sku: string;
  slug: string;
  mainImageUrl: string | null;
  primaryCategoryId: number;
  primaryCategoryName: string;
  /** Purchase, or Quote (price on request: no prices). */
  saleType: 'Purchase' | 'Quote';
  /** The regular price range. */
  minPrice: number | null;
  maxPrice: number | null;
  /** The lowest price paid (after a sale). */
  effectiveMinPrice: number | null;
  isOnSale: boolean;
  isInStock: boolean;
  /** Units in stock over the variants that track stock; null when none does. */
  trackedStock: number | null;
  hasMadeToOrder: boolean;
  status: ProductStatusName;
  updatedAt: string;
  updatedBy: string | null;
  rowVersion: string;
}

/** The product list's filters, as the API takes them. */
export interface AdminProductQuery {
  q: string | null;
  categoryId: number | null;
  /** Empty = every status. */
  status: ProductStatusName[];
  stock: 'inStock' | 'outOfStock' | null;
  sort: 'updatedAt' | 'createdAt' | 'name' | 'sku' | 'price' | null;
  dir: 'asc' | 'desc' | null;
  page: number;
}

/** The actions that run on several products at once (D38). */
export type BulkProductAction =
  | 'changePrice'
  | 'setSale'
  | 'removeSale'
  | 'addCategory'
  | 'removeCategory'
  | 'moveCategory'
  | 'hide'
  | 'show'
  | 'delete';

/** POST /api/admin/products/bulk. */
export interface BulkProductRequest {
  action: BulkProductAction;
  items: { id: number; rowVersion: string }[];
  percent: number | null;
  categoryId: number | null;
}

/** A category in GET /api/admin/categories (the whole tree, also hidden ones). */
export interface AdminCategoryNode {
  id: number;
  parentId: number | null;
  name: string;
  slug: string;
  path: string;
  level: number;
  imageUrl: string | null;
  isVisible: boolean;
  showInMenu: boolean;
  sortOrder: number;
  productCount: number;
  rowVersion: string;
  children: AdminCategoryNode[];
}
