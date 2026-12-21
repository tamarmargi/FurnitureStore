import { ParamMap, Params } from '@angular/router';
import { Facet } from '../../models/facets.model';
import { ProductQuery, SORT_OPTIONS, SortKey } from '../../models/product-query.model';

/** "טען עוד" restores at most this many pages from an address, so a hand-edited page=999 cannot flood the API. */
export const MAX_RESTORED_PAGES = 20;
const MAX_ATTR = 30;
// Same patterns as the API's ProductQueryParametersValidator, so an address it would reject is cleaned here instead.
const ATTR_TOKEN =
  /^[a-z0-9_]{1,100}:(\d{1,9}|true|false|\d{0,7}(\.\d{1,3})?-\d{0,7}(\.\d{1,3})?)$/;
const MAX_PRICE = 99_999_999.99;
const CATEGORY_PATH = /^[a-z0-9-]+(\/[a-z0-9-]+){0,2}$/;

/**
 * Where the list is shown: a category page (category from the address path), the sale page (F05) or the search
 * results (T-22). On the sale and search pages the category is a filter in the query string.
 */
export interface CatalogContext {
  category: string | null;
  saleMode: boolean;
  searchMode?: boolean;
}

/** בעמוד המבצעים ובחיפוש הקטגוריה היא מסנן בכתובת (?category=), ולא חלק מהנתיב. */
export function categoryIsFilter(context: CatalogContext): boolean {
  return context.saleMode || context.searchMode === true;
}

/** מיון ברירת המחדל: "הכי מתאים" בחיפוש, "מומלץ" בכל השאר. */
export function defaultSort(context: CatalogContext): SortKey {
  return context.searchMode ? 'relevance' : 'recommended';
}

/** קורא את השאילתה מכתובת העמוד, ומתעלם בשקט מערכים לא תקינים (כתובת שנערכה ידנית לא שוברת את העמוד). */
export function parseQuery(params: ParamMap, context: CatalogContext): ProductQuery {
  const q = params.get('q')?.trim().slice(0, 100) || null;
  const category = categoryIsFilter(context)
    ? validCategory(params.get('category'))
    : context.category;
  const sortParam = params.get('sort');
  // "הכי מתאים" needs a search text; elsewhere it falls back to the page's default.
  const allowed =
    SORT_OPTIONS.some((o) => o.key === sortParam) &&
    (sortParam !== 'relevance' || !!context.searchMode);
  const sort: SortKey = allowed ? (sortParam as SortKey) : defaultSort(context);
  const page = Number.parseInt(params.get('page') ?? '1', 10);
  return {
    category,
    q,
    priceMin: price(params.get('priceMin')),
    priceMax: price(params.get('priceMax')),
    attr: unique(
      params
        .getAll('attr')
        .flatMap((a) => a.split(','))
        .map((a) => a.trim())
        .filter((a) => ATTR_TOKEN.test(a)),
    ).slice(0, MAX_ATTR),
    brand: unique(params.getAll('brand').filter((b) => /^\d{1,9}$/.test(b))),
    inStock: params.get('inStock') === 'true',
    onSale: context.saleMode || params.get('onSale') === 'true',
    sort,
    page: Number.isFinite(page) ? Math.min(Math.max(page, 1), MAX_RESTORED_PAGES) : 1,
  };
}

/** הופך את השאילתה לפרמטרים של הכתובת, רק מה שלא ברירת מחדל, כדי שהקישור יהיה קצר וניתן לשיתוף. */
export function toQueryParams(query: ProductQuery, context: CatalogContext): Params {
  const params: Params = {};
  if (categoryIsFilter(context) && query.category) params['category'] = query.category;
  if (query.q) params['q'] = query.q;
  if (query.priceMin !== null) params['priceMin'] = query.priceMin;
  if (query.priceMax !== null) params['priceMax'] = query.priceMax;
  if (query.attr.length) params['attr'] = query.attr;
  if (query.brand.length) params['brand'] = query.brand;
  if (query.inStock) params['inStock'] = 'true';
  if (query.onSale && !context.saleMode) params['onSale'] = 'true';
  if (query.sort !== defaultSort(context)) params['sort'] = query.sort;
  if (query.page > 1) params['page'] = query.page;
  return params;
}

/**
 * הפרמטרים של הכתובת הקנונית (T-50, D57): הסינון בלבד, בסדר קבוע, בלי מיון ובלי מספר העמודים שנטענו — אותם מוצרים
 * בסדר אחר הם אותו עמוד למנועי חיפוש.
 */
