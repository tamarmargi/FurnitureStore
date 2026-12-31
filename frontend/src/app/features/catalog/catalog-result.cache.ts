import { isPlatformBrowser } from '@angular/common';
import { inject, Injectable, PLATFORM_ID } from '@angular/core';
import { Facet, PriceRange } from '../../models/facets.model';
import { ProductCard } from '../../models/product.model';

/** A list as it was last shown: everything needed to draw it again at once. */
export interface CatalogResult {
  items: ProductCard[];
  total: number;
  facets: Facet[];
  priceRange: PriceRange | null;
  loadedPages: number;
  /** The corrected search the results are for (F02), or null. */
  correctedQuery: string | null;
}

const MAX_ENTRIES = 10;
const TTL_MS = 5 * 60 * 1000;

/**
 * Remembers the last few lists in the browser for 5 minutes. Coming back from a product page then draws the list
 * (all loaded pages) at once, so the browser can restore the scroll position, without asking the API again.
 * Not used on the server (every visitor has their own server render).
 */
@Injectable({ providedIn: 'root' })
export class CatalogResultCache {
  private readonly enabled = isPlatformBrowser(inject(PLATFORM_ID));
  private readonly entries = new Map<string, { result: CatalogResult; at: number }>();

  /** מחזיר רשימה שמורה לפי המפתח, או null כשאין או שעברו יותר מ-5 דקות. */
  get(key: string): CatalogResult | null {
    const entry = this.entries.get(key);
    if (!entry || Date.now() - entry.at > TTL_MS) {
      this.entries.delete(key);
      return null;
    }
    return entry.result;
  }

  /** שומר רשימה, ומוחק את הישנה ביותר כשיש יותר מ-10. */
  set(key: string, result: CatalogResult): void {
    if (!this.enabled) return;
    this.entries.delete(key);
    this.entries.set(key, { result, at: Date.now() });
    if (this.entries.size > MAX_ENTRIES) {
      this.entries.delete(this.entries.keys().next().value!);
    }
  }
}
