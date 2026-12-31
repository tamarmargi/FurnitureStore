import { ProductCard } from './product.model';

/** One value in a filter, with the number of products the customer gets by choosing it (F03). */
export interface FacetValue {
  /** What goes back in the query: an option id (attr=color:12), "true", a brand id, or a category path. */
  value: string;
  label: string;
  hexColor: string | null;
  swatchUrl: string | null;
  count: number;
  selected: boolean;
}

/** option, boolean and range filter on attributes (attr=code:...), brand (brand=id), category (sale page only). */
export type FacetType = 'option' | 'boolean' | 'range' | 'brand' | 'category';

export interface Facet {
  code: string;
  name: string;
  type: FacetType;
  unit: string | null;
  values: FacetValue[];
  min: number | null;
  max: number | null;
}

export interface PriceRange {
  min: number;
  max: number;
}

/** GET /api/products. Facets and price range come only with page 1. */
export interface ProductList {
  items: ProductCard[];
  page: number;
  pageSize: number;
  total: number;
  hasMore: boolean;
  facets: Facet[] | null;
  priceRange: PriceRange | null;
  /** The search after a spelling fix, when the search as typed found nothing (F02); the results are for it. */
  correctedQuery?: string | null;
}
