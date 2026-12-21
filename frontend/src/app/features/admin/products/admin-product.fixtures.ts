import { AdminCategoryNode, AdminProductListItem } from '../../../models/admin-product.model';

/** מוצר ברשימה לבדיקה: מוצג, במחיר אחד. */
export function productRow(id: number, overrides: Partial<AdminProductListItem> = {}): AdminProductListItem {
  return {
    id,
    name: `מוצר ${id}`,
    sku: `SKU-${id}`,
    slug: `product-${id}`,
    mainImageUrl: null,
    primaryCategoryId: 1,
    primaryCategoryName: 'סלון',
    saleType: 'Purchase',
    minPrice: 1000,
    maxPrice: 1000,
    effectiveMinPrice: 1000,
    isOnSale: false,
    isInStock: true,
    trackedStock: 4,
    hasMadeToOrder: false,
    status: 'Published',
    updatedAt: '2026-12-20T10:00:00Z',
    updatedBy: 'admin@b.co',
    rowVersion: `rv${id}`,
    ...overrides,
  };
}

/** קטגוריה בעץ לבדיקה. */
export function categoryNode(id: number, name: string, children: AdminCategoryNode[] = [], isVisible = true): AdminCategoryNode {
  return {
    id,
    parentId: null,
    name,
    slug: `c${id}`,
    path: `c${id}`,
    level: 1,
    imageUrl: null,
    isVisible,
    showInMenu: true,
    sortOrder: id,
    productCount: 0,
    rowVersion: 'rv',
    children,
  };
}
