import { AdminCategory, CategoryAttributes, CategoryBinding } from '../../../models/admin-category.model';
import { AdminCategoryNode } from '../../../models/admin-product.model';

/** קטגוריה לעריכה לבדיקה. */
export function adminCategory(overrides: Partial<AdminCategory> = {}): AdminCategory {
  return {
    id: 2,
    parentId: 1,
    name: 'ספות',
    slug: 'sofas',
    path: 'living-room/sofas',
    imageUrl: null,
    bannerUrl: null,
    topText: null,
    isVisible: true,
    showInMenu: true,
    sortOrder: 1,
    seoTitle: null,
    seoDescription: null,
    updatedAt: '2026-12-20T10:00:00Z',
    rowVersion: 'c1',
    ...overrides,
  };
}

/** צומת בעץ לבדיקה. */
export function node(
  id: number,
  name: string,
  parentId: number | null,
  children: AdminCategoryNode[] = [],
  overrides: Partial<AdminCategoryNode> = {},
): AdminCategoryNode {
  return {
    id,
    parentId,
    name,
    slug: `c${id}`,
    path: `c${id}`,
    level: parentId === null ? 1 : 2,
    imageUrl: null,
    isVisible: true,
    showInMenu: true,
    sortOrder: id,
    productCount: 0,
    rowVersion: `r${id}`,
    children,
    ...overrides,
  };
}

/** שיוך מאפיין לבדיקה. */
export function binding(attributeId: number, overrides: Partial<CategoryBinding> = {}): CategoryBinding {
  return {
    attributeId,
    code: `a${attributeId}`,
    name: `מאפיין ${attributeId}`,
    dataType: 'Option',
    unit: null,
    attributeIsActive: true,
    isRequired: false,
    isFilter: true,
    usage: 'Info',
    showInSpecs: true,
    fromCategoryId: 2,
    fromCategoryName: 'ספות',
    ...overrides,
  };
}

/** המאפיינים של קטגוריה לבדיקה. */
export function categoryAttributes(overrides: Partial<CategoryAttributes> = {}): CategoryAttributes {
  return {
    categoryId: 2,
    inherited: [binding(9, { fromCategoryId: 1, fromCategoryName: 'סלון', name: 'מידות' })],
    own: [binding(3), binding(4, { dataType: 'Text', isFilter: false })],
    rowVersion: 'c1',
    ...overrides,
  };
}