export function canonicalQueryParams(query: ProductQuery, context: CatalogContext): Params {
  const { sort: _sort, page: _page, ...params } = toQueryParams(
    { ...query, attr: [...query.attr].sort(), brand: [...query.brand].sort() },
    context,
  );
  return params;
}

/** מפתח של הסינון והמיון בלבד, בלי מספר העמודים: אם הוא לא השתנה, "טען עוד" רק מוסיף מוצרים. */
export function filtersKey(query: ProductQuery): string {
  const { page: _page, ...filters } = query;
  return JSON.stringify({
    ...filters,
    attr: [...filters.attr].sort(),
    brand: [...filters.brand].sort(),
  });
}

/** מוסיף או מסיר ערך של מסנן (מאפיין, מותג או קטגוריה בעמוד המבצעים), וחוזר לעמוד הראשון. */
export function toggleFacetValue(query: ProductQuery, facet: Facet, value: string): ProductQuery {
  const reset = { ...query, page: 1 };
  switch (facet.type) {
    case 'brand':
      return { ...reset, brand: toggle(query.brand, value) };
    case 'category':
      return { ...reset, category: query.category === value ? null : value };
    default:
      return { ...reset, attr: toggle(query.attr, `${facet.code}:${value}`) };
  }
}

/** קובע טווח למסנן מספרי (attr=code:min-max), או מסיר אותו כששני הקצוות ריקים. */
export function setRangeFacet(
  query: ProductQuery,
  code: string,
  min: number | null,
  max: number | null,
): ProductQuery {
  const others = query.attr.filter((a) => !a.startsWith(`${code}:`));
  const range = min === null && max === null ? [] : [`${code}:${min ?? ''}-${max ?? ''}`];
  return { ...query, attr: [...others, ...range], page: 1 };
}

/** מחזיר את הטווח שנבחר למסנן מספרי, או null כשלא נבחר. */
export function rangeOf(
  query: ProductQuery,
  code: string,
): { min: number | null; max: number | null } | null {
  const token = query.attr.find((a) => a.startsWith(`${code}:`));
  if (!token) return null;
  const [min, max] = token.slice(code.length + 1).split('-');
  return { min: price(min ?? null), max: price(max ?? null) };
}

/** מנקה את כל המסננים ומשאיר רק את הקטגוריה (בעמוד קטגוריה), טקסט החיפוש והמיון. */
export function clearFilters(query: ProductQuery, context: CatalogContext): ProductQuery {
  return {
    ...query,
    category: categoryIsFilter(context) ? null : query.category,
    priceMin: null,
    priceMax: null,
    attr: [],
    brand: [],
    inStock: false,
    onSale: context.saleMode,
    page: 1,
  };
}

/** מספר המסננים הפעילים, לכפתור "סינון (3)" במובייל. */
export function activeFilterCount(query: ProductQuery, context: CatalogContext): number {
  return (
    query.attr.length +
    query.brand.length +
    (query.priceMin !== null || query.priceMax !== null ? 1 : 0) +
    (query.inStock ? 1 : 0) +
    (query.onSale && !context.saleMode ? 1 : 0) +
    (categoryIsFilter(context) && query.category ? 1 : 0)
  );
}

/** מחיר תקין מהכתובת: מספר לא שלילי עד הגבול של ה-API, מעוגל ל-2 ספרות אחרי הנקודה; אחרת null. */
function price(value: string | null): number | null {
  if (value === null || value.trim() === '') return null;
  const n = Number(value);
  // The API keeps prices with 2 decimals (decimal(10,2)) and rejects more.
  return Number.isFinite(n) && n >= 0 && n <= MAX_PRICE ? Math.round(n * 100) / 100 : null;
}

/** נתיב קטגוריה תקין (עד 3 רמות של אותיות לטיניות קטנות, ספרות ומקפים), אחרת null. */
function validCategory(value: string | null): string | null {
  return value && CATEGORY_PATH.test(value) ? value : null;
}

/** מוסיף ערך לרשימה או מסיר אותו אם כבר קיים. */
function toggle(list: string[], value: string): string[] {
  return list.includes(value) ? list.filter((v) => v !== value) : [...list, value];
}

/** מסיר כפילויות ושומר על הסדר. */
function unique(list: string[]): string[] {
  return [...new Set(list)];
}
