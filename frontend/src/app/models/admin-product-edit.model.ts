import { ProductStatusName } from './admin-product.model';

/** A product label (shown on the card); WeeklyDeal puts it in the home page's "מבצעי השבוע" (D54). */
export type ProductLabelName = 'New' | 'BestSeller' | 'CustomMade' | 'WeeklyDeal';

/** GET /api/admin/products/{id}: the product in the edit form (T-42). The same lists are sent back on save. */
export interface AdminProduct {
  id: number;
  name: string;
  sku: string;
  slug: string;
  shortLine: string | null;
  description: string | null;
  careInstructions: string | null;
  brandId: number | null;
  categoryIds: number[];
  primaryCategoryId: number;
  saleType: 'Purchase' | 'Quote';
  status: ProductStatusName;
  labels: ProductLabelName[];
  warrantyYears: number | null;
  leadTimeMinDays: number | null;
  leadTimeMaxDays: number | null;
  width: number | null;
  depth: number | null;
  height: number | null;
  deliveryFee: number;
  videoUrl: string | null;
  seoTitle: string | null;
  seoDescription: string | null;
  variants: ProductVariantData[];
  priceOptions: ProductPriceOptionData[];
  addons: ProductAddonData[];
  attributes: ProductAttributeValueData[];
  images: ProductImageData[];
  related: RelatedProductData[];
  /** The product's address on the site, for "צפייה באתר". */
  sitePath: string;
  createdAt: string;
  updatedAt: string;
  updatedBy: string | null;
  rowVersion: string;
}

/** A variant: SKU, price, sale price, stock (null = made to order), its own lead time, and its attribute values. */
export interface ProductVariantData {
  id: number | null;
  sku: string | null;
  price: number | null;
  salePrice: number | null;
  stock: number | null;
  isAvailable: boolean | null;
  leadTimeMinDays: number | null;
  leadTimeMaxDays: number | null;
  options: { attributeId: number; optionId: number }[];
  rowVersion: string | null;
}

/** A price option (D17): a value of a PriceOption attribute with what it adds to the price. */
export interface ProductPriceOptionData {
  attributeId: number;
  optionId: number;
  priceDelta: number;
  isAvailable: boolean;
}

/** A tick-box extra (mattress, removal). */
export interface ProductAddonData {
  id: number | null;
  name: string | null;
  priceDelta: number;
  isActive: boolean;
}

/** The value of an Info attribute, by its type. */
export interface ProductAttributeValueData {
  attributeId: number;
  optionIds: number[] | null;
  number: number | null;
  bool: boolean | null;
  text: string | null;
}

/** An image in the gallery's order; optionId = the colour it shows. */
export interface ProductImageData {
  url: string | null;
  alt: string | null;
  isMain: boolean;
  optionId: number | null;
}

/** A related product: similar ones, or ones that complete the room. */
export interface RelatedProductData {
  productId: number;
  type: 'Similar' | 'Complete';
}

/** POST / PUT /api/admin/products: the whole form at once. */
export type SaveProductRequest = Omit<
  AdminProduct,
  'id' | 'sitePath' | 'createdAt' | 'updatedAt' | 'updatedBy' | 'rowVersion' | 'brandId' | 'primaryCategoryId'
> & { brandId: number | null; primaryCategoryId: number | null; rowVersion: string | null };

/** GET /api/admin/attributes/product-form: the fields of the form for the product's categories. */
export interface ProductFormAttribute {
  attributeId: number;
  code: string;
  name: string;
  dataType: 'Option' | 'MultiOption' | 'Number' | 'Boolean' | 'Text';
  unit: string | null;
  isActive: boolean;
  isRequired: boolean;
  isFilter: boolean;
  usage: 'Info' | 'Variant' | 'PriceOption';
  showInSpecs: boolean;
  fromCategoryId: number;
  fromCategoryName: string;
  options: ProductFormOption[];
}

export interface ProductFormOption {
  id: number;
  label: string;
  hexColor: string | null;
  swatchUrl: string | null;
  isActive: boolean;
}

/** One combination from "צור את כל השילובים", with a suggested SKU. */
export interface VariantCombination {
  sku: string;
  options: { attributeId: number; optionId: number; label: string }[];
}

/** An entry in the product's change log (R7, 90 days). */
export interface ProductHistoryEntry {
  id: number;
  action: string;
  changedBy: string;
  changedAt: string;
  changes: { field: string; before: string | null; after: string | null }[];
  canRestore: boolean;
}

/** POST /api/admin/images: an uploaded image (the largest size goes into the image field, D40). */
export interface UploadedImage {
  url: string;
  width: number;
  height: number;
  sizes: { width: number; height: number; url: string }[];
}
