/** The sort choices in the sort menu (F03), each mapped to the API's sort and dir. "הכי מתאים" only on search. */
export const SORT_OPTIONS = [
  { key: 'relevance', label: 'הכי מתאים', sort: 'relevance', dir: null },
  { key: 'recommended', label: 'מומלץ', sort: 'recommended', dir: null },
  { key: 'bestSelling', label: 'הכי נמכרים', sort: 'bestSelling', dir: null },
  { key: 'priceAsc', label: 'מחיר: מהנמוך לגבוה', sort: 'price', dir: 'asc' },
  { key: 'priceDesc', label: 'מחיר: מהגבוה לנמוך', sort: 'price', dir: 'desc' },
  { key: 'newest', label: 'חדש באתר', sort: 'newest', dir: null },
] as const;

export type SortKey = (typeof SORT_OPTIONS)[number]['key'];

/** A product list query as the site keeps it in the address (R10): filters, sort and how many pages are loaded. */
export interface ProductQuery {
  /** Category path ("bedroom/beds"); from the address path on a category page, from ?category= on the sale page. */
  category: string | null;
  q: string | null;
  priceMin: number | null;
  priceMax: number | null;
  /** Attribute filters as "code:value" (color:12, storage_box:true, firmness:3-6). */
  attr: string[];
  brand: string[];
  inStock: boolean;
  onSale: boolean;
  sort: SortKey;
  /** Pages loaded with "טען עוד" (1 = the first 16 products). */
  page: number;
}
