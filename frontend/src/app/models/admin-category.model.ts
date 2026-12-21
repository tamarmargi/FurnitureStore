/** GET /api/admin/categories/{id}: a category in the edit form (T-43). */
export interface AdminCategory {
  id: number;
  parentId: number | null;
  name: string;
  slug: string;
  path: string;
  imageUrl: string | null;
  bannerUrl: string | null;
  topText: string | null;
  isVisible: boolean;
  showInMenu: boolean;
  sortOrder: number;
  seoTitle: string | null;
  seoDescription: string | null;
  updatedAt: string;
  rowVersion: string;
}

/** POST / PUT /api/admin/categories: a new parent moves the category with all its subcategories. */
export interface SaveCategoryRequest {
  parentId: number | null;
  name: string;
  slug: string;
  imageUrl: string | null;
  bannerUrl: string | null;
  topText: string | null;
  isVisible: boolean;
  showInMenu: boolean;
  /** null: at the end of the list when created, unchanged when updated. */
  sortOrder: number | null;
  seoTitle: string | null;
  seoDescription: string | null;
  rowVersion: string | null;
}

/** How an attribute is used in a category (D17). */
export type AttributeUsage = 'Info' | 'Variant' | 'PriceOption';

/** The value types of an attribute. */
export type AttributeDataType = 'Option' | 'MultiOption' | 'Number' | 'Boolean' | 'Text';

/** An attribute of a category: inherited ones come from a parent and are changed there. */
export interface CategoryBinding {
  attributeId: number;
  code: string;
  name: string;
  dataType: AttributeDataType;
  unit: string | null;
  attributeIsActive: boolean;
  isRequired: boolean;
  isFilter: boolean;
  usage: AttributeUsage;
  showInSpecs: boolean;
  fromCategoryId: number;
  fromCategoryName: string;
}

/** GET /api/admin/categories/{id}/attributes. rowVersion = the category's. */
export interface CategoryAttributes {
  categoryId: number;
  inherited: CategoryBinding[];
  own: CategoryBinding[];
  rowVersion: string;
}

/** PUT /api/admin/categories/{id}/attributes: all the category's own attributes, in order. */
export interface SaveCategoryAttributesRequest {
  bindings: { attributeId: number; isRequired: boolean; isFilter: boolean; usage: AttributeUsage; showInSpecs: boolean }[];
  rowVersion: string;
}

/** An attribute in the library list (GET /api/admin/attributes). */
export interface AdminAttributeListItem {
  id: number;
  code: string;
  name: string;
  dataType: AttributeDataType;
  unit: string | null;
  isActive: boolean;
  optionCount: number;
  categoryCount: number;
  productCount: number;
  rowVersion: string;
}

/** An attribute with its values (GET /api/admin/attributes/{id}). */
export interface AdminAttribute {
  id: number;
  code: string;
  name: string;
  dataType: AttributeDataType;
  unit: string | null;
  isActive: boolean;
  productCount: number;
  typeLocked: boolean;
  options: { id: number; label: string; hexColor: string | null; swatchUrl: string | null; isActive: boolean; productCount: number }[];
  categories: { id: number; name: string }[];
  rowVersion: string;
}

/** POST / PUT /api/admin/attributes: the attribute with all its values in order. */
export interface SaveAttributeRequest {
  name: string;
  code: string | null;
  dataType: AttributeDataType;
  unit: string | null;
  isActive: boolean | null;
  options: { id: number | null; label: string; hexColor: string | null; swatchUrl: string | null; isActive: boolean | null }[];
  rowVersion: string | null;
}
