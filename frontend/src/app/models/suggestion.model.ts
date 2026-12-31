/** A product in the search suggestions (F02): name, image and price; price null = "מחיר לפי הצעה". */
export interface ProductSuggestion {
  id: number;
  name: string;
  slug: string;
  imageUrl: string | null;
  price: number | null;
  isPriceOnRequest: boolean;
}

/** A category whose name matches the search, linked by its path. */
export interface CategorySuggestion {
  id: number;
  name: string;
  path: string;
}

/** GET /api/products/suggest: up to 6 products, and matching categories. */
export interface Suggestions {
  products: ProductSuggestion[];
  categories: CategorySuggestion[];
  /** The search after a spelling fix, when the text as typed found nothing (F02); the suggestions are for it. */
  correctedQuery?: string | null;
}
