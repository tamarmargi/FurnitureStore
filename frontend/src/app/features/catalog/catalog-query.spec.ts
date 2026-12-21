import { convertToParamMap } from '@angular/router';
import { Facet } from '../../models/facets.model';
import {
  activeFilterCount,
  canonicalQueryParams,
  clearFilters,
  filtersKey,
  MAX_RESTORED_PAGES,
  parseQuery,
  rangeOf,
  setRangeFacet,
  toggleFacetValue,
  toQueryParams,
} from './catalog-query';

const CATEGORY = { category: 'bedroom', saleMode: false };
const SALE = { category: null, saleMode: true };

/** יוצר מסנן ריק מהסוג הנתון לבדיקה. */
function facet(type: Facet['type'], code = 'color'): Facet {
  return { code, name: code, type, unit: null, values: [], min: null, max: null };
}

describe('parseQuery', () => {
  it('reads filters, sort and pages from the address', () => {
    const query = parseQuery(
      convertToParamMap({
        priceMin: '1000',
        priceMax: '6000',
        attr: ['color:12,color:14', 'storage_box:true'],
        brand: ['3'],
        inStock: 'true',
        sort: 'priceDesc',
        page: '3',
      }),
      CATEGORY,
    );

    expect(query).toEqual({
      category: 'bedroom',
      q: null,
      priceMin: 1000,
      priceMax: 6000,
      attr: ['color:12', 'color:14', 'storage_box:true'],
      brand: ['3'],
      inStock: true,
      onSale: false,
      sort: 'priceDesc',
      page: 3,
    });
  });

  it('ignores values that a hand-edited address cannot use', () => {
    const query = parseQuery(
      convertToParamMap({
        priceMin: 'abc',
        priceMax: '-5',
        attr: ['<script>', 'color'],
        brand: ['x'],
        sort: 'random',
        page: '999',
      }),
      CATEGORY,
    );

    expect(query.priceMin).toBeNull();
    expect(query.priceMax).toBeNull();
    expect(query.attr).toEqual([]);
    expect(query.brand).toEqual([]);
    expect(query.sort).toBe('recommended');
    expect(query.page).toBe(MAX_RESTORED_PAGES);
  });

  it('on the sale page takes the category from the address and always filters on sale', () => {
    const query = parseQuery(convertToParamMap({ category: 'bedroom/beds' }), SALE);

    expect(query.category).toBe('bedroom/beds');
    expect(query.onSale).toBe(true);
    expect(parseQuery(convertToParamMap({ category: '../admin' }), SALE).category).toBeNull();
  });
});

describe('toQueryParams', () => {
  it('writes only what differs from the defaults, and reads back the same query', () => {
    const query = parseQuery(
      convertToParamMap({ attr: 'color:12', sort: 'newest', page: '2' }),
      CATEGORY,
    );

    const params = toQueryParams(query, CATEGORY);

    expect(params).toEqual({ attr: ['color:12'], sort: 'newest', page: 2 });
    expect(parseQuery(convertToParamMap(params), CATEGORY)).toEqual(query);
  });

  it('does not repeat onSale on the sale page, but keeps the chosen category', () => {
    const query = parseQuery(convertToParamMap({ category: 'dining' }), SALE);

    expect(toQueryParams(query, SALE)).toEqual({ category: 'dining' });
  });
});

describe('filter changes', () => {
  const base = parseQuery(convertToParamMap({ page: '3' }), CATEGORY);

  it('toggles attribute, brand and category values and goes back to the first page', () => {
    const withColor = toggleFacetValue(base, facet('option'), '12');
    expect(withColor.attr).toEqual(['color:12']);
    expect(withColor.page).toBe(1);
    expect(toggleFacetValue(withColor, facet('option'), '12').attr).toEqual([]);

    expect(toggleFacetValue(base, facet('brand', 'brand'), '5').brand).toEqual(['5']);
    expect(toggleFacetValue(base, facet('category', 'category'), 'dining').category).toBe('dining');
  });

  it('sets, reads and clears a number range', () => {
    const ranged = setRangeFacet(base, 'firmness', 3, null);

    expect(ranged.attr).toEqual(['firmness:3-']);
    expect(rangeOf(ranged, 'firmness')).toEqual({ min: 3, max: null });
    expect(setRangeFacet(ranged, 'firmness', null, null).attr).toEqual([]);
  });

  it('clears every filter but keeps the category of a category page', () => {
    const busy = { ...base, attr: ['color:12'], brand: ['3'], priceMin: 100, inStock: true };

    const cleared = clearFilters(busy, CATEGORY);

    expect(cleared).toMatchObject({
      category: 'bedroom',
      attr: [],
      brand: [],
      priceMin: null,
      inStock: false,
    });
    expect(activeFilterCount(busy, CATEGORY)).toBe(4);
    expect(activeFilterCount(cleared, CATEGORY)).toBe(0);
  });

  it('builds the same key whatever the page or the order of the values', () => {
    const a = { ...base, attr: ['color:12', 'size:3'], page: 1 };
    const b = { ...base, attr: ['size:3', 'color:12'], page: 4 };

    expect(filtersKey(a)).toBe(filtersKey(b));
  });
});

describe('search mode', () => {
  const SEARCH = { category: null, saleMode: false, searchMode: true };

  it('defaults to "best match", takes the category from the address, and keeps q when clearing filters', () => {
    const query = parseQuery(convertToParamMap({ q: 'ספה', category: 'living-room' }), SEARCH);

    expect(query.sort).toBe('relevance');
    expect(query.category).toBe('living-room');
    expect(toQueryParams(query, SEARCH)).toEqual({ q: 'ספה', category: 'living-room' });
    expect(clearFilters(query, SEARCH)).toMatchObject({ q: 'ספה', category: null });
  });

  it('does not accept "best match" outside the search page', () => {
    expect(parseQuery(convertToParamMap({ sort: 'relevance' }), CATEGORY).sort).toBe('recommended');
  });
});

describe('canonicalQueryParams', () => {
  it('keeps the filters in a fixed order, without sort and loaded pages (T-50)', () => {
    const query = parseQuery(
      convertToParamMap({
        attr: ['size:3', 'color:12'],
        brand: ['9', '4'],
        inStock: 'true',
        sort: 'priceDesc',
        page: '3',
      }),
      CATEGORY,
    );

    expect(canonicalQueryParams(query, CATEGORY)).toEqual({
      attr: ['color:12', 'size:3'],
      brand: ['4', '9'],
      inStock: 'true',
    });
  });

  it('is empty for a page without filters', () => {
    expect(canonicalQueryParams(parseQuery(convertToParamMap({ sort: 'newest' }), SALE), SALE)).toEqual({});
  });
});
