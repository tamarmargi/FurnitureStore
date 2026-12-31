import { ProductCard, ProductLabel } from './product.model';

/**
 * GET /api/products/{slug} (R3, F06–F09). Product-level prices are the card's (range, lowest paid price, original
 * price and savings) until a variant is chosen. The full variant matrix is included, so choosing a colour or size
 * needs no further request. Every price is null for "price on request" products.
 */
export interface ProductDetails {
  id: number;
  name: string;
  slug: string;
  sku: string;
  shortLine: string | null;
  description: string | null;
  careInstructions: string | null;
  brand: { id: number; name: string; logoUrl: string | null } | null;
  breadcrumbs: Breadcrumb[];
  isPriceOnRequest: boolean;
  minPrice: number | null;
  maxPrice: number | null;
  price: number | null;
  compareAtPrice: number | null;
  savings: number | null;
  isOnSale: boolean;
  isInStock: boolean;
  labels: ProductLabel[];
  width: number | null;
  depth: number | null;
  height: number | null;
  warrantyYears: number | null;
  leadTimeMinDays: number | null;
  leadTimeMaxDays: number | null;
  deliveryFee: number;
  videoUrl: string | null;
  seoTitle: string | null;
  seoDescription: string | null;
  images: ProductImage[];
  variantAttributes: VariantAttribute[];
  variants: ProductVariant[];
  priceOptions: PriceOptionGroup[];
  addons: ProductAddon[];
  specs: ProductSpec[];
  /** "מוצרים דומים": מה שנבחר בניהול, ומוצרים מאותה קטגוריה (F12). */
  similarProducts: ProductCard[];
  /** "השלימו את החדר": רק מה שנבחר בניהול (F12). */
  completeTheRoom: ProductCard[];
}

export interface Breadcrumb {
  id: number;
  name: string;
  path: string;
}

/** optionId = the colour the image shows, so choosing a colour shows its photo (F06). */
export interface ProductImage {
  url: string;
  alt: string | null;
  isMain: boolean;
  optionId: number | null;
}

/** A variant attribute (colour, size) with the values this product has; a value sold out everywhere has isAvailable=false. */
export interface VariantAttribute {
  id: number;
  code: string;
  name: string;
  options: VariantOption[];
}

export interface VariantOption {
  id: number;
  label: string;
  hexColor: string | null;
  swatchUrl: string | null;
  isAvailable: boolean;
}

/** One variant: its value in every variant attribute, regular and paid price, and whether it can be bought. */
export interface ProductVariant {
  id: number;
  sku: string;
  optionIds: number[];
  regularPrice: number | null;
  price: number | null;
  savings: number | null;
  isAvailable: boolean;
  isMadeToOrder: boolean;
  leadTimeMinDays: number | null;
  leadTimeMaxDays: number | null;
}

/** An option that adds to the price (D17), e.g. handles or legs: exactly one value must be chosen. */
export interface PriceOptionGroup {
  attributeId: number;
  code: string;
  name: string;
  options: PriceOption[];
}

export interface PriceOption {
  id: number;
  label: string;
  hexColor: string | null;
  swatchUrl: string | null;
  priceDelta: number | null;
  isAvailable: boolean;
}

/** A tick-box extra, e.g. removing the old furniture (F07). */
export interface ProductAddon {
  id: number;
  name: string;
  priceDelta: number | null;
}

/** A row in "מפרט ומידות" (F09). */
export interface ProductSpec {
  code: string;
  name: string;
  value: string;
}

/** The 404 answer for a missing or hidden product carries similar products to offer instead. */
export interface ProductNotFoundBody {
  similarProducts?: ProductCard[];
  /** A deleted product: the site address (its category) to move to with 301 (D38, D51). */
  movedTo?: string;
}
