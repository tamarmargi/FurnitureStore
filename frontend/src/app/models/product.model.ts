/** A colour or fabric sample on a card: a colour circle (hex) or a small material image. */
export interface Swatch {
  optionId: number;
  label: string;
  hexColor: string | null;
  swatchUrl: string | null;
}

/** Labels the server puts on a card (F04). */
export type ProductLabel = 'New' | 'BestSeller' | 'CustomMade' | 'Sale' | 'OutOfStock';

/**
 * A product card in a list (F04, F08). `price` is the lowest price actually paid (sale if any); `compareAtPrice` the
 * original price of that variant, shown struck through. All prices are null for "price on request" products.
 */
export interface ProductCard {
  id: number;
  name: string;
  slug: string;
  imageUrl: string | null;
  isPriceOnRequest: boolean;
  minPrice: number | null;
  maxPrice: number | null;
  price: number | null;
  compareAtPrice: number | null;
  savings: number | null;
  isOnSale: boolean;
  isInStock: boolean;
  labels: ProductLabel[];
  swatches: Swatch[];
}
